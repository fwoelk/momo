using System.IO;
using System.Xml;
using UnityEditor.Android;
using UnityEditor.Build;

/// <summary>
/// Configures Android's <c>network_security_config.xml</c> to block all non-loopback cleartext HTTP
/// (<c>base-config cleartextTrafficPermitted="false"</c>) while explicitly exempting <c>127.0.0.1</c> and
/// <c>localhost</c> so the Headset Browser's WebView can load workspace HTML items through the in-app loopback
/// bridge in Wi-Fi mode (ADR 0032) and over <c>adb reverse</c> in Cable mode.
/// </summary>
public sealed class AndroidLoopbackNetworkSecurityConfig : IPostGenerateGradleAndroidProject
{
    const string AndroidNamespace = "http://schemas.android.com/apk/res/android";

    /// <summary>Contents written to <c>src/main/res/xml/network_security_config.xml</c>.</summary>
    public const string ConfigXml =
        "<?xml version=\"1.0\" encoding=\"utf-8\"?>\n" +
        "<network-security-config>\n" +
        "    <base-config cleartextTrafficPermitted=\"false\" />\n" +
        "    <domain-config cleartextTrafficPermitted=\"true\">\n" +
        "        <domain includeSubdomains=\"false\">127.0.0.1</domain>\n" +
        "        <domain includeSubdomains=\"false\">localhost</domain>\n" +
        "    </domain-config>\n" +
        "</network-security-config>\n";

    /// <inheritdoc />
    public int callbackOrder => 0;

    /// <summary>Writes the loopback-only network security config and wires it into <c>AndroidManifest.xml</c>.</summary>
    public void OnPostGenerateGradleAndroidProject(string path)
    {
        var xmlDir = Path.Combine(path, "src", "main", "res", "xml");
        Directory.CreateDirectory(xmlDir);
        File.WriteAllText(Path.Combine(xmlDir, "network_security_config.xml"), ConfigXml);

        var manifest = Path.Combine(path, "src", "main", "AndroidManifest.xml");
        var document = new XmlDocument { PreserveWhitespace = true };
        document.Load(manifest);
        if (!(document.SelectSingleNode("/manifest/application") is XmlElement application))
            throw new BuildFailedException(
                "The generated AndroidManifest.xml has no <application>: cannot wire loopback network_security_config.xml (#339).");

        application.RemoveAttribute("usesCleartextTraffic", AndroidNamespace);
        application.SetAttribute("networkSecurityConfig", AndroidNamespace, "@xml/network_security_config");
        document.Save(manifest);
    }
}
