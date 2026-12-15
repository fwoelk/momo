using UnityEngine;

/// <summary>
/// The application's log, filtered by <see cref="XrClawConfig.LogLevel"/> and written through Unity's log: errors
/// always, warnings from WARN up, plain messages (also the debugging output of #130) only at LOG.
/// </summary>
public static class AppLog
{
    /// <summary>Whether <see cref="Log"/> writes; check it before building an expensive message.</summary>
    public static bool LogEnabled => XrClawConfig.Current.LogLevel >= LogLevel.Log;

    /// <summary>Always written.</summary>
    public static void Error(string message) => Debug.LogError(message);

    /// <summary>Written at WARN and LOG.</summary>
    public static void Warn(string message)
    {
        if (XrClawConfig.Current.LogLevel >= LogLevel.Warn)
            Debug.LogWarning(message);
    }

    /// <summary>Written at LOG only.</summary>
    public static void Log(string message)
    {
        if (LogEnabled)
            Debug.Log(message);
    }
}
