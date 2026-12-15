using System;
using System.IO;
using System.Text;

/// <summary>Keeps the last seconds of the microphone signal, so what the microphone delivered can be saved and listened to.</summary>
public class RollingRecorder
{
    readonly float[] buffer;
    readonly int sampleRate;
    int next, filled;

    public RollingRecorder(int sampleRate, float seconds)
    {
        this.sampleRate = sampleRate;
        buffer = new float[(int)(sampleRate * seconds)];
    }

    /// <summary>How many samples are kept.</summary>
    public int Count => filled;

    /// <summary>Appends samples; the oldest are dropped once the buffer is full.</summary>
    public void Add(float[] samples)
    {
        foreach (var sample in samples)
        {
            buffer[next] = sample;
            next = (next + 1) % buffer.Length;
        }
        filled = Math.Min(buffer.Length, filled + samples.Length);
    }

    /// <summary>The kept samples, oldest first.</summary>
    public float[] Snapshot()
    {
        var result = new float[filled];
        var start = (next - filled + buffer.Length) % buffer.Length;
        for (var i = 0; i < filled; i++)
            result[i] = buffer[(start + i) % buffer.Length];
        return result;
    }

    /// <summary>Writes the kept samples to a WAV file.</summary>
    public void Save(string path) => File.WriteAllBytes(path, ToWav(Snapshot(), sampleRate));

    /// <summary>A mono WAV file with 16 bit samples.</summary>
    public static byte[] ToWav(float[] samples, int sampleRate)
    {
        using var stream = new MemoryStream();
        using var writer = new BinaryWriter(stream, Encoding.ASCII);
        var dataBytes = samples.Length * 2;
        writer.Write(Encoding.ASCII.GetBytes("RIFF"));
        writer.Write(36 + dataBytes);
        writer.Write(Encoding.ASCII.GetBytes("WAVEfmt "));
        writer.Write(16);
        writer.Write((short)1);   // PCM
        writer.Write((short)1);   // mono
        writer.Write(sampleRate);
        writer.Write(sampleRate * 2);
        writer.Write((short)2);
        writer.Write((short)16);
        writer.Write(Encoding.ASCII.GetBytes("data"));
        writer.Write(dataBytes);
        foreach (var sample in samples)
            writer.Write((short)(Math.Max(-1f, Math.Min(1f, sample)) * short.MaxValue));
        writer.Flush();
        return stream.ToArray();
    }
}
