using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

public class AppLogTests
{
    XrClawConfig before;
    List<string> lines;

    [SetUp]
    public void SetUp()
    {
        before = XrClawConfig.Current;
        lines = new List<string>();
        Application.logMessageReceived += Capture;
    }

    [TearDown]
    public void TearDown()
    {
        Application.logMessageReceived -= Capture;
        XrClawConfig.Current = before;
    }

    void Capture(string text, string stackTrace, LogType type) => lines.Add($"{type}: {text}");

    static void Level(string name) => XrClawConfig.Current = XrClawConfig.Parse("{ \"logLevel\": \"" + name + "\" }", out _);

    void WriteAll()
    {
        AppLog.Error("e");
        AppLog.Warn("w");
        AppLog.Log("l");
    }

    [Test]
    public void LevelLog_WritesEverything()
    {
        Level("LOG");
        LogAssert.Expect(LogType.Error, "e");

        WriteAll();

        Assert.That(lines, Is.EqualTo(new[] { "Error: e", "Warning: w", "Log: l" }));
        Assert.That(AppLog.LogEnabled, Is.True);
    }

    [Test]
    public void LevelWarn_HidesPlainMessages()
    {
        Level("WARN");
        LogAssert.Expect(LogType.Error, "e");

        WriteAll();

        Assert.That(lines, Is.EqualTo(new[] { "Error: e", "Warning: w" }));
        Assert.That(AppLog.LogEnabled, Is.False);
    }

    [Test]
    public void LevelError_WritesOnlyErrors()
    {
        Level("ERROR");
        LogAssert.Expect(LogType.Error, "e");

        WriteAll();

        Assert.That(lines, Is.EqualTo(new[] { "Error: e" }));
    }
}
