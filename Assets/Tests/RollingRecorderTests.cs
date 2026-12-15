using System;
using NUnit.Framework;

public class RollingRecorderTests
{
    [Test]
    public void Snapshot_HoldsTheLastSamplesOldestFirst()
    {
        var recorder = new RollingRecorder(4, 1);   // 4 samples

        recorder.Add(new[] { 1f, 2f, 3f });
        recorder.Add(new[] { 4f, 5f });

        Assert.That(recorder.Snapshot(), Is.EqualTo(new[] { 2f, 3f, 4f, 5f }));
    }

    [Test]
    public void Snapshot_BeforeItIsFull_HoldsOnlyWhatWasAdded()
    {
        var recorder = new RollingRecorder(4, 1);

        recorder.Add(new[] { 1f, 2f });

        Assert.That(recorder.Snapshot(), Is.EqualTo(new[] { 1f, 2f }));
    }

    [Test]
    public void Add_MoreThanTheBufferHolds_KeepsTheEnd()
    {
        var recorder = new RollingRecorder(4, 1);

        recorder.Add(new[] { 1f, 2f, 3f, 4f, 5f, 6f });

        Assert.That(recorder.Snapshot(), Is.EqualTo(new[] { 3f, 4f, 5f, 6f }));
    }

    [Test]
    public void ToWav_IsAMono16BitFile()
    {
        var wav = RollingRecorder.ToWav(new[] { 0f, 1f, -1f }, 16000);

        Assert.That(wav, Has.Length.EqualTo(44 + 6));
        Assert.That(System.Text.Encoding.ASCII.GetString(wav, 0, 4), Is.EqualTo("RIFF"));
        Assert.That(BitConverter.ToInt32(wav, 24), Is.EqualTo(16000), "sample rate");
        Assert.That(BitConverter.ToInt16(wav, 22), Is.EqualTo(1), "channels");
        Assert.That(BitConverter.ToInt16(wav, 44 + 2), Is.EqualTo(short.MaxValue));
        Assert.That(BitConverter.ToInt16(wav, 44 + 4), Is.EqualTo(-short.MaxValue));
    }
}
