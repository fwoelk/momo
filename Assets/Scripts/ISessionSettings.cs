using System;
using System.Collections.Generic;
using System.Threading.Tasks;

/// <summary>The inputs a model declares it can read (models.list, view provider-config).</summary>
[Flags]
public enum ModelInputs
{
    None = 0,
    Image = 1,
    Video = 2,
}

/// <summary>A model the gateway offers: the "provider/id" it is selected with, and the inputs it declares.</summary>
public readonly struct OfferedModel
{
    public readonly string Name;
    public readonly ModelInputs Inputs;
    public OfferedModel(string name, ModelInputs inputs) { Name = name; Inputs = inputs; }
}

/// <summary>A thinking level the gateway offers for a model: the id it is set with, and the label it is shown with.</summary>
public readonly struct ThinkingOption
{
    public readonly string Id;
    public readonly string Label;
    public ThinkingOption(string id, string label) { Id = id; Label = label; }
}

/// <summary>
/// The settings of the agent session as the gateway reports them (<c>sessions.describe</c>), with the thinking level
/// that applies: the session's own, else the agent's for its model from the gateway config (<c>config.get</c>,
/// <see cref="ThinkingConfig"/>).
/// </summary>
public class SessionSettings
{
    /// <summary>The LLM of the session, e.g. "ollama/qwen3.8:27b".</summary>
    public string Model;
    /// <summary>The level stored on the session, else the agent's for the model in the config; null if neither sets one.</summary>
    public string ThinkingLevel;
    /// <summary>The levels the model supports, in the gateway's order.</summary>
    public IReadOnlyList<ThinkingOption> ThinkingLevels = Array.Empty<ThinkingOption>();
}

/// <summary>
/// The settings of the agent session on the gateway, as <see cref="ModelSettings"/> uses them.
/// <see cref="OpenClawAgentSession"/> is the gateway's. Each call throws if it fails.
/// </summary>
public interface ISessionSettings
{
    bool IsConnected { get; }
    event Action<bool> ConnectionChanged;

    /// <summary>Raised when the gateway reports that the settings of the session changed, whichever client changed them.</summary>
    event Action SettingsChanged;

    /// <summary>Reads the models the gateway offers, in its order, with the inputs each declares.</summary>
    Task<IReadOnlyList<OfferedModel>> ListModelsAsync();
    /// <summary>Reads the session's settings.</summary>
    Task<SessionSettings> DescribeAsync();
    /// <summary>Sets the LLM of the session; null for the agent's configured one.</summary>
    Task SetModelAsync(string model);
    /// <summary>
    /// Makes <paramref name="level"/> the agent's thinking level for <paramref name="model"/> in the config, and clears
    /// the level stored on the session, which would take precedence.
    /// </summary>
    Task SetThinkingAsync(string model, string level);
}
