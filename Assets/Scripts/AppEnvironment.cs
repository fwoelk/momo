using System;

/// <summary>
/// Which setup of XR Claw the app talks to (GLOSSARY: Environment, ADR 0026): the development version or the demo
/// version, each with its own agent on the gateway.
/// </summary>
public enum AppEnvironment { Dev, Demo }

/// <summary>Which environment an app takes, and the agent and session key that go with it (#202, #203, ADR 0026).</summary>
public static class AppEnvironments
{
    /// <summary>The environment named <paramref name="name"/>, ignoring case ("dev", "DEMO"); null for anything else.</summary>
    public static AppEnvironment? Parse(string name)
    {
        var match = Array.Find(Enum.GetNames(typeof(AppEnvironment)), n => string.Equals(n, name, StringComparison.OrdinalIgnoreCase));
        return match == null ? null : (AppEnvironment)Enum.Parse(typeof(AppEnvironment), match);
    }

    /// <summary>The name in the build file and in <c>xrclaw.json</c>: "dev" or "demo".</summary>
    public static string NameOf(AppEnvironment environment) => environment.ToString().ToLowerInvariant();

    /// <summary>The environment a headset build is made for: a release is the demo version, a dev build or patch the development version.</summary>
    public static AppEnvironment OfBuild(bool release) => release ? AppEnvironment.Demo : AppEnvironment.Dev;

    /// <summary>
    /// The first environment that is set: the build's, so a headset app keeps its agent whatever settings file is pushed
    /// to it; then the settings file's (the Editor has no build file); then the inspector's.
    /// </summary>
    public static AppEnvironment Resolve(AppEnvironment? built, AppEnvironment? config, AppEnvironment inspector) =>
        built ?? config ?? inspector;

    /// <summary>The id of the gateway agent: <c>xrclaw</c> for demo, <c>xrclaw-dev</c> for dev.</summary>
    public static string AgentIdOf(AppEnvironment environment) => environment == AppEnvironment.Demo ? "xrclaw" : "xrclaw-dev";

    /// <summary>The agent as the gateway names it in a request: <c>openclaw/xrclaw</c> or <c>openclaw/xrclaw-dev</c>.</summary>
    public static string AgentOf(AppEnvironment environment) => "openclaw/" + AgentIdOf(environment);

    /// <summary>The key of the agent session, e.g. <c>agent:xrclaw-dev:openai-user:xrclaw</c>.</summary>
    public static string SessionKeyOf(AppEnvironment environment, string sessionUser) =>
        $"agent:{AgentIdOf(environment)}:openai-user:{sessionUser}";
}
