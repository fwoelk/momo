using System;
using System.IO;
using System.Linq;
using UnityEngine;

/// <summary>
/// The version of the app (#122). A headset build writes it as <c>{ "version": "v0.2.0-3-gabc1234" }</c> into
/// <c>Resources/BuildVersion.json</c> for the time of the build (<c>HeadsetBuild</c>); without that file, as in the
/// Editor, it is asked from git (<see cref="GitVersion"/>), and where that fails it is the project's
/// <c>bundleVersion</c> with a "v" in front.
/// </summary>
public static class AppVersion
{
    public const string ResourceName = "BuildVersion";

    /// <summary>The content of <c>BuildVersion.json</c>.</summary>
    [Serializable]
    public class Content
    {
        public string version;
        /// <summary>The environment of the build (#203): "demo" for a release build, "dev" otherwise.</summary>
        public string environment;
    }

    /// <summary>The environment the build was made for (#203); null in the Editor, which has no build file.</summary>
    public static AppEnvironment? BuiltEnvironment => ParseEnvironment(BuildFileText());

    // The text of the build file; null in the Editor, which has none.
    static string BuildFileText()
    {
        var file = Resources.Load<TextAsset>(ResourceName);
        return file != null ? file.text : null;
    }

    /// <summary>The "environment" in <paramref name="json"/>, or null when it has none or is not JSON.</summary>
    public static AppEnvironment? ParseEnvironment(string json)
    {
        if (string.IsNullOrEmpty(json))
            return null;
        try
        {
            return AppEnvironments.Parse(JsonUtility.FromJson<Content>(json).environment);
        }
        catch (ArgumentException)
        {
            return null;
        }
    }

    /// <summary>The version of this build, e.g. "v0.2.0-3-gabc1234".</summary>
    public static string Current
    {
        get
        {
            var built = Parse(BuildFileText(), null);
            if (built != null)
                return built;
#if UNITY_EDITOR
            try
            {
                return GitVersion();
            }
            catch (Exception e) when (e is InvalidOperationException || e is System.ComponentModel.Win32Exception)
            {
                AppLog.Warn("Version: " + e.Message);
            }
#endif
            return "v" + Application.version;
        }
    }

    /// <summary>The header of the status window: "XR Claw v0.2.0".</summary>
    public static string Title => TitleOf(Current);

    public static string TitleOf(string version) => "XR Claw " + version;

    /// <summary>The "version" in <paramref name="json"/>, or <paramref name="fallback"/> when it has none or is not JSON.</summary>
    public static string Parse(string json, string fallback)
    {
        if (string.IsNullOrEmpty(json))
            return fallback;
        try
        {
            var version = JsonUtility.FromJson<Content>(json).version;
            return string.IsNullOrEmpty(version) ? fallback : version;
        }
        catch (ArgumentException)
        {
            return fallback;
        }
    }

#if UNITY_EDITOR
    // Files that the headset build rewrites by itself, so they don't count as changes of the source.
    static readonly string[] GeneratedPaths = { "Assets/Settings", "ProjectSettings/ProjectSettings.asset" };

    /// <summary>
    /// The version of the working tree (#122): the output of <c>git describe --tags --match 'v[0-9]*' --always</c>,
    /// e.g. <c>v0.2.0-3-gabc1234</c> (the tag <c>v0.2.0</c>, 3 commits later), or just the commit while no <c>v*</c>
    /// tag exists, with "-dirty" when tracked files differ from the commit. The generated files of
    /// <c>GeneratedPaths</c> don't count.
    /// </summary>
    public static string GitVersion()
    {
        var version = Git("describe --tags --match v[0-9]* --always");
        var excluded = string.Join(" ", GeneratedPaths.Select(path => $"\":(exclude){path}\""));
        return Git($"status --porcelain --untracked-files=no -- . {excluded}") == "" ? version : version + "-dirty";
    }

    static string Git(string arguments)
    {
        var git = System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo("git", arguments)
        {
            RedirectStandardOutput = true,
            UseShellExecute = false,
            WorkingDirectory = Path.GetDirectoryName(Application.dataPath),
        });
        var output = git.StandardOutput.ReadToEnd().Trim();
        git.WaitForExit();
        if (git.ExitCode != 0)
            throw new InvalidOperationException($"git {arguments.Split(' ')[0]} failed: the version is unknown.");
        return output;
    }
#endif
}
