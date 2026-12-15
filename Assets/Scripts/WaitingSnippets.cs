using UnityEngine;

/// <summary>Chooses which waiting snippets the <see cref="AgentVoice"/> plays for a language (#352).</summary>
public static class WaitingSnippets
{
    /// <summary>
    /// The clips recorded for <paramref name="language"/> in <paramref name="recorded"/>; the <paramref name="fallback"/> clips
    /// where the language is unknown, not listed, or listed without clips.
    /// </summary>
    public static AudioClip[] For(string language, AgentVoice.LanguageSnippets[] recorded, AudioClip[] fallback)
    {
        foreach (var entry in recorded)
            if (entry.language == language && entry.clips.Length > 0)
                return entry.clips;
        return fallback;
    }
}
