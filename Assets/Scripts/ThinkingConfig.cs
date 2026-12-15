using Newtonsoft.Json.Linq;

/// <summary>
/// Where an agent's thinking level for a model is read from and written to in the gateway config (#92), in the
/// order the gateway resolves it after the level stored on the session (docs.openclaw.ai/tools/thinking).
/// </summary>
public static class ThinkingConfig
{
    /// <summary>
    /// The level that applies to <paramref name="agent"/> with <paramref name="model"/> ("provider/model"), from the
    /// first of: <paramref name="sessionLevel"/>, the level stored on the session; then in <paramref name="config"/> the
    /// agent's default, the agent's model default, the shared model default, the global default; null if none sets one.
    /// </summary>
    public static string Resolve(JObject config, string agent, string model, string sessionLevel = null) =>
        sessionLevel
        ?? At(config, "agents", "entries", agent, "thinkingDefault")
        ?? At(config, "agents", "entries", agent, "models", model, "params", "thinking")
        ?? At(config, "agents", "defaults", "models", model, "params", "thinking")
        ?? At(config, "agents", "defaults", "thinkingDefault");

    /// <summary>
    /// The merge patch that makes <paramref name="level"/> the agent's level: "off" as the agent's default; any other
    /// level as the agent's model default, with the agent's default removed so it applies.
    /// </summary>
    public static JObject Patch(string agent, string model, string level)
    {
        var entry = level == "off"
            ? new JObject { ["thinkingDefault"] = "off" }
            : new JObject
            {
                ["thinkingDefault"] = null,
                ["models"] = new JObject { [model] = new JObject { ["params"] = new JObject { ["thinking"] = level } } },
            };
        return new JObject { ["agents"] = new JObject { ["entries"] = new JObject { [agent] = entry } } };
    }

    // The string at the path of keys; null if there is none. Keys such as "ollama/qwen3.8:27b" are taken whole.
    static string At(JToken token, params string[] path)
    {
        foreach (var key in path)
            token = key != null && token is JObject o ? o[key] : null;
        return token?.Type == JTokenType.String ? (string)token : null;
    }
}
