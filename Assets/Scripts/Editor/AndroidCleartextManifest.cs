using System.IO;
using System.Xml;
using UnityEditor.Android;
using UnityEditor.Build;

/// <summary>
/// Allows cleartext HTTP for the Headset Browser's WebView (#251, ADR 0023): PlayerSettings.insecureHttpOption covers
/// UnityWebRequest only, and from targetSdk 28 Android blocks <c>http://</c> to the laptop's <c>serviceHost</c> address,
/// which serves a website item's page. Cable mode's <c>127.0.0.1</c> page works without it.
/// </summary>
public sealed class AndroidCleartextManifest : IPostGenerateGradleAndroidProject
{
    const string AndroidNamespace = "http://schemas.android.com/apk/res/android";

    public int callbackOrder => 0;

    public void OnPostGenerateGradleAndroidProject(string path)
    {
        var manifest = Path.Combine(path, "src", "main", "AndroidManifest.xml");
        var document = new XmlDocument { PreserveWhitespace = true };
        document.Load(manifest);
        if (!(document.SelectSingleNode("/manifest/application") is XmlElement application))
            throw new BuildFailedException(
                "The generated AndroidManifest.xml has no <application>: cannot allow cleartext HTTP for the Headset Browser (#251).");

        application.SetAttribute("usesCleartextTraffic", AndroidNamespace, "true");
        document.Save(manifest);
    }
}
