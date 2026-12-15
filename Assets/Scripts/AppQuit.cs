using UnityEngine;

/// <summary>Ends the app: leaves Play mode in the Editor, quits on a device.</summary>
public static class AppQuit
{
    /// <summary>Ends the app with <paramref name="exitCode"/> (0: the user closed it).</summary>
    public static void Quit(int exitCode = 0)
    {
#if UNITY_EDITOR
        UnityEditor.EditorApplication.isPlaying = false;
#else
        Application.Quit(exitCode);
#endif
    }
}
