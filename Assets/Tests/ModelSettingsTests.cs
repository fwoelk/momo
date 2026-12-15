using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

// The LLM of the agent session (#65) and the agent's thinking level for it in the gateway config (#92), against a
// stand-in for the gateway.
public class ModelSettingsTests
{
    static readonly ThinkingOption[] QwenLevels =
        { new ThinkingOption("off", "off"), new ThinkingOption("low", "low"), new ThinkingOption("medium", "medium"), new ThinkingOption("high", "high") };

    /// <summary>
    /// The session's settings and the agent's configured thinking levels, by model, on the gateway: calls are recorded
    /// and change what <see cref="DescribeAsync"/> returns;
    /// while <see cref="Hold"/> is set, each call waits for <see cref="Release"/>; with <see cref="Fail"/>, changes are refused.
    /// </summary>
    class FakeSessionSettings : ISessionSettings
    {
        public bool IsConnected { get; private set; }
        public event Action<bool> ConnectionChanged;
        public event Action SettingsChanged;
        public readonly List<string> Calls = new List<string>();
        public string Model = "litellm/gwdg-deepseek-v4-flash";
        public readonly Dictionary<string, string> Configured = new Dictionary<string, string>();
        public string ThinkingLevel { set => Configured[Model] = value; }
        public IReadOnlyList<ThinkingOption> ThinkingLevels = QwenLevels;
        public bool Fail;
        public bool FailDescribe;
        public bool KeepModel;   // changes are accepted, but the model stays
        public IReadOnlyList<string> Offered = new[] { "litellm/gwdg-deepseek-v4-flash", "ollama/qwen3.8:27b", "ollama/gpt-oss:120b" };
        public readonly Dictionary<string, ModelInputs> DeclaredInputs = new Dictionary<string, ModelInputs>();
        public bool FailModels;
        public bool Hold;
        TaskCompletionSource<bool> held;

        public void Connect() { IsConnected = true; ConnectionChanged?.Invoke(true); }
        public void Disconnect() { IsConnected = false; ConnectionChanged?.Invoke(false); }
        /// <summary>Another client changes the model of the session on the gateway.</summary>
        public void ChangeElsewhere(string model) { Model = model; SettingsChanged?.Invoke(); }
        public bool Waiting => held != null;
        public void Release() { var h = held; held = null; h.SetResult(true); }

        public async Task<SessionSettings> DescribeAsync()
        {
            await Call("describe", change: false);
            if (FailDescribe)
                throw new TimeoutException("no reply");
            return new SessionSettings { Model = Model, ThinkingLevel = Configured.GetValueOrDefault(Model ?? ""), ThinkingLevels = ThinkingLevels };
        }

        public Task<IReadOnlyList<OfferedModel>> ListModelsAsync() =>
            FailModels
                ? throw new TimeoutException("no models")
                : Task.FromResult(TestUtil.OfferedModels(Offered, DeclaredInputs));

        public async Task SetModelAsync(string model)
        {
            await Call("model " + (model ?? "null"));
            if (!KeepModel)
                Model = model;
        }

        public async Task SetThinkingAsync(string model, string level)
        {
            await Call($"thinking {model} {level}");
            Configured[model] = level;
        }

        async Task Call(string call, bool change = true)
        {
            Calls.Add(call);
            if (Hold)
            {
                held = new TaskCompletionSource<bool>();
                await held.Task;
            }
            if (Fail && change)
                throw new Exception("refused");
        }
    }

    FakeSessionSettings gateway;
    ModelSettings settings;
    int changed;
    XrClawConfig configBefore;
    List<string> lines;

    [SetUp]
    public void SetUp()
    {
        configBefore = XrClawConfig.Current;
        lines = new List<string>();
        Application.logMessageReceived += Capture;
        gateway = new FakeSessionSettings();
        settings = new ModelSettings(gateway);
        settings.Changed += () => changed++;
    }

    [TearDown]
    public void TearDown()
    {
        Application.logMessageReceived -= Capture;
        XrClawConfig.Current = configBefore;
    }

    void Capture(string text, string stackTrace, LogType type) => lines.Add($"{type}: {text}");

    void LogAll() => XrClawConfig.Current = XrClawConfig.Parse("{ \"logLevel\": \"LOG\" }", out _);

    // Connecting

    [Test]
    public async Task Connect_WithoutAModelSelected_ReadsTheSettings_AndChangesNothing()
    {
        gateway.ThinkingLevel = "high";   // configured for the session's model

        gateway.Connect();
        await TestUtil.WaitUntil(() => settings.ThinkingAvailable);

        Assert.That(gateway.Calls, Is.EqualTo(new[] { "describe" }), "the configured level is only shown");
        Assert.That(settings.ThinkingLevel, Is.EqualTo("high"));
        Assert.That(settings.ThinkingIndex, Is.EqualTo(3));
        Assert.That(settings.ThinkingLevels.Select(l => l.Id), Is.EqualTo(new[] { "off", "low", "medium", "high" }));
        Assert.That(changed, Is.GreaterThan(0));
    }

    [Test]
    public async Task SelectModel_BeforeConnecting_IsSetOnConnect_AndAgainOnEveryReconnect()
    {
        await settings.SelectModel("ollama/qwen3.8:27b");
        Assert.That(gateway.Calls, Is.Empty);

        gateway.Connect();
        await TestUtil.WaitUntil(() => settings.ThinkingAvailable);
        gateway.Disconnect();
        Assert.That(settings.ThinkingAvailable, Is.False);
        gateway.Connect();
        await TestUtil.WaitUntil(() => settings.ThinkingAvailable);

        Assert.That(gateway.Calls, Is.EqualTo(new[] { "model ollama/qwen3.8:27b", "describe", "model ollama/qwen3.8:27b", "describe" }));
    }

    [Test]
    public async Task SelectModel_Empty_SetsTheAgentsConfiguredModel()
    {
        gateway.Connect();
        await settings.SelectModel("");

        Assert.That(gateway.Calls.Last(c => c.StartsWith("model")), Is.EqualTo("model null"));
    }

    // A model switch

    [Test]
    public async Task SelectModel_GreysOutTheThinkingMenu_UntilTheNewModelsLevelsArrive()
    {
        gateway.Connect();
        await TestUtil.WaitUntil(() => settings.ThinkingAvailable);
        gateway.Hold = true;

        var switched = settings.SelectModel("litellm/gwdg-deepseek-v4-flash");
        await TestUtil.WaitUntil(() => gateway.Waiting);
        Assert.That(settings.ThinkingAvailable, Is.False, "while the model is set");

        gateway.ThinkingLevels = new[] { new ThinkingOption("off", "off"), new ThinkingOption("minimal", "minimal") };
        gateway.Release();
        await TestUtil.WaitUntil(() => gateway.Waiting);
        Assert.That(gateway.Calls.Last(), Is.EqualTo("describe"));
        Assert.That(settings.ThinkingAvailable, Is.False, "while the new model's levels are read");
        gateway.Hold = false;
        gateway.Release();
        await switched;

        Assert.That(settings.ThinkingAvailable, Is.True);
        Assert.That(settings.ThinkingMenu, Is.EqualTo(new[] { "off", "minimal" }));
    }

    [Test]
    public async Task SelectModel_ShowsTheLevelConfiguredForTheNewModel()
    {
        gateway.ThinkingLevel = "medium";
        gateway.Configured["ollama/qwen3.8:27b"] = "low";
        gateway.Connect();
        await settings.SelectModel("ollama/qwen3.8:27b");

        Assert.That(gateway.Calls.Any(c => c.StartsWith("thinking")), Is.False);
        Assert.That(settings.ThinkingLevel, Is.EqualTo("low"));
    }

    // Selecting a level

    [Test]
    public async Task SelectThinking_WritesTheLevelForTheSessionsModel()
    {
        gateway.Connect();
        await TestUtil.WaitUntil(() => settings.ThinkingAvailable);

        await settings.SelectThinking(3);
        Assert.That(settings.ThinkingLevel, Is.EqualTo("high"));
        Assert.That(settings.ThinkingIndex, Is.EqualTo(3));
        Assert.That(settings.ThinkingText, Is.EqualTo("high"));

        await settings.SelectThinking(0);
        Assert.That(settings.ThinkingLevel, Is.EqualTo("off"));

        Assert.That(gateway.Calls.Where(c => c.StartsWith("thinking")),
            Is.EqualTo(new[] { "thinking litellm/gwdg-deepseek-v4-flash high", "thinking litellm/gwdg-deepseek-v4-flash off" }));
    }

    [Test]
    public async Task SelectThinking_IsAChange_UntilTheGatewayHasItAndItsLevelsAreReadAgain()
    {
        gateway.Connect();
        await TestUtil.WaitUntil(() => settings.ThinkingAvailable);
        Assert.That(settings.Changing, Is.False, "reading the settings on connect is no change");
        gateway.Hold = true;

        var change = settings.SelectThinking(2);
        await TestUtil.WaitUntil(() => gateway.Waiting);
        Assert.That(settings.Changing, Is.True);
        Assert.That(settings.ThinkingAvailable, Is.False);
        gateway.Release();
        await TestUtil.WaitUntil(() => gateway.Waiting);
        Assert.That(gateway.Calls.Last(), Is.EqualTo("describe"));
        Assert.That(settings.Changing, Is.True, "while the levels are read again");
        gateway.Hold = false;
        gateway.Release();
        await change;

        Assert.That(settings.Changing, Is.False);
        Assert.That(settings.ThinkingAvailable, Is.True);
    }

    [Test]
    public async Task SelectThinking_WhileAChangeIsUnderWay_IsIgnored()
    {
        gateway.Connect();
        await TestUtil.WaitUntil(() => settings.ThinkingAvailable);
        gateway.Hold = true;

        var first = settings.SelectThinking(1);
        await TestUtil.WaitUntil(() => gateway.Waiting);
        await settings.SelectThinking(2);
        gateway.Hold = false;
        gateway.Release();
        await first;

        Assert.That(gateway.Calls.Where(c => c.StartsWith("thinking")), Is.EqualTo(new[] { "thinking litellm/gwdg-deepseek-v4-flash low" }));
        Assert.That(settings.ThinkingLevel, Is.EqualTo("low"));
    }

    [Test]
    public async Task SelectModel_IsAChange_AlsoWhenSetAgainOnReconnect()
    {
        await settings.SelectModel("ollama/qwen3.8:27b");
        Assert.That(settings.Changing, Is.False, "nothing goes to the gateway before connecting");
        gateway.Hold = true;

        gateway.Connect();
        await TestUtil.WaitUntil(() => gateway.Waiting);
        Assert.That(settings.Changing, Is.True);
        gateway.Hold = false;
        gateway.Release();
        await TestUtil.WaitUntil(() => settings.ThinkingAvailable);

        Assert.That(settings.Changing, Is.False);
    }

    [Test]
    public async Task SelectThinking_Refused_ShowsWhatTheGatewayHas()
    {
        gateway.Connect();
        await TestUtil.WaitUntil(() => settings.ThinkingAvailable);
        gateway.Fail = true;
        LogAssert.Expect(LogType.Warning, new Regex("thinking level could not be set"));

        await settings.SelectThinking(3);

        Assert.That(settings.ThinkingLevel, Is.Null);
        Assert.That(settings.ThinkingIndex, Is.EqualTo(-1), "no chip is selected");
        Assert.That(settings.ThinkingAvailable, Is.True);
    }

    [Test]
    public async Task SelectThinking_WhileNotAvailable_IsIgnored()
    {
        await settings.SelectThinking(1);
        gateway.ThinkingLevels = Array.Empty<ThinkingOption>();
        gateway.Connect();
        await TestUtil.WaitUntil(() => gateway.Calls.Count == 1);
        await settings.SelectThinking(1);

        Assert.That(settings.ThinkingAvailable, Is.False, "the gateway offers no levels");
        Assert.That(gateway.Calls, Is.EqualTo(new[] { "describe" }));
    }

    // The menu

    [Test]
    public async Task ThinkingMenu_ShowsTheLevelsOnOffer_AndNoneIsSelected_WhileNoneIsConfigured()
    {
        Assert.That(settings.ThinkingMenu, Is.Empty, "while unknown");
        Assert.That(settings.ThinkingIndex, Is.EqualTo(-1));

        gateway.ThinkingLevels = new[] { new ThinkingOption("off", "Off"), new ThinkingOption("max", "Maximum") };
        gateway.Connect();
        await TestUtil.WaitUntil(() => settings.ThinkingAvailable);

        Assert.That(settings.ThinkingMenu, Is.EqualTo(new[] { "Off", "Maximum" }), "the gateway's labels, without a default");
        Assert.That(settings.ThinkingIndex, Is.EqualTo(-1), "nothing configured");
    }

    [Test]
    public async Task ThinkingIndex_OfAConfiguredLevelNotOnOffer_IsNone_AndItsIdIsShown()
    {
        gateway.ThinkingLevel = "xhigh";
        gateway.Connect();
        await TestUtil.WaitUntil(() => settings.ThinkingAvailable);

        Assert.That(settings.ThinkingIndex, Is.EqualTo(-1));
        Assert.That(settings.ThinkingText, Is.EqualTo("xhigh"));
    }

    // Changes by another client

    [Test]
    public async Task ModelIndex_FollowsAChangeByAnotherClient()
    {
        gateway.Connect();
        await TestUtil.WaitUntil(() => settings.ModelAvailable);
        var before = changed;

        gateway.ChangeElsewhere("ollama/gpt-oss:120b");
        await TestUtil.WaitUntil(() => settings.ModelIndex == 2);

        Assert.That(changed, Is.GreaterThan(before), "the window is told");
        Assert.That(gateway.Calls.Where(c => c.StartsWith("model")), Is.Empty, "it is only read, nothing is set");
    }

    [Test]
    public async Task ThinkingLevels_FollowAChangeByAnotherClient()
    {
        gateway.Connect();
        await TestUtil.WaitUntil(() => settings.ThinkingAvailable);

        gateway.ThinkingLevel = "high";
        gateway.ChangeElsewhere(gateway.Model);
        await TestUtil.WaitUntil(() => settings.ThinkingLevel == "high");

        Assert.That(settings.ThinkingIndex, Is.EqualTo(3));
    }

    [Test]
    public async Task ChangesByAnotherClient_AtTheSameTime_AreReadOnce()
    {
        gateway.Connect();
        await TestUtil.WaitUntil(() => settings.ModelAvailable);
        gateway.Hold = true;

        gateway.ChangeElsewhere("ollama/qwen3.8:27b");
        await TestUtil.WaitUntil(() => gateway.Waiting);
        gateway.ChangeElsewhere("ollama/gpt-oss:120b");
        gateway.ChangeElsewhere("ollama/qwen3.8:27b");
        gateway.Hold = false;
        gateway.Release();
        await TestUtil.WaitUntil(() => settings.ModelIndex == 1);
        await Awaitable.NextFrameAsync();

        Assert.That(gateway.Calls.Count(c => c == "describe"), Is.EqualTo(3), "on connect, the first change, one more for the two that came meanwhile");
    }

    [Test]
    public async Task ChangesByAnotherClient_DuringOurOwnChange_AreNotReadTwice()
    {
        gateway.Connect();
        await TestUtil.WaitUntil(() => settings.ModelAvailable);
        gateway.Hold = true;

        var change = settings.SelectModel("ollama/qwen3.8:27b");
        await TestUtil.WaitUntil(() => gateway.Waiting);
        gateway.ChangeElsewhere("ollama/qwen3.8:27b");
        gateway.Hold = false;
        gateway.Release();
        await change;
        await TestUtil.WaitUntil(() => settings.ModelIndex == 1);
        await Awaitable.NextFrameAsync();

        Assert.That(gateway.Calls.Count(c => c == "describe"), Is.EqualTo(2), "on connect, and at the end of our own change");
    }

    [Test]
    public async Task ChangesByAnotherClient_WhileDisconnected_AreIgnored()
    {
        gateway.ChangeElsewhere("ollama/gpt-oss:120b");
        await Awaitable.NextFrameAsync();

        Assert.That(gateway.Calls, Is.Empty);
    }

    [Test]
    public async Task ChangesByAnotherClient_AreLogged()
    {
        LogAll();
        gateway.Connect();
        await TestUtil.WaitUntil(() => settings.ModelAvailable);

        gateway.ChangeElsewhere("ollama/gpt-oss:120b");
        await TestUtil.WaitUntil(() => settings.ModelIndex == 2);

        Assert.That(lines, Has.Some.Contain("OpenClaw: the OpenClaw Server reports a change of the session settings"));
    }

    // The models on offer

    [Test]
    public async Task Models_AreEmpty_WhileDisconnected_AndOfferedInTheGatewaysOrder_OnceConnected()
    {
        Assert.That(settings.Models, Is.Empty);
        Assert.That(settings.ModelIndex, Is.EqualTo(-1));
        Assert.That(settings.ModelAvailable, Is.False);

        gateway.Connect();
        await TestUtil.WaitUntil(() => settings.ModelAvailable);

        Assert.That(settings.Models, Is.EqualTo(gateway.Offered));
        Assert.That(settings.ModelIndex, Is.EqualTo(0), "the gateway's model is the one shown");

        gateway.Disconnect();

        Assert.That(settings.Models, Is.Empty);
        Assert.That(settings.ModelIndex, Is.EqualTo(-1));
    }

    [Test]
    public async Task Models_CarryTheInputsTheyDeclare()
    {
        gateway.DeclaredInputs["litellm/gwdg-deepseek-v4-flash"] = ModelInputs.None;
        gateway.DeclaredInputs["ollama/qwen3.8:27b"] = ModelInputs.Image;
        gateway.DeclaredInputs["ollama/gpt-oss:120b"] = ModelInputs.Image | ModelInputs.Video;

        gateway.Connect();
        await TestUtil.WaitUntil(() => settings.ModelAvailable);

        Assert.That(settings.Inputs(0), Is.EqualTo(ModelInputs.None));
        Assert.That(settings.Inputs(1), Is.EqualTo(ModelInputs.Image));
        Assert.That(settings.Inputs(2), Is.EqualTo(ModelInputs.Image | ModelInputs.Video));
        Assert.That(settings.Inputs(-1), Is.EqualTo(ModelInputs.None));
        Assert.That(settings.Inputs(3), Is.EqualTo(ModelInputs.None));
    }

    [Test]
    public async Task Inputs_AreForgotten_WhileDisconnected()
    {
        gateway.DeclaredInputs["ollama/qwen3.8:27b"] = ModelInputs.Image;
        gateway.Connect();
        await TestUtil.WaitUntil(() => settings.ModelAvailable);

        gateway.Disconnect();

        Assert.That(settings.Inputs(1), Is.EqualTo(ModelInputs.None));
    }

    [Test]
    public async Task ModelIndex_FollowsTheGateway_AfterASelection_AndAfterAChangeByAnotherClient()
    {
        gateway.Connect();
        await TestUtil.WaitUntil(() => settings.ModelAvailable);

        await settings.SelectModel("ollama/gpt-oss:120b");
        Assert.That(settings.ModelIndex, Is.EqualTo(2));

        gateway.KeepModel = true;
        await settings.SelectModel("ollama/qwen3.8:27b");
        Assert.That(settings.ModelIndex, Is.EqualTo(2), "the gateway kept the old model, so that one is shown");
    }

    [Test]
    public async Task ModelIndex_OfAModelNotOnOffer_IsNone()
    {
        gateway.Model = "litellm/removed";
        gateway.Connect();
        await TestUtil.WaitUntil(() => settings.ModelAvailable);

        Assert.That(settings.ModelIndex, Is.EqualTo(-1));
    }

    [Test]
    public async Task ModelAvailable_IsFalse_WhileAChangeIsUnderWay()
    {
        gateway.Connect();
        await TestUtil.WaitUntil(() => settings.ModelAvailable);
        gateway.Hold = true;

        var change = settings.SelectModel("ollama/qwen3.8:27b");
        await TestUtil.WaitUntil(() => gateway.Waiting);
        Assert.That(settings.ModelAvailable, Is.False);
        gateway.Hold = false;
        gateway.Release();
        await change;

        Assert.That(settings.ModelAvailable, Is.True);
    }

    [Test]
    public async Task Models_ThatCannotBeRead_StayEmpty_AndTheOtherSettingsAreStillRead()
    {
        LogAll();
        gateway.FailModels = true;

        gateway.Connect();
        await TestUtil.WaitUntil(() => settings.ThinkingAvailable);

        Assert.That(settings.Models, Is.Empty);
        Assert.That(lines, Has.Some.Contain("Warning: OpenClaw: the models of the OpenClaw Server could not be read (TimeoutException): no models"));
    }

    [Test]
    public async Task Models_AreReadAgain_OnEveryReconnect()
    {
        gateway.Connect();
        await TestUtil.WaitUntil(() => settings.ModelAvailable);
        gateway.Disconnect();
        gateway.Offered = new[] { "ollama/gpt-oss:120b" };

        gateway.Connect();
        await TestUtil.WaitUntil(() => settings.Models.Count == 1);

        Assert.That(settings.Models, Is.EqualTo(new[] { "ollama/gpt-oss:120b" }));
    }

    // Logging (#110)

    [Test]
    public async Task SelectModel_LogsTheSelection_TheChangeAndTheGatewaysAnswer()
    {
        LogAll();
        gateway.Connect();
        await TestUtil.WaitUntil(() => settings.ThinkingAvailable);
        lines.Clear();

        await settings.SelectModel("ollama/qwen3.8:27b");

        Assert.That(lines, Has.Some.Contain("OpenClaw: SelectModel 'ollama/qwen3.8:27b' (connected: True)"));
        Assert.That(lines, Has.Some.Contain("OpenClaw: change started, changing 0 -> 1"));
        Assert.That(lines, Has.Some.Contain("OpenClaw: ApplyModel sending 'ollama/qwen3.8:27b'"));
        Assert.That(lines, Has.Some.Match(@"OpenClaw: ApplyModel done in \d+ ms"));
        Assert.That(lines, Has.Some.Contain("OpenClaw: Describe: model ollama/qwen3.8:27b, thinking level none, 4 levels"));
        Assert.That(lines, Has.Some.Contain("OpenClaw: change done, changing 1 -> 0"));
        Assert.That(lines, Has.None.Contain("Warning"));
    }

    [Test]
    public async Task SelectThinking_LogsTheLevelSent_AndWhyItIsIgnored()
    {
        LogAll();
        await settings.SelectThinking(1);
        Assert.That(lines, Has.Some.Contain("OpenClaw: SelectThinking 1 ignored: not available"));
        gateway.Connect();
        await TestUtil.WaitUntil(() => settings.ThinkingAvailable);
        lines.Clear();

        await settings.SelectThinking(2);

        Assert.That(lines, Has.Some.Contain("OpenClaw: SelectThinking 'medium' for litellm/gwdg-deepseek-v4-flash"));
        Assert.That(lines, Has.Some.Match(@"OpenClaw: ApplyThinking done in \d+ ms"));
    }

    [Test]
    public async Task Connection_LogsTheStoredModel_AndWhetherItIsReapplied()
    {
        LogAll();
        gateway.Connect();
        await TestUtil.WaitUntil(() => settings.ThinkingAvailable);
        Assert.That(lines, Has.Some.Contain("OpenClaw: connection up, stored model none, re-applying: False"));
        Assert.That(lines, Has.Some.Contain("OpenClaw: models of the OpenClaw Server: 3"));
        await settings.SelectModel("ollama/qwen3.8:27b");
        lines.Clear();

        gateway.Disconnect();
        gateway.Connect();
        await TestUtil.WaitUntil(() => settings.ThinkingAvailable);

        Assert.That(lines, Has.Some.Contain("OpenClaw: connection down"));
        Assert.That(lines, Has.Some.Contain("OpenClaw: connection up, stored model 'ollama/qwen3.8:27b', re-applying: True"));
    }

    [Test]
    public async Task SelectModel_Refused_LogsTheExceptionTypeAndTheModel()
    {
        LogAll();
        gateway.Connect();
        await TestUtil.WaitUntil(() => settings.ThinkingAvailable);
        gateway.Fail = true;

        await settings.SelectModel("ollama/qwen3.8:27b");

        Assert.That(lines, Has.Some.Contain("Warning: OpenClaw: the LLM could not be set (Exception, model 'ollama/qwen3.8:27b'): refused"));
    }

    [Test]
    public async Task SelectModel_Refused_WarnsOnlyOnce()
    {
        LogAll();
        gateway.Connect();
        await TestUtil.WaitUntil(() => settings.ThinkingAvailable);
        gateway.Fail = true;
        lines.Clear();

        await settings.SelectModel("ollama/qwen3.8:27b");

        Assert.That(lines.Count(l => l.StartsWith("Warning")), Is.EqualTo(1), "no mismatch warning on top of the refusal");
    }

    [Test]
    public async Task SelectThinking_Refused_LogsTheExceptionTypeAndTheModel()
    {
        LogAll();
        gateway.Connect();
        await TestUtil.WaitUntil(() => settings.ThinkingAvailable);
        gateway.Fail = true;

        await settings.SelectThinking(3);

        Assert.That(lines, Has.Some.Contain("Warning: OpenClaw: the thinking level could not be set (Exception, model 'litellm/gwdg-deepseek-v4-flash'): refused"));
    }

    [Test]
    public async Task Describe_Failing_LogsTheExceptionType()
    {
        LogAll();
        gateway.FailDescribe = true;

        gateway.Connect();
        await TestUtil.WaitUntil(() => lines.Any(l => l.Contains("could not be read")));

        Assert.That(lines, Has.Some.Contain("Warning: OpenClaw: the settings of the agent session could not be read (TimeoutException): no reply"));
    }

    [Test]
    public async Task SelectModel_TheGatewayKeepsTheOldModel_WarnsOfTheMismatch()
    {
        LogAll();
        gateway.Connect();
        await TestUtil.WaitUntil(() => settings.ThinkingAvailable);
        gateway.KeepModel = true;

        await settings.SelectModel("ollama/qwen3.8:27b");

        Assert.That(lines, Has.Some.Contain("Warning: OpenClaw: the model requested is 'ollama/qwen3.8:27b', but the OpenClaw Server has 'litellm/gwdg-deepseek-v4-flash'"));
    }

    [Test]
    public async Task SelectModel_Default_DoesNotWarnOfAMismatch()
    {
        LogAll();
        gateway.Connect();
        await TestUtil.WaitUntil(() => settings.ThinkingAvailable);
        lines.Clear();

        await settings.SelectModel("");

        Assert.That(lines, Has.None.Contain("Warning"));
    }

    [Test]
    public async Task Logging_AtWarn_WritesNoPlainMessages()
    {
        XrClawConfig.Current = XrClawConfig.Parse("{ \"logLevel\": \"WARN\" }", out _);
        gateway.Connect();
        await settings.SelectModel("ollama/qwen3.8:27b");

        Assert.That(lines, Is.Empty);
    }
}
