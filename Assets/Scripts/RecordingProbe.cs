using System;
using UnityEngine;

/// <summary>
/// Asks Android which recordings are active and whether the system silences them (#114). A silenced recording
/// delivers zeros however loud the room is; the Quest does it for a few milliseconds at every start, and while the
/// application is not in front.
/// </summary>
public static class RecordingProbe
{
    /// <summary>One line, for the log: source (6 is voice recognition), audio session, silenced, number of effects.</summary>
    public static string Describe()
    {
#if UNITY_ANDROID && !UNITY_EDITOR
        try
        {
            using var player = new AndroidJavaClass("com.unity3d.player.UnityPlayer");
            using var activity = player.GetStatic<AndroidJavaObject>("currentActivity");
            using var audio = activity.Call<AndroidJavaObject>("getSystemService", "audio");
            using var configs = audio.Call<AndroidJavaObject>("getActiveRecordingConfigurations");
            var count = configs.Call<int>("size");
            var text = $"{count} active";
            for (var i = 0; i < count; i++)
            {
                using var config = configs.Call<AndroidJavaObject>("get", i);
                using var effects = config.Call<AndroidJavaObject>("getEffects");
                text += $" [source {config.Call<int>("getClientAudioSource")}, session {config.Call<int>("getClientAudioSessionId")}"
                    + $", silenced {config.Call<bool>("isClientSilenced")}, effects {effects.Call<int>("size")}]";
            }
            return text;
        }
        catch (Exception e)
        {
            return $"unavailable ({e.GetType().Name}: {e.Message})";
        }
#else
        return "not on Android";
#endif
    }
}
