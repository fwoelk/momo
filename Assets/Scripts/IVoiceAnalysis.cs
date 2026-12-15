using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Recognizes the emotion and the voice of an utterance, and keeps the voiceprints of the users;
/// <see cref="VoiceAnalysisServer"/> is the real one.
/// </summary>
public interface IVoiceAnalysis
{
    /// <summary>Recognizes the emotion and the voiceprint of <paramref name="samples"/>, and how well it matches the stored users.</summary>
    Awaitable<VoiceAnalysisServer.Recognition> RecognizeAsync(float[] samples, int sampleRate);

    /// <summary>Where a score lies against the thresholds.</summary>
    UserRecognition.Zone ZoneOf(float score);

    /// <summary>Adds <paramref name="voiceprints"/> to the user, created if needed; returns how many the user has now.</summary>
    Awaitable<int> StoreAsync(string user, IEnumerable<float[]> voiceprints);

    /// <summary>The users with a stored voiceprint, by name.</summary>
    Awaitable<UserRecognition.StoredUser[]> ListUsersAsync();

    /// <summary>Deletes the user's user memory on the gateway and then their voiceprint; returns the name as it was stored.</summary>
    Awaitable<string> DeleteAsync(string user);

    /// <summary>Appends the record of an utterance to the log of the voice analysis server (#236).</summary>
    Awaitable LogAsync(UtteranceLogRecord record);

    /// <summary>Appends a store record, the voiceprints stored for a user and those rejected, to the same log (#206).</summary>
    Awaitable LogAsync(StoreLogRecord record);
}
