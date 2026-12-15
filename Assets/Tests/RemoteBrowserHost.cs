using System;
using System.Diagnostics;
using System.IO;
using System.Net.Http;
using System.Threading;
using NUnit.Framework;

/// <summary>
/// A headless Chrome as the Remote Browser on 127.0.0.1:9222, for the fixtures whose website items open a Panel: off the
/// headset (Editor, desktop) the Panel always uses the Remote Browser, on the headset only when a build opts in
/// (<c>remoteBrowser</c>). It connects on enable and logs an error when nothing answers. Same flags as the
/// <c>start-remote-browser.sh</c> of the xrwebview package, without its <c>adb reverse</c>: the Editor reaches the port
/// directly. A Remote Browser that already answers is used as it is and is not stopped; <c>CHROME</c> names another Chrome
/// binary, as for the script.
/// </summary>
public sealed class RemoteBrowserHost : IDisposable
{
    const int Port = 9222;
    const int StartSeconds = 10;
    const string DefaultChrome = "/Applications/Google Chrome.app/Contents/MacOS/Google Chrome";
    static readonly string VersionUrl = $"http://127.0.0.1:{Port}/json/version";
    static readonly HttpClient Http = new HttpClient { Timeout = TimeSpan.FromSeconds(1) };

    Process chrome;   // null when a Remote Browser was already running
    string profile;

    /// <summary>Starts the Remote Browser and waits until it answers; ignores the fixture when there is no Chrome to start.</summary>
    public static RemoteBrowserHost Start()
    {
        var host = new RemoteBrowserHost();
        if (Answers())
            return host;
        var binary = Environment.GetEnvironmentVariable("CHROME") ?? DefaultChrome;
        if (!File.Exists(binary))
            Assert.Ignore($"No Chrome at {binary} for the Remote Browser (set CHROME).");
        host.profile = Path.Combine(Path.GetTempPath(), "remote-browser-" + Guid.NewGuid().ToString("N"));
        host.chrome = Process.Start(new ProcessStartInfo(binary,
            $"--headless=new --remote-debugging-address=127.0.0.1 --remote-debugging-port={Port} --user-data-dir=\"{host.profile}\" " +
            "--no-first-run --no-default-browser-check about:blank")
        { UseShellExecute = false, CreateNoWindow = true });
        var until = DateTime.UtcNow.AddSeconds(StartSeconds);
        while (!Answers())
        {
            if (host.chrome.HasExited || DateTime.UtcNow > until)
            {
                host.Dispose();
                Assert.Fail($"The Remote Browser did not answer on port {Port} within {StartSeconds} s.");
            }
            Thread.Sleep(100);
        }
        return host;
    }

    static bool Answers()
    {
        try { return Http.GetAsync(VersionUrl).GetAwaiter().GetResult().IsSuccessStatusCode; }
        catch { return false; }
    }

    /// <summary>Stops the Chrome this host started, with its helper processes, and removes its profile.</summary>
    public void Dispose()
    {
        if (chrome == null)
            return;
        if (!chrome.HasExited)
            chrome.Kill();
        // Chrome's helper processes carry the profile path in their arguments.
        using (var pkill = Process.Start(new ProcessStartInfo("pkill", $"-f -- \"--user-data-dir={profile}\"") { UseShellExecute = false }))
            pkill.WaitForExit();
        chrome.Dispose();
        chrome = null;
        try { Directory.Delete(profile, true); }
        catch (IOException) { }   // a helper still closing: the system's temp folder takes it
    }
}
