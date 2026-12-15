using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using UnityEngine;

[assembly: InternalsVisibleTo("XRClaw.Tests")]

/// <summary>
/// Keeps the microphone open and cuts its signal into utterances with an <see cref="UtteranceDetector"/> (ADR 0009),
/// which it hands on to <see cref="ConversationCoordinator"/>. It checks microphone authorization at startup and waits
/// for the permission prompt's answer before opening the microphone, quitting with an error if it is denied
/// (#165, #195, #290 US12). It listens from the start; the chat window's mic button can mute it.
/// While the component is disabled (text mode, see <see cref="ConversationCoordinator.Mode"/>) the microphone is closed too.
/// With <see cref="muteWhileSpeaking"/> (for speakers) nothing is detected while the <see cref="agentVoice"/> speaks or plays
/// a waiting snippet, and for 0.3 s after, so the agent does not answer its own voice. Without it (the default, for headphones)
/// detection goes on while the agent speaks; the agent does not stop for it.
/// </summary>
public class MicrophoneInput : MonoBehaviour, IUtteranceSource
{
    const int SampleRate = 16000;
    const int ClipSeconds = 1;   // the microphone writes into a looping clip of this length
    const float AgentEchoSeconds = 0.3f;
    internal const float StuckSeconds = 2f;   // a microphone that delivers no samples for this long is opened again
    internal const float ReopenDelaySeconds = 0.5f;   // release delay between Microphone.End and Microphone.Start (#237)

    // Lightweight delegate seams for deterministic unit tests (#237).
    internal Func<string[]> GetDevices = () => Microphone.devices;
    internal Func<string, bool, int, int, AudioClip> StartCapture = Microphone.Start;
    internal Action<string> EndCapture = Microphone.End;
    internal Func<string, int> GetCapturePosition = Microphone.GetPosition;
    internal Action ResetAudio = () => AudioSettings.Reset(AudioSettings.GetConfiguration());
    internal Func<float> Now = () => Time.realtimeSinceStartup;
    internal Func<float> DeltaTime = () => Time.unscaledDeltaTime;
    internal Func<bool> HasPermission;   // null uses the system's answer; tests set it (#290)
    internal Action<int> Quit = AppQuit.Quit;
    internal MicrophonePermission Permission = HeadsetPermissions.Microphone;

    [Tooltip("Seconds of silence that end an utterance.")]
    [SerializeField] float pauseSeconds = 1;
    [Tooltip("Detect nothing while the agent speaks, so it does not hear itself. For speakers; with headphones leave it off, so you can speak while the agent does.")]
    [SerializeField] bool muteWhileSpeaking;
    [Tooltip("Optional: the agent's voice, which muteWhileSpeaking refers to.")]
    [SerializeField] AgentVoice agentVoice;

    public event Action<float[], int> UtteranceDetected;

    UtteranceDetector detector;
    readonly VadHistory history = new VadHistory();
    MicrophoneTrace diagnostics;
    AudioClip clip;
    string openDevice;
    int readPosition;
    bool noMicrophone, muted;
    bool permissionChecked;
    bool waitingForPermission;   // the permission prompt was still open when the microphone tried to start (#290 US12)
    bool agentWasHeard;   // as last logged
    float agentSoundEnd = float.NegativeInfinity;   // when the agent's voice was last heard
    float stuckTime;   // how long the microphone has delivered no samples
    float reopenAt = float.PositiveInfinity;   // Time.realtimeSinceStartup when a delayed reopen fires (#237)

    // The detector is null until Awake, which may run after the Awake of the component that asks.
    public ListeningState State =>
        noMicrophone ? ListeningState.NoMicrophone :
        muted ? ListeningState.Muted :
        detector != null && detector.HearsSpeech ? ListeningState.HearingSpeech :
        AgentSounds ? ListeningState.AgentSpeaking :
        ListeningState.Listening;

    public float Level => clip == null ? 0 : detector.Level;
    public float SpeechThreshold => detector != null ? detector.SpeechThreshold : 0;
    public VadHistory History => history;

    /// <summary>Closes the microphone, or opens it again. Not saved: the application listens at every start.</summary>
    public bool Muted
    {
        get => muted;
        set
        {
            if (value == muted)
                return;
            muted = value;
            AppLog.Log("Microphone: " + (muted ? "muted" : "unmuted") + " by the user");
            if (muted)
                StopMicrophone();
            else if (isActiveAndEnabled && (float.IsPositiveInfinity(reopenAt) || Now() >= reopenAt))
                StartMicrophone();
        }
    }

    bool AgentSounds => agentVoice != null && (agentVoice.IsSpeaking || agentVoice.IsPlayingWaitingSnippet);

    void Awake()
    {
        detector = new UtteranceDetector(SampleRate, pauseSeconds, history);
        detector.UtteranceDetected += samples => UtteranceDetected?.Invoke(samples, SampleRate);
        diagnostics = new MicrophoneTrace(SampleRate, Application.persistentDataPath, XrClawConfig.Current.RecordAudio,
            () => Time.realtimeSinceStartup);
    }

    void OnEnable()
    {
        noMicrophone = GetDevices().Length == 0;
        if (!muted)
            StartMicrophone();
    }

    void OnDisable() => StopMicrophone();

    // Taking the headset off pauses the app. The Quest keeps the stream open but delivers silence afterwards, so the
    // microphone is closed with the pause and opened again on resume (#114). Stays active regardless of AutoReopen (#237).
    internal void OnApplicationPause(bool paused)
    {
        if (paused)
        {
            diagnostics.Slept();
            StopMicrophone();
            return;
        }
        diagnostics.Woke();
        if (isActiveAndEnabled && !muted && clip == null)   // Unity can also send a resume that follows no pause
        {
            noMicrophone = GetDevices().Length == 0;
            StartMicrophone();
        }
    }

    public bool AutoReopen { get; set; } = true;

    public void DiscardUtterance() => detector.Reset();

    public void Reopen()
    {
        AppLog.Log($"Microphone: reopening in {ReopenDelaySeconds:0.0} s");
        history.AddMark(MicrophoneEvent.Reopened);
        StopMicrophone();
        ScheduleReopen();
    }

    public void ResetAudioSystem()
    {
        AppLog.Log("Microphone: resetting audio system");
        history.AddMark(MicrophoneEvent.AudioSystemReset);
        StopMicrophone();
        if (agentVoice != null)
            agentVoice.Stop();
        ResetAudio();
        if (isActiveAndEnabled)
            reopenAt = Now() + ReopenDelaySeconds;
    }

    internal void Tick() => Update();

    void ScheduleReopen()
    {
        if (isActiveAndEnabled && !muted)
            reopenAt = Now() + ReopenDelaySeconds;
    }

    // Checks whether the application has permission to record audio (#165, #195).
    // In Unity 6 on macOS, Application.HasUserAuthorization(UserAuthorization.Microphone)
    // is undocumented outside WebGL/iOS but accurately reflects the OS permission granted
    // to the responsible process: returning false when the Editor is launched from a terminal
    // without microphone entitlement, and true when launched from Unity Hub.
    // Automated PlayMode tests run in batchmode without interactive audio entitlements.
    bool HasMicrophonePermission()
    {
        if (Application.isBatchMode)
            return true;
#if UNITY_ANDROID && !UNITY_EDITOR
        return UnityEngine.Android.Permission.HasUserAuthorizedPermission(UnityEngine.Android.Permission.Microphone);
#else
        return Application.HasUserAuthorization(UserAuthorization.Microphone);
#endif
    }

    bool PermissionAllows() => HasPermission != null ? HasPermission() : HasMicrophonePermission();

    // The prompt can be answered after the scene has loaded (#290 US12, #165): wait, then open the microphone or quit.
    void QuitForMissingPermission()
    {
#if UNITY_ANDROID && !UNITY_EDITOR
        AppLog.Error("Microphone: permission missing; allow the microphone in Meta Quest system settings, " +
                     "or reinstall with tools/deploy-headset.sh (which passes -g). (#165, #195)");
#else
        AppLog.Error("Microphone: permission missing; allow the app under System Settings > Privacy & Security > Microphone; " +
                     "in the Editor, launch from Unity Hub, not from a terminal. (#165, #195)");
#endif
        Quit(1);
    }

    void StartMicrophone()
    {
        reopenAt = float.PositiveInfinity;
        noMicrophone = GetDevices().Length == 0;
        if (noMicrophone || waitingForPermission)
            return;
        if (!permissionChecked)
        {
            permissionChecked = true;
            if (!PermissionAllows())
            {
                if (Permission.State == PermissionState.Pending)
                {
                    waitingForPermission = true;
                    AppLog.Log("Microphone: waiting for the permission answer");
                    return;
                }
                QuitForMissingPermission();
                return;
            }
        }
        openDevice = null;   // the system default: the Quest has only one input
        clip = StartCapture(openDevice, true, ClipSeconds, SampleRate);
        if (clip == null)
        {
            AppLog.Warn($"Microphone: failed to open ({openDevice ?? "Default"})");
            return;
        }
        if (AppLog.LogEnabled)
        {
            // The clip's real rate shows whether the device resamples (#167).
            int minFrequency = 0, maxFrequency = 0;
            if (StartCapture == Microphone.Start)
                Microphone.GetDeviceCaps(openDevice, out minFrequency, out maxFrequency);
            AppLog.Log($"Microphone: opened ({openDevice ?? "Default"}), clip {clip.frequency} Hz, {clip.channels} channel(s), asked for {SampleRate} Hz, device offers {minFrequency}-{maxFrequency} Hz");
        }
        diagnostics.Opened();
        readPosition = 0;
        stuckTime = 0;
        detector.Reset();
    }

    void StopMicrophone()
    {
        reopenAt = float.PositiveInfinity;
        if (clip == null)
            return;
        EndCapture(openDevice);
        Destroy(clip);
        clip = null;
        AppLog.Log("Microphone: closed");
        detector.Reset();
    }

    /// <summary>
    /// How many samples the microphone has written into its looping clip since readPosition.
    /// A clip without samples has none: that counts as no data, not as an error (#56).
    /// </summary>
    public static int SamplesAvailable(int position, int readPosition, int clipSamples) =>
        clipSamples == 0 ? 0 : (position - readPosition + clipSamples) % clipSamples;

    void Update()
    {
        if (waitingForPermission)
        {
            if (Permission.State == PermissionState.Pending)
                return;
            waitingForPermission = false;
            if (Permission.State == PermissionState.Denied)
            {
                QuitForMissingPermission();
                return;
            }
            if (!muted)
                StartMicrophone();
            return;
        }
        if (clip == null)
        {
            if (Now() >= reopenAt)
            {
                reopenAt = float.PositiveInfinity;
                if (!muted)
                    StartMicrophone();
            }
            return;
        }
        var dt = DeltaTime();
        diagnostics.Update(dt, State);
        var position = GetCapturePosition(openDevice);
        var count = SamplesAvailable(position, readPosition, clip.samples);
        if (count == 0)
        {
            // After the headset slept the Quest can keep the stream open without delivering anything,
            // and a clip without samples delivers none (#56). Wait 0.5 s between End and Start (#237).
            if (AutoReopen)
            {
                stuckTime += dt;
                if (stuckTime > StuckSeconds)
                {
                    AppLog.Warn($"Microphone delivers no samples; reopening in {ReopenDelaySeconds:0.0} s");
                    history.AddMark(MicrophoneEvent.AutoReopened);
                    StopMicrophone();
                    ScheduleReopen();
                }
            }
            else
            {
                stuckTime = 0;
            }
            return;
        }
        stuckTime = 0;
        var samples = new float[count];
        clip.GetData(samples, readPosition);   // wraps around the end of the clip
        readPosition = position;

        if (AgentSounds)
            agentSoundEnd = Time.time + AgentEchoSeconds;
        diagnostics.Delivered(samples, Time.time >= agentSoundEnd, dt, State);
        var agentHeard = Time.time < agentSoundEnd;
        if (agentHeard != agentWasHeard)
        {
            agentWasHeard = agentHeard;
            var what = agentVoice != null && agentVoice.IsPlayingWaitingSnippet ? "waiting snippet" : "spoken reply";
            AppLog.Log(agentHeard
                ? $"Microphone: the agent's {what} sounds, detection {(muteWhileSpeaking ? "muted" : "goes on")}"
                : $"Microphone: the agent is silent, detection {(muteWhileSpeaking ? "unmuted" : "went on")}");
        }
        if (muteWhileSpeaking && agentHeard)
        {
            detector.Reset();
            return;
        }
        detector.PauseSeconds = pauseSeconds;
        detector.Process(samples);
    }
}
