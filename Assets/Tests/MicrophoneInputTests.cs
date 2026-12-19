using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

public class MicrophoneInputTests
{
    sealed class Harness
    {
        public readonly GameObject Go;
        public readonly MicrophoneInput Input;
        public readonly List<string> Events = new List<string>();
        public string[] Devices = { "Android Audio Input" };
        public int Position;
        public float Time;
        public float Step;
        public bool ReturnZeroSamples = true;

        public Harness(bool enable = true)
        {
            Go = new GameObject("MicrophoneInput");
            Go.SetActive(false);
            Input = Go.AddComponent<MicrophoneInput>();
            Input.GetDevices = () => Devices;
            Input.StartCapture = (dev, loop, sec, rate) =>
            {
                Events.Add($"start:{dev ?? "Default"}");
                var clip = AudioClip.Create("FakeMic", sec * rate, 1, rate, false);
                if (!ReturnZeroSamples)
                {
                    var data = new float[sec * rate];
                    for (var i = 0; i < data.Length; i++)
                        data[i] = 0.05f;
                    clip.SetData(data, 0);
                }
                return clip;
            };
            Input.EndCapture = dev => Events.Add($"end:{dev ?? "Default"}");
            Input.GetCapturePosition = _ => Position;
            Input.ResetAudio = () => Events.Add("reset-audio");
            Input.Now = () => Time;
            Input.DeltaTime = () => Step;
            if (enable)
                Go.SetActive(true);
        }

        public void Advance(float seconds)
        {
            Step = seconds;
            Time += seconds;
            Input.Tick();
        }

        public void Dispose() => Object.DestroyImmediate(Go);
    }

    // The pause of the VAD tab (#373)

    [Test]
    public void APauseSetWhileListening_AppliesToTheUtteranceInProgress()
    {
        var before = XrClawConfig.Current;
        XrClawConfig.Current = new XrClawConfig();
        XrClawConfig.Current.Pause.Set(3);
        var h = new Harness(enable: false);
        try
        {
            AudioClip clip = null;
            h.Input.StartCapture = (dev, loop, sec, rate) => clip = AudioClip.Create("FakeMic", sec * rate, 1, rate, false);
            var utterances = 0;
            h.Input.UtteranceDetected += (_, _) => utterances++;
            h.Go.SetActive(true);

            // Half a second at a time into the looping clip of 1 s.
            void Hear(float level)
            {
                clip.SetData(Enumerable.Repeat(level, 8000).ToArray(), h.Position);
                h.Position = (h.Position + 8000) % 16000;
                h.Advance(0.5f);
            }

            Hear(0.001f);
            Hear(0.3f);
            Hear(0.001f);
            Hear(0.001f);
            Assert.That(utterances, Is.Zero, "1 s of silence, the pause is 3 s");

            XrClawConfig.Current.Pause.Set(0.5f);
            Hear(0.001f);

            Assert.That(utterances, Is.EqualTo(1));
        }
        finally
        {
            h.Dispose();
            XrClawConfig.Current = before;
        }
    }

    // Microphone reset (#237)

    [Test]
    public void AutoReopen_DefaultsToTrue_AndStuckCursorReopensAfterHalfSecondDelay()
    {
        var h = new Harness();
        try
        {
            Assert.That(h.Input.AutoReopen, Is.True);
            Assert.That(h.Events, Is.EqualTo(new[] { "start:Default" }));
            h.Events.Clear();

            // Stuck cursor (0 samples) for > 2 s closes the mic, but does NOT reopen on the same frame.
            h.Advance(1.5f);
            Assert.That(h.Events, Is.Empty);
            h.Advance(0.6f);
            Assert.That(h.Events, Is.EqualTo(new[] { "end:Default" }), "must wait 0.5 s before reopening");

            // Still closed before 0.5 s elapses.
            h.Advance(0.4f);
            Assert.That(h.Events, Is.EqualTo(new[] { "end:Default" }));

            // Reopens once 0.5 s has elapsed.
            h.Advance(0.15f);
            Assert.That(h.Events, Is.EqualTo(new[] { "end:Default", "start:Default" }));
        }
        finally
        {
            h.Dispose();
        }
    }

    [Test]
    public void AutoReopen_WhenFalse_DisablesStuckWatchdog_ButKeepsApplicationPauseActive()
    {
        var h = new Harness();
        try
        {
            h.Input.AutoReopen = false;
            h.Events.Clear();

            // Even after 5 s with 0 samples, watchdog does not fire.
            h.Advance(3f);
            h.Advance(2f);
            Assert.That(h.Events, Is.Empty);

            // OnApplicationPause still closes and reopens regardless of AutoReopen.
            h.Input.OnApplicationPause(true);
            Assert.That(h.Events, Is.EqualTo(new[] { "end:Default" }));
            h.Input.OnApplicationPause(false);
            Assert.That(h.Events, Is.EqualTo(new[] { "end:Default", "start:Default" }));
        }
        finally
        {
            h.Dispose();
        }
    }

    [Test]
    public void ExactZeroFrames_WhilePositionAdvances_NeverTriggerAutoReopen()
    {
        var h = new Harness { ReturnZeroSamples = true };
        try
        {
            h.Events.Clear();
            // Advance cursor over 4 s of 100% digital zeros (Quest 3S DSP quiet-room gating).
            for (var i = 0; i < 8; i++)
            {
                h.Position = (h.Position + 8000) % 16000;
                h.Advance(0.5f);
            }
            Assert.That(h.Events, Is.Empty, "quiet digital zeros must not trigger auto-reset");
        }
        finally
        {
            h.Dispose();
        }
    }

    [Test]
    public void Reopen_ClosesImmediately_WaitsHalfSecond_ThenReopens_AndCancelsIfMuted()
    {
        var h = new Harness();
        try
        {
            h.Events.Clear();
            h.Input.Reopen();
            Assert.That(h.Events, Is.EqualTo(new[] { "end:Default" }));

            h.Advance(0.49f);
            Assert.That(h.Events, Is.EqualTo(new[] { "end:Default" }));

            h.Advance(0.02f);
            Assert.That(h.Events, Is.EqualTo(new[] { "end:Default", "start:Default" }));

            // Muting during the release delay cancels the pending reopen.
            h.Events.Clear();
            h.Input.Reopen();
            h.Input.Muted = true;
            h.Advance(1f);
            Assert.That(h.Events, Is.EqualTo(new[] { "end:Default" }));
        }
        finally
        {
            h.Dispose();
        }
    }

    [Test]
    public void ResetAudioSystem_ClosesMic_ResetsAudio_WaitsHalfSecond_ThenReopens()
    {
        var h = new Harness();
        try
        {
            h.Events.Clear();
            h.Input.ResetAudioSystem();
            Assert.That(h.Events, Is.EqualTo(new[] { "end:Default", "reset-audio" }));

            h.Advance(0.4f);
            Assert.That(h.Events, Is.EqualTo(new[] { "end:Default", "reset-audio" }));

            h.Advance(0.15f);
            Assert.That(h.Events, Is.EqualTo(new[] { "end:Default", "reset-audio", "start:Default" }));
        }
        finally
        {
            h.Dispose();
        }
    }

    [Test]
    public void ResetAudioSystem_WhileMutedThenUnmuted_WaitsHalfSecondWithoutSpuriousStart()
    {
        var h = new Harness();
        try
        {
            h.Input.Muted = true;
            h.Events.Clear();

            h.Input.ResetAudioSystem();
            h.Input.Muted = false;
            Assert.That(h.Events, Is.EqualTo(new[] { "reset-audio" }), "unmuting after reset must respect the 0.5 s release delay");

            h.Advance(0.4f);
            Assert.That(h.Events, Is.EqualTo(new[] { "reset-audio" }));

            h.Advance(0.15f);
            Assert.That(h.Events, Is.EqualTo(new[] { "reset-audio", "start:Default" }));
        }
        finally
        {
            h.Dispose();
        }
    }

    [Test]
    public void TheTimeline_MarksWhereTheMicrophoneWasClosed_ByWhatClosedIt()
    {
        var h = new Harness();
        try
        {
            h.Input.Reopen();
            h.Advance(0.6f);
            h.Input.ResetAudioSystem();
            h.Advance(0.6f);
            h.Advance(2.1f);   // no samples for more than 2 s: the watchdog

            Assert.That(h.Input.History.Marks.Select(m => m.Event), Is.EqualTo(new[]
            {
                MicrophoneEvent.Reopened, MicrophoneEvent.AudioSystemReset, MicrophoneEvent.AutoReopened,
            }));
        }
        finally
        {
            h.Dispose();
        }
    }

    [Test]
    public void TheTimeline_HasNoMark_WhenTheWatchdogIsOff()
    {
        var h = new Harness();
        try
        {
            h.Input.AutoReopen = false;
            h.Advance(3f);
            h.Advance(2f);

            Assert.That(h.Input.History.Marks, Is.Empty);
        }
        finally
        {
            h.Dispose();
        }
    }

    [Test]
    public void SpeechThreshold_BeforeAwake_IsZero_NotAnError()
    {
        // The Awake order of the components of a scene is not defined: the status window may ask first.
        var go = new GameObject("MicrophoneInput");
        go.SetActive(false);
        var input = go.AddComponent<MicrophoneInput>();

        Assert.That(input.SpeechThreshold, Is.EqualTo(0));

        Object.DestroyImmediate(go);
    }

    // The permission prompt is answered after the scene has loaded (#290 US12, #165): the microphone waits for it.
    [Test]
    public void StartMicrophone_WhileThePermissionPromptIsOpen_WaitsForTheAnswer()
    {
        var h = new Harness(enable: false);
        try
        {
            var quits = 0;
            h.Input.HasPermission = () => false;
            h.Input.Permission = new MicrophonePermission();
            h.Input.Quit = _ => quits++;
            h.Go.SetActive(true);

            Assert.That(h.Events, Is.Empty, "nothing is opened before the user answers");
            h.Advance(0.1f);
            Assert.That(h.Events, Is.Empty, "still waiting");
            Assert.That(quits, Is.Zero, "the app does not quit while the prompt is open");

            h.Input.Permission.Decide(true);
            h.Advance(0.1f);

            Assert.That(h.Events, Is.EqualTo(new[] { "start:Default" }), "the microphone opens once the permission is granted");
        }
        finally
        {
            h.Dispose();
        }
    }

    [Test]
    public void StartMicrophone_WhenThePermissionIsDenied_QuitsWithAnError()
    {
        LogAssert.Expect(LogType.Error, new Regex("Microphone: permission missing"));
        var h = new Harness(enable: false);
        try
        {
            var quits = 0;
            h.Input.HasPermission = () => false;
            h.Input.Permission = new MicrophonePermission();
            h.Input.Quit = _ => quits++;
            h.Go.SetActive(true);
            h.Advance(0.1f);

            h.Input.Permission.Decide(false);
            h.Advance(0.1f);

            Assert.That(quits, Is.EqualTo(1));
            Assert.That(h.Events, Is.Empty, "no microphone without permission");
        }
        finally
        {
            h.Dispose();
        }
    }

    // The microphone's mutes are logged at level LOG: by the user here, by the agent's voice in Update.
    [Test]
    public void Muted_IsLoggedAtLevelLog()
    {
        var before = XrClawConfig.Current;
        var lines = new System.Collections.Generic.List<string>();
        void Capture(string text, string stackTrace, LogType type) => lines.Add(text);
        XrClawConfig.Current = XrClawConfig.Parse("{ \"logLevel\": \"LOG\" }", out _);
        Application.logMessageReceived += Capture;
        var go = new GameObject("MicrophoneInput");
        go.SetActive(false);
        var input = go.AddComponent<MicrophoneInput>();
        try
        {
            input.Muted = true;
            input.Muted = false;
        }
        finally
        {
            Application.logMessageReceived -= Capture;
            XrClawConfig.Current = before;
            Object.DestroyImmediate(go);
        }

        Assert.That(lines, Is.EqualTo(new[] { "Microphone: muted by the user", "Microphone: unmuted by the user" }));
    }

    // How many samples the microphone has delivered since the last read.
    [Test]
    public void SamplesAvailable_OfAClipWithoutSamples_IsZero_NotADivisionByZero()
    {
        Assert.That(MicrophoneInput.SamplesAvailable(0, 0, 0), Is.EqualTo(0));
    }

    [TestCase(300, 100, 1000, 200)]
    [TestCase(100, 900, 1000, 200)]   // the microphone wrapped around the end of the clip
    [TestCase(500, 500, 1000, 0)]
    public void SamplesAvailable_CountsTheSamplesSinceTheLastRead(int position, int readPosition, int clipSamples, int expected)
    {
        Assert.That(MicrophoneInput.SamplesAvailable(position, readPosition, clipSamples), Is.EqualTo(expected));
    }
}
