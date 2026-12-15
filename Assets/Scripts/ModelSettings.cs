using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Threading.Tasks;
using UnityEngine;

/// <summary>
/// The LLM of the agent session (#65) and the agent's thinking level for it (#92) (docs.openclaw.ai/tools/thinking):
/// <list type="bullet">
/// <item>The models on offer are read from the gateway on connect, in its order and without a filter; while
/// disconnected there are none. The model shown is the one the gateway reports for the session
/// (<see cref="ModelIndex"/>).</item>
/// <item>The model is set on the session when it is selected and whenever the connection is made; until one is
/// selected, the session keeps whatever it has.</item>
/// <item>The thinking levels on offer and the level that applies are read from the gateway on connect and after each
/// change: the level stored on the session, else the one the gateway config sets for the agent and the session's model
/// (<see cref="ThinkingConfig"/>); while neither sets one, no level is selected. Nothing of its own is kept: a level
/// set by another client is shown.</item>
/// <item>A selected level is written into the config for the session's model at once (the gateway applies it without a
/// restart), and the level stored on the session is cleared, so it applies. A model switch shows the level configured
/// for the new model.</item>
/// <item>A change by another client (the Control UI, the agent) is shown too: the gateway reports it
/// (<see cref="ISessionSettings.SettingsChanged"/>) and the settings are read again.</item>
/// <item>While a model or a thinking level is changed (<see cref="Changing"/>), until the gateway has it and its
/// levels are read again, nothing else can be selected (#65): the chat GUI disables all its controls.</item>
/// <item>The thinking menu can't be used (<see cref="ThinkingAvailable"/>) while disconnected, while a change is
/// under way, or while the gateway reports no levels.</item>
/// </list>
/// Changes go to the gateway one after another, in the order they were made. <see cref="Changed"/> is raised on the
/// thread of the session's events, the main thread in Unity.
/// </summary>
public class ModelSettings
{
    readonly ISessionSettings session;
    Task changes = Task.CompletedTask;   // the last change to the gateway; the next one waits for it
    int changing;   // how many changes wait or are under way
    SessionSettings described;   // as last read; null while unknown
    bool refreshQueued;   // a re-read after a change by another client waits
    IReadOnlyList<OfferedModel> offered = Array.Empty<OfferedModel>();   // as last read; empty while unknown

    public ModelSettings(ISessionSettings session)
    {
        this.session = session;
        session.ConnectionChanged += OnConnectionChanged;
        session.SettingsChanged += OnSettingsChanged;
        if (session.IsConnected)
            OnConnectionChanged(true);
    }

    /// <summary>Raised whenever something shown here changes.</summary>
    public event Action Changed;

    /// <summary>The model selected; "" for the agent's configured one, null while none was selected.</summary>
    public string Model { get; private set; }

    /// <summary>The models the gateway offers, as "provider/id" in its order; empty while unknown or disconnected.</summary>
    public IReadOnlyList<string> Models => offered.Select(m => m.Name).ToList();

    /// <summary>The inputs of each entry of <see cref="Models"/>, in the same order; empty while unknown or disconnected.</summary>
    public IReadOnlyList<ModelInputs> DeclaredInputs => offered.Select(m => m.Inputs).ToList();

    /// <summary>The inputs the model at <paramref name="index"/> of <see cref="Models"/> declares; none while unknown.</summary>
    public ModelInputs Inputs(int index) => index >= 0 && index < offered.Count ? offered[index].Inputs : ModelInputs.None;

    /// <summary>The entry of <see cref="Models"/> that the gateway reports for the session; -1 while unknown or not on offer.</summary>
    public int ModelIndex
    {
        get
        {
            for (int i = 0; described != null && i < offered.Count; i++)
                if (offered[i].Name == described.Model)
                    return i;
            return -1;
        }
    }

    /// <summary>Whether a model can be selected now.</summary>
    public bool ModelAvailable => session.IsConnected && !Changing && offered.Count > 0;

    /// <summary>The levels the session's model supports; empty while unknown.</summary>
    public IReadOnlyList<ThinkingOption> ThinkingLevels => described?.ThinkingLevels ?? Array.Empty<ThinkingOption>();

    /// <summary>The level stored on the session, else the one the config sets for the agent and the session's model; null while none or unknown.</summary>
    public string ThinkingLevel => described?.ThinkingLevel;

    /// <summary>Whether a model or a thinking level is changed now, until the gateway has it and its levels are read.</summary>
    public bool Changing => changing > 0;

    /// <summary>Whether a thinking level can be selected now.</summary>
    public bool ThinkingAvailable => session.IsConnected && !Changing && ThinkingLevels.Count > 0;

    /// <summary>The entries of the thinking menu: the levels on offer.</summary>
    public string[] ThinkingMenu => ThinkingLevels.Select(l => l.Label).ToArray();

    /// <summary>The entry of <see cref="ThinkingMenu"/> that is selected; -1 while none is configured or it is not on offer.</summary>
    public int ThinkingIndex => ThinkingLevels.ToList().FindIndex(l => l.Id == ThinkingLevel);

    /// <summary>What the thinking menu shows as selected.</summary>
    public string ThinkingText => ThinkingIndex >= 0 ? ThinkingMenu[ThinkingIndex] : ThinkingLevel;

    /// <summary>Selects the LLM of the session, from the next run on; "" for the agent's configured one.</summary>
    public Task SelectModel(string model)
    {
        Model = model ?? "";
        if (AppLog.LogEnabled)
            AppLog.Log($"OpenClaw: SelectModel '{Model}' (connected: {session.IsConnected})");
        return session.IsConnected ? Change(ApplyModel) : Task.CompletedTask;
    }

    /// <summary>Selects an entry of <see cref="ThinkingMenu"/>. Ignored while not available.</summary>
    public Task SelectThinking(int index)
    {
        if (!ThinkingAvailable || index < 0 || index >= ThinkingLevels.Count)
        {
            AppLog.Log($"OpenClaw: SelectThinking {index} ignored: not available");
            return Task.CompletedTask;
        }
        var model = described.Model;
        var level = ThinkingLevels[index].Id;
        AppLog.Log($"OpenClaw: SelectThinking '{level}' for {model}");
        return Change(() => ApplyThinking(model, level));
    }

    void OnConnectionChanged(bool connected)
    {
        if (AppLog.LogEnabled)
            AppLog.Log(connected
                ? $"OpenClaw: connection up, stored model {(Model == null ? "none" : $"'{Model}'")}, re-applying: {Model != null}"
                : "OpenClaw: connection down");
        if (!connected)
        {
            described = null;
            offered = Array.Empty<OfferedModel>();
            Changed?.Invoke();
            return;
        }
        _ = Enqueue(ReadModels);
        if (Model != null)
            _ = Change(ApplyModel);
        else
            _ = Enqueue(async () =>
            {
                await Describe();
                Changed?.Invoke();
            });
    }

    // Changes that come while a re-read waits are covered by it, and so are those that come during our own change,
    // which ends with a re-read.
    void OnSettingsChanged()
    {
        if (!session.IsConnected || refreshQueued || Changing)
            return;
        AppLog.Log("OpenClaw: the OpenClaw Server reports a change of the session settings");
        refreshQueued = true;
        _ = Enqueue(async () =>
        {
            refreshQueued = false;
            await Describe();
            Changed?.Invoke();
        });
    }

    // Reads the models on offer; while they can't be read, none is offered.
    async Task ReadModels()
    {
        try
        {
            offered = await session.ListModelsAsync();
            AppLog.Log($"OpenClaw: models of the OpenClaw Server: {offered.Count}");
        }
        catch (Exception e)
        {
            offered = Array.Empty<OfferedModel>();
            AppLog.Warn($"OpenClaw: the models of the OpenClaw Server could not be read ({e.GetType().Name}): {e.Message}");
        }
        Changed?.Invoke();
    }

    async Task ApplyModel()
    {
        var model = Model;
        AppLog.Log($"OpenClaw: ApplyModel sending '{model}'");
        var time = Stopwatch.StartNew();
        var set = false;
        try
        {
            await session.SetModelAsync(model == "" ? null : model);
            set = true;
            AppLog.Log($"OpenClaw: ApplyModel done in {time.ElapsedMilliseconds} ms");
        }
        catch (Exception e)
        {
            AppLog.Warn($"OpenClaw: the LLM could not be set ({e.GetType().Name}, model '{model}'): {e.Message}");
        }
        // Greyed out until the new model's levels have arrived.
        await Describe();
        if (set && model != "" && described != null && described.Model != model)
            AppLog.Warn($"OpenClaw: the model requested is '{model}', but the OpenClaw Server has '{described.Model}'");
    }

    async Task ApplyThinking(string model, string level)
    {
        AppLog.Log($"OpenClaw: ApplyThinking sending '{level}' for {model}");
        var time = Stopwatch.StartNew();
        try
        {
            await session.SetThinkingAsync(model, level);
            AppLog.Log($"OpenClaw: ApplyThinking done in {time.ElapsedMilliseconds} ms");
        }
        catch (Exception e)
        {
            AppLog.Warn($"OpenClaw: the thinking level could not be set ({e.GetType().Name}, model '{model}'): {e.Message}");
        }
        await Describe();
    }

    // Reads what the gateway has now; while it can't be read, nothing is offered.
    async Task Describe()
    {
        try
        {
            described = await session.DescribeAsync();
        }
        catch (Exception e)
        {
            described = null;
            AppLog.Warn($"OpenClaw: the settings of the agent session could not be read ({e.GetType().Name}): {e.Message}");
            return;
        }
        if (AppLog.LogEnabled)
            AppLog.Log($"OpenClaw: Describe: model {described.Model}, thinking level {described.ThinkingLevel ?? "none"}, {described.ThinkingLevels.Count} levels");
    }

    // A change counts from now until it is done.
    Task Change(Func<Task> change)
    {
        changing++;
        AppLog.Log($"OpenClaw: change started, changing {changing - 1} -> {changing}");
        Changed?.Invoke();
        return Enqueue(async () =>
        {
            try
            {
                await change();
            }
            finally
            {
                changing--;
                AppLog.Log($"OpenClaw: change done, changing {changing + 1} -> {changing}");
                Changed?.Invoke();
            }
        });
    }

    Task Enqueue(Func<Task> change) => changes = After(changes, change);

    static async Task After(Task previous, Func<Task> change)
    {
        await previous;
        await change();
    }
}
