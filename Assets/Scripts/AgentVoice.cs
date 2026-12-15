using System.Collections.Generic;
using System.Text;
using UnityEngine;

/// <summary>
/// Speaks OpenClaw's replies through the <see cref="AudioSource"/> on this object, in the emotion shown by
/// the <see cref="EmotionSmiley"/> it is given (set with the <see cref="EmotionInput"/> for now). Needs an
/// <see cref="ITextToSpeech"/> component on this object. <see cref="Pipeline"/> asks it for every
/// <see cref="Reply"/>, and hands on the reply as it streams in (#53).
/// A reply is cut into pieces (<see cref="StreamedReply"/>), each spoken as soon as it has arrived (#30), without
/// markdown and with symbols written out (<see cref="SpokenText.ForSpeech"/>), in the emotion the smiley is going to
/// show when the first piece arrives: its category in the smiley's emotion model and its intensity, taken once per reply
/// (#157). Playback starts when the first audio has arrived (<c>prebufferSeconds</c> of it), while the rest is still being synthesized. A
/// piece that is ready while the agent speaks follows when the current one has finished. One piece is synthesized at a
/// time, as the TTS server handles one request at a time: the next as soon as the previous has finished, so it can
/// follow without a pause.
/// While the agent works on a reply of the user's turn, a waiting snippet fills the silence with a short recorded sound.
/// </summary>
[RequireComponent(typeof(AudioSource))]
public class AgentVoice : MonoBehaviour, ISpeechSynthesis
{
    const int MaxSeconds = 600;   // length of the streaming clip; longer speech is cut off

    [Tooltip("Short recordings in the agent's voice, like \"Hmm.\" or \"Let me think.\"; one is played while the agent works on its reply.")]
    [SerializeField] AudioClip[] waitingSnippets = new AudioClip[0];
    [Tooltip("Waiting snippets recorded in other languages, by the name of the language in TtsSettings.Languages. A conversation language listed here with clips plays these; any other plays the snippets above.")]
    [SerializeField] LanguageSnippets[] languageSnippets = new LanguageSnippets[0];
    [Tooltip("Play a waiting snippet while the agent thinks. Off: nothing sounds until the reply is spoken, so the microphone is not muted for it.")]
    [SerializeField] bool playWaitingSnippets = true;
    [Tooltip("Seconds between a message and the waiting snippet: an immediate sound would seem like no thought at all.")]
    [SerializeField] float waitingSnippetDelay = 0.5f;
    [Tooltip("The delay varies at random by up to this many seconds, shorter or longer, so the agent does not react like clockwork.")]
    [SerializeField] float waitingSnippetDelayVariation = 0.2f;
    [Tooltip("The agent's smiley, whose emotion the speech has.")]
    [SerializeField] EmotionSmiley smiley;
    [Tooltip("Seconds of speech that must have arrived before a piece starts to play (a shorter piece starts when it is complete). The audio output reads ahead, most on Bluetooth headphones; what has not arrived by then is played as silence, heard as a gap in the speech.")]
    [SerializeField] float prebufferSeconds = 0.5f;

    /// <summary>Waiting snippets recorded in one language (#352).</summary>
    [System.Serializable]
    public class LanguageSnippets
    {
        public string language;
        public AudioClip[] clips = new AudioClip[0];
    }

    // The snippets of the voice's language in its TTS settings, which a lesson switches too (#353).
    AudioClip[] SnippetsForLanguage() =>
        WaitingSnippets.For(TryGetComponent<QwenTtsServerTTS>(out var qwen) ? qwen.Settings?.VoiceLanguage : null, languageSnippets, waitingSnippets);

    // A piece of a reply, as it is spoken.
    class Piece
    {
        public readonly SpeechStream Stream = new SpeechStream();
        public string Text;
        public string Category;
        public float Intensity;
        public SpokenReply Reply;
    }

    AudioSource audioSource;
    ITextToSpeech textToSpeech;
    SpokenReply reply;   // the reply spoken now, or last
    Piece piece;   // the piece playing now
    readonly Queue<Piece> queued = new Queue<Piece>();   // pieces that follow the current one, synthesized meanwhile
    readonly Queue<Piece> unsynthesized = new Queue<Piece>();   // of those, the ones not sent to the TTS yet
    Piece synthesizing;   // the piece sent to the TTS last
    AudioClip clip;
    AudioClip snippet;   // the waiting snippet played last
    float snippetTime = -1;   // when a waiting snippet is due; negative: none

    public bool IsSpeaking => piece != null;

    /// <summary>Whether a waiting snippet is played while the agent thinks; the value at the start is the Inspector's, and it can change at any time.</summary>
    public bool PlayWaitingSnippets
    {
        get => playWaitingSnippets;
        set => playWaitingSnippets = value;
    }
    public bool IsPlayingWaitingSnippet => snippet != null && audioSource.clip == snippet && audioSource.isPlaying;

    void Awake()
    {
        audioSource = GetComponent<AudioSource>();
        textToSpeech = GetComponent<ITextToSpeech>();
    }

    /// <summary>
    /// Starts to speak a reply, stopping the one spoken before. <paramref name="withWaitingSnippet"/> plays one of the
    /// waiting snippets after a short delay that varies a little: never the same one twice in a row. The reply starts
    /// when the snippet has finished; a reply that comes within the delay is spoken at once, without a snippet.
    /// </summary>
    public ISpokenReply Reply(bool withWaitingSnippet)
    {
        Stop();
        reply = new SpokenReply(this);
        if (withWaitingSnippet)
            PlayWaitingSnippet();
        return reply;
    }

    void PlayWaitingSnippet()
    {
        if (!PlayWaitingSnippets || SnippetsForLanguage().Length == 0)
        {
            AppLog.Log($"Agent voice: no waiting snippet ({(PlayWaitingSnippets ? "none recorded" : "switched off")})");
            return;
        }
        var delay = waitingSnippetDelay + Random.Range(-waitingSnippetDelayVariation, waitingSnippetDelayVariation);
        AppLog.Log($"Agent voice: waiting snippet in {Mathf.Max(delay, 0):0.00} s");
        if (delay > 0)
            snippetTime = Time.time + delay;
        else
            StartWaitingSnippet();
    }

    void StartWaitingSnippet()
    {
        snippetTime = -1;
        var snippets = SnippetsForLanguage();
        var next = snippet;
        while (next == snippet)
        {
            next = snippets[Random.Range(0, snippets.Length)];
            if (snippets.Length == 1)
                break;
        }
        snippet = next;
        audioSource.clip = snippet;
        audioSource.Play();
        AppLog.Log($"Agent voice: waiting snippet \"{snippet.name}\" plays");
    }

    // Speaks a piece after the current one or the waiting snippet, if any. It is synthesized meanwhile, so it can
    // follow without a pause. A waiting snippet that is not playing yet is not played anymore.
    void Speak(Piece next)
    {
        snippetTime = -1;
        unsynthesized.Enqueue(next);
        SynthesizeNext();
        if (piece == null)
            piece = next;
        else
            queued.Enqueue(next);
    }

    // Sends the next piece to the TTS once the previous one has been synthesized.
    void SynthesizeNext()
    {
        if (unsynthesized.Count == 0 || (synthesizing != null && !synthesizing.Stream.IsComplete))
            return;
        var next = unsynthesized.Dequeue();
        synthesizing = next;
        textToSpeech.Synthesize(next.Stream, next.Text, next.Category, next.Intensity);
    }

    // The emotion of a reply: the category of the smiley's destination in its emotion model, and the distance of the
    // destination from neutral, at most 1. The face is going there, so the voice does not take an in-between point.
    (string category, float intensity) TakeEmotion()
    {
        var destination = smiley.Destination;
        var category = EmotionTranslations.Create(smiley.EmotionModel).ToCategory(destination);
        var intensity = Mathf.Min(destination.magnitude, 1);
        AppLog.Log($"Agent voice: the reply is spoken as {category} at {intensity:0.00}");
        return (category, intensity);
    }

    /// <summary>Stops the waiting snippet and all speech, also the speech that would follow: the reply ends as stopped.</summary>
    public void Stop()
    {
        if (IsSpeaking || IsPlayingWaitingSnippet || snippetTime >= 0)
            AppLog.Log("Agent voice: stopped");
        reply?.OnStopped();
        snippetTime = -1;
        foreach (var next in queued)
            next.Stream.Cancel();
        queued.Clear();
        unsynthesized.Clear();
        piece?.Stream.Cancel();
        piece = null;
        StopPlayback();
    }

    void StopPlayback()
    {
        if (audioSource != null)
            audioSource.Stop();
        if (clip != null)
            Destroy(clip);
        clip = null;
    }

    void OnDestroy() => Stop();

    void Update()
    {
        if (snippetTime >= 0 && Time.time >= snippetTime)
            StartWaitingSnippet();
        SynthesizeNext();
        if (piece == null)
            return;
        var stream = piece.Stream;
        if (clip == null)
        {
            if (IsPlayingWaitingSnippet)
                return;   // cutting the snippet off would sound like a glitch
            if (stream.Available > 0 && (stream.IsComplete || stream.Available >= prebufferSeconds * stream.SampleRate))
            {
                // The audio thread pulls the samples from the stream as it needs them.
                clip = AudioClip.Create("Speech", stream.SampleRate * MaxSeconds, 1, stream.SampleRate, true, stream.Read);
                audioSource.clip = clip;
                audioSource.Play();
                AppLog.Log("Agent voice: a piece of the reply is spoken");
                piece.Reply.OnStarted(piece);
            }
            else if (stream.IsComplete)
            {
                Finish();
            }
        }
        else if (stream.IsComplete && stream.Available == 0 && (audioSource.timeSamples >= stream.End || !audioSource.isPlaying))
        {
            Finish();
        }
    }

    // Ends the current piece and goes on with the one that follows, if any.
    void Finish()
    {
        var finished = piece;
        if (finished.Stream.Error != null)
            AppLog.Warn("Agent voice: " + finished.Stream.Error);
        StopPlayback();
        AppLog.Log("Agent voice: a piece of the reply is spoken in full");
        piece = queued.Count > 0 ? queued.Dequeue() : null;
        finished.Reply.OnFinished(finished);
    }

    // A reply as it is spoken: it cuts the reply into pieces, and follows how far they have come.
    class SpokenReply : ISpokenReply
    {
        readonly AgentVoice voice;
        readonly StreamedReply cutter = new StreamedReply();
        readonly StringBuilder spoken = new StringBuilder();
        (string category, float intensity)? emotion;   // fixed at the first piece
        int unfinished;   // pieces asked for that have not finished playing
        bool complete, started, failed, stopped;
        string failureReason;   // of the first piece that failed

        public SpokenReply(AgentVoice voice) => this.voice = voice;

        public SpeechOutcome Outcome =>
            failed ? SpeechOutcome.Failed
            : stopped ? SpeechOutcome.Stopped
            : complete && unfinished == 0 ? SpeechOutcome.Done
            : started ? SpeechOutcome.Speaking
            : SpeechOutcome.Waiting;

        public string SpokenSoFar => spoken.ToString();

        public string FailureReason => failed ? failureReason : null;

        bool IsOver => Outcome is SpeechOutcome.Done or SpeechOutcome.Failed or SpeechOutcome.Stopped;

        public void Arrived(string soFar)
        {
            if (!stopped)
                Say(cutter.Arrived(soFar));
        }

        public void Complete()
        {
            if (stopped)
                return;
            Say(cutter.Complete());
            complete = true;
        }

        public void Stop()
        {
            if (voice.reply == this && !IsOver)
                voice.Stop();
        }

        void Say(List<string> pieces)
        {
            foreach (var text in pieces)
            {
                var forSpeech = SpokenText.ForSpeech(text);
                if (string.IsNullOrWhiteSpace(forSpeech))
                    continue;
                emotion ??= voice.TakeEmotion();
                unfinished++;
                voice.Speak(new Piece { Text = forSpeech, Category = emotion.Value.category, Intensity = emotion.Value.intensity, Reply = this });
            }
        }

        // Called by the voice when it stops this reply.
        public void OnStopped()
        {
            if (!IsOver)
                stopped = true;
        }

        public void OnStarted(Piece piece)
        {
            started = true;
            if (spoken.Length > 0)
                spoken.Append(' ');
            spoken.Append(piece.Text);
        }

        public void OnFinished(Piece piece)
        {
            unfinished--;
            if (piece.Stream.Error != null)
            {
                if (!failed)
                    failureReason = piece.Stream.Reason;
                failed = true;
            }
        }
    }
}
