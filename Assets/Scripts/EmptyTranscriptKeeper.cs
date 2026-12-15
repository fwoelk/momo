using System;
using System.IO;
using System.Linq;
using UnityEngine;

/// <summary>
/// Writes every utterance whose transcript is empty to the app's data folder, as <c>empty-&lt;UTC time&gt;-u&lt;id&gt;.wav</c> with a
/// <c>.txt</c> beside it (time, length, peak and when it happened, rms, exact-zero share, zero-crossing rate, transcript),
/// for <c>adb pull</c> and a replay against the speech server (#167). It keeps the newest <see cref="MaxKept"/> utterances.
/// A user's voice is stored on the device only when a transcript is empty, and it never leaves the device by itself.
/// </summary>
public class EmptyTranscriptKeeper : IUtteranceKeeper
{
    public const int MaxKept = 20;

    readonly string folder;
    readonly Func<DateTime> now;

    public EmptyTranscriptKeeper(string folder, Func<DateTime> now = null)
    {
        this.folder = folder;
        this.now = now ?? (() => DateTime.UtcNow);
    }

    public void Keep(Utterance utterance, string transcript)
    {
        var time = now();
        var path = Path.Combine(folder, $"empty-{time:yyyyMMdd-HHmmss-fff}-u{utterance.Id:D6}.wav");
        try
        {
            Directory.CreateDirectory(folder);
            File.WriteAllBytes(path, Wav.Encode(utterance.Samples, utterance.SampleRate));
            var shape = new SignalShape(utterance);
            File.WriteAllText(Path.ChangeExtension(path, ".txt"), shape.Note(transcript, time));
            AppLog.Log($"Empty transcripts: saved the utterance {utterance.Id}, which was transcribed to nothing, as {path} ({shape.Summary})");
        }
        catch (Exception e)
        {
            AppLog.Warn($"Empty transcripts: could not save the utterance {utterance.Id} to {path}: {e.Message}");
        }
        Prune();
    }

    // Also after a failed write, so that the folder stays bounded.
    void Prune()
    {
        try
        {
            if (!Directory.Exists(folder))
                return;
            // One utterance is a .wav and a .txt with the same name; a lone .wav (failed note) counts as one utterance too.
            var olderUtterances = new DirectoryInfo(folder).GetFiles("empty-*")
                .GroupBy(f => Path.GetFileNameWithoutExtension(f.Name))
                .OrderByDescending(g => g.Key)
                .Skip(MaxKept);
            foreach (var old in olderUtterances.SelectMany(g => g))
                old.Delete();
        }
        catch (Exception e)
        {
            AppLog.Warn($"Empty transcripts: could not remove old utterances from {folder}: {e.Message}");
        }
    }

    /// <summary>What an utterance's samples look like: how loud, when, and how many are exactly zero or cross zero.</summary>
    readonly struct SignalShape
    {
        readonly Utterance utterance;
        readonly float peak, peakAt, rms, zeroPercent, crossingRate;
        readonly int zeros;

        public SignalShape(Utterance utterance)
        {
            this.utterance = utterance;
            var samples = utterance.Samples;
            float peakValue = 0, sum = 0;
            int peakIndex = 0, zeroCount = 0, crossings = 0;
            for (var i = 0; i < samples.Length; i++)
            {
                var sample = samples[i];
                var abs = Mathf.Abs(sample);
                if (abs > peakValue)
                {
                    peakValue = abs;
                    peakIndex = i;
                }
                if (sample == 0f)
                    zeroCount++;
                if (i > 0 && (samples[i - 1] >= 0f) != (sample >= 0f))
                    crossings++;
                sum += sample * sample;
            }
            var seconds = (float)samples.Length / utterance.SampleRate;
            peak = peakValue;
            peakAt = (float)peakIndex / utterance.SampleRate;
            rms = samples.Length == 0 ? 0 : Mathf.Sqrt(sum / samples.Length);
            zeros = zeroCount;
            zeroPercent = samples.Length == 0 ? 0 : 100f * zeroCount / samples.Length;
            crossingRate = seconds > 0 ? crossings / seconds : 0;
        }

        /// <summary>One line for the log.</summary>
        public string Summary =>
            $"peak {peak:0.0000} at {peakAt:0.00} s, rms {rms:0.0000}, zeros {zeroPercent:0}%, zero crossings {crossingRate:0} /s";

        /// <summary>The text of the note beside the wav.</summary>
        public string Note(string transcript, DateTime time)
        {
            var samples = utterance.Samples;
            var seconds = (float)samples.Length / utterance.SampleRate;
            return $"time {time:O}\nutterance {utterance.Id}\nlength {seconds:0.00} s at {utterance.SampleRate} Hz\n"
                + $"peak {peak:0.0000} at {peakAt:0.00} s\nrms {rms:0.0000}\n"
                + $"zeros {zeros}/{samples.Length} ({zeroPercent:0}%)\nzero crossings {crossingRate:0} /s\n"
                + $"transcript \"{transcript}\"\n";
        }
    }
}
