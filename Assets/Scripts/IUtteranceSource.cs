using System;

/// <summary>What an <see cref="IUtteranceSource"/> is doing.</summary>
public enum ListeningState { NoMicrophone, Muted, Listening, HearingSpeech, AgentSpeaking }

/// <summary>Reports the user's utterances to <see cref="ConversationCoordinator"/>.</summary>
public interface IUtteranceSource
{
    /// <summary>Called with the samples (mono, -1..1) and the sample rate of every utterance.</summary>
    event Action<float[], int> UtteranceDetected;

    ListeningState State { get; }

    /// <summary>Loudness of the microphone signal just now (RMS, 0..1); 0 while the microphone is closed.</summary>
    float Level { get; }

    /// <summary>The speech threshold: the level above which the signal counts as speech.</summary>
    float SpeechThreshold { get; }

    /// <summary>What the detection has seen of the signal and of the utterances, for the VAD tab and the level bar (#196).</summary>
    VadHistory History { get; }

    /// <summary>Whether the microphone is closed by the user (the chat window's mic button), so nothing is heard.</summary>
    bool Muted { get; set; }

    /// <summary>Whether the stuck-cursor watchdog automatically reopens the microphone after 2 s with no samples (#237).</summary>
    bool AutoReopen { get; set; }

    /// <summary>Discards an utterance in progress.</summary>
    void DiscardUtterance();

    /// <summary>Closes the microphone and reopens it after a short release delay (#237).</summary>
    void Reopen();

    /// <summary>Closes the microphone, resets Unity's audio subsystem, and reopens after a short release delay (#237).</summary>
    void ResetAudioSystem();
}
