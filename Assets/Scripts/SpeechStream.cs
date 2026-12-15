using System;
using System.Collections.Generic;

/// <summary>
/// Mono speech audio that arrives while it is synthesized. An <see cref="ITextToSpeech"/> backend writes the
/// samples on the main thread; <see cref="AgentVoice"/> reads them on the audio thread, so all access is locked.
/// </summary>
public class SpeechStream
{
    readonly List<float> samples = new List<float>();
    readonly object sync = new object();
    int readPosition;
    int played;   // samples handed to the audio thread, silence included
    int end;      // where the last sample read ends among them

    /// <summary>Called by <see cref="Cancel"/> while the stream is not complete, e.g. to abort the request.</summary>
    public event Action Cancelled;

    /// <summary>0 until the backend knows it.</summary>
    public int SampleRate { get; private set; }

    /// <summary>No more samples will be written: synthesis finished, failed (see <see cref="Error"/>) or was cancelled.</summary>
    public bool IsComplete { get; private set; }

    public string Error { get; private set; }

    /// <summary>Why the synthesis failed, short enough to tell the agent (#140): "unreachable", "timeout" or "server error 500"; null unless it failed.</summary>
    public string Reason { get; private set; }

    /// <summary>Samples written so far.</summary>
    public int Written { get { lock (sync) return samples.Count; } }

    /// <summary>Samples written but not read yet.</summary>
    public int Available { get { lock (sync) return samples.Count - readPosition; } }

    /// <summary>
    /// The position in the played audio, silence included, where the samples read so far end. Behind
    /// <see cref="Written"/> by the silence <see cref="Read"/> filled in while no samples were available, e.g. at the
    /// start, when the audio thread asks for more than has arrived (issue #27).
    /// </summary>
    public int End { get { lock (sync) return end; } }

    public void SetSampleRate(int sampleRate) => SampleRate = sampleRate;

    public void Write(float[] data, int count)
    {
        lock (sync)
        {
            for (var i = 0; i < count; i++)
                samples.Add(data[i]);
        }
    }

    public void Complete(string error = null, string reason = null)
    {
        if (IsComplete)
            return;
        Error = error;
        Reason = reason;
        IsComplete = true;
    }

    public void Cancel()
    {
        if (IsComplete)
            return;
        Cancelled?.Invoke();
        Complete();
    }

    /// <summary>Fills <paramref name="buffer"/> with the next samples, silence where none are available yet.</summary>
    public void Read(float[] buffer)
    {
        lock (sync)
        {
            var count = Math.Min(buffer.Length, samples.Count - readPosition);
            samples.CopyTo(readPosition, buffer, 0, count);
            Array.Clear(buffer, count, buffer.Length - count);
            readPosition += count;
            if (count > 0)
                end = played + count;
            played += buffer.Length;
        }
    }
}
