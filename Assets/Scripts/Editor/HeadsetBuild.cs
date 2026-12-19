using System;
using System.IO;
using System.Text.RegularExpressions;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEngine;
using UnityEngine.Rendering;

/// <summary>
/// Builds the headset app, an Android APK for the Quest 3S, from <c>XRScene</c> alone (#102). The scene list is passed
/// to the build, so the Build Settings keep DesktopScene for the Editor and the tests. The Android settings are those
/// of #77/#80; they are set at every build, so the Editor and the APK cannot drift apart.
/// Called by <c>tools/deploy-headset.sh</c>:
/// Unity -batchmode -quit -projectPath . -buildTarget Android -executeMethod HeadsetBuild.BuildDev
/// </summary>
public static class HeadsetBuild
{
    public const string ScenePath = "Assets/Scenes/XRScene.unity";
    /// <summary>The base of the Android package id (#229): a release build appends <c>.v&lt;major&gt;_&lt;minor&gt;_&lt;patch&gt;</c>.</summary>
    public const string PackageBase = "de.hawkiel.xrclaw";
    /// <summary>
    /// The dev app's Android package id, and the id the tools use when no APK is installed. It must be
    /// <see cref="PackageBase"/> + ".dev"; every build checks that.
    /// </summary>
    public const string PackageId = "de.hawkiel.xrclaw.dev";
    /// <summary>
    /// Where a build leaves the path of the APK it wrote: the deploy script reads it instead of repeating how an
    /// APK is named. Written on success, deleted before the build.
    /// </summary>
    public const string LastApkPath = "Builds/last-apk.txt";
    public const string MobileUrpAssetPath = "Assets/Settings/Mobile_RPAsset.asset";
    const string VersionPath = "Assets/Resources/" + AppVersion.ResourceName + ".json";
    static readonly Regex NumericVersion = new Regex(@"^v?(\d+)\.(\d+)\.(\d+)", RegexOptions.CultureInvariant);

    [MenuItem("XR Claw/Build headset APK")]
    public static void Build() => BuildInternal(BuildOptions.None, Il2CppCodeGeneration.OptimizeSpeed, true);

    [MenuItem("XR Claw/Build development headset APK")]
    public static void BuildDev() => BuildInternal(BuildOptions.Development, Il2CppCodeGeneration.OptimizeSize, false);

    [MenuItem("XR Claw/Patch headset APK (fast dev)")]
    public static void BuildPatch() => BuildInternal(BuildOptions.Development | BuildOptions.PatchPackage, Il2CppCodeGeneration.OptimizeSize, false);

    private static void BuildInternal(BuildOptions options, Il2CppCodeGeneration il2CppGen, bool release)
    {
        var sw = System.Diagnostics.Stopwatch.StartNew();
        // Before the settings below change files, or every build would call itself dirty.
        var version = AppVersion.GitVersion();
        RequireOneId();
        // A release build needs its version for the id, so this stops before the settings change anything (#229).
        var apkPath = ApkPath(version, release);
        var packageId = release ? ReleasePackageId(version) : PackageId;
        var prevIl2CppGen = PlayerSettings.GetIl2CppCodeGeneration(NamedBuildTarget.Android);
        var prevInsecureHttp = PlayerSettings.insecureHttpOption;
        var prevPackageId = PlayerSettings.GetApplicationIdentifier(NamedBuildTarget.Android);
        var productName = PlayerSettings.productName;
        var bundleVersion = PlayerSettings.bundleVersion;
        // A player build fills this list in ProjectSettings.asset; put it back, or the main checkout shows a diff after every build.
        var preloadedAssets = PlayerSettings.GetPreloadedAssets();
        byte[] prevUrpBytes = File.Exists(MobileUrpAssetPath) ? File.ReadAllBytes(MobileUrpAssetPath) : null;
        BuildReport report;
        try
        {
            ApplyAndroidSettings(il2CppGen, packageId);
            Directory.CreateDirectory(Path.GetDirectoryName(apkPath));
            if (File.Exists(LastApkPath))
                File.Delete(LastApkPath);
            // The version goes into the build through a file that exists for the time of the build only (#122), into the
            // Android package versionName (#135), and into the app's name in the headset's library.
            // The environment, and so the agent, goes with it (#203): a release is the demo version (ADR 0026).
            File.WriteAllText(VersionPath, JsonUtility.ToJson(new AppVersion.Content
            {
                version = version,
                environment = AppEnvironments.NameOf(AppEnvironments.OfBuild(release)),
            }));
            PlayerSettings.productName = release ? $"{productName} {version}" : $"{productName} dev {version}";
            PlayerSettings.bundleVersion = version;
            AssetDatabase.Refresh();
            report = BuildPipeline.BuildPlayer(new BuildPlayerOptions
            {
                scenes = new[] { ScenePath },
                locationPathName = apkPath,
                target = BuildTarget.Android,
                targetGroup = BuildTargetGroup.Android,
                options = options,
            });
        }
        finally
        {
            PlayerSettings.productName = productName;
            PlayerSettings.bundleVersion = bundleVersion;
            PlayerSettings.SetApplicationIdentifier(NamedBuildTarget.Android, prevPackageId);
            PlayerSettings.SetIl2CppCodeGeneration(NamedBuildTarget.Android, prevIl2CppGen);
            PlayerSettings.insecureHttpOption = prevInsecureHttp;
            PlayerSettings.SetPreloadedAssets(preloadedAssets);
            AssetDatabase.DeleteAsset(VersionPath);
            AssetDatabase.SaveAssets();
            if (prevUrpBytes != null && File.Exists(MobileUrpAssetPath))
            {
                File.WriteAllBytes(MobileUrpAssetPath, prevUrpBytes);
            }
        }
        sw.Stop();
        var ok = report.summary.result == BuildResult.Succeeded;
        if (ok)
            File.WriteAllText(LastApkPath, apkPath);
        Debug.Log($"[HeadsetBuild] {report.summary.result}: APK {apkPath} {version} package {packageId} ({options}) in {sw.Elapsed.TotalSeconds:F1}s, {report.summary.totalErrors} errors");
        if (Application.isBatchMode)
            EditorApplication.Exit(ok ? 0 : 1);
        else if (!ok)
            throw new Exception("Headset build failed, see the Console.");
    }

    /// <summary>
    /// The release id (#229): <c>de.hawkiel.xrclaw.v0_3_0</c> for the version <c>v0.3.0</c> (also
    /// <c>v0.3.0-2-gabc1234</c>), so one release line keeps one install on the headset. A version without a numeric
    /// <c>v&lt;major&gt;.&lt;minor&gt;.&lt;patch&gt;</c> prefix has no release id: tag the release first.
    /// </summary>
    public static string ReleasePackageId(string version)
    {
        RequireOneId();
        return PackageBase + "." + VersionTag(version).Replace('.', '_');
    }

    /// <summary>
    /// Where a build leaves its APK: named after the full version that the title bar and the library tile show,
    /// <c>Builds/XRClaw-v0.4.0-rc1.apk</c> for a release and <c>Builds/XRClaw-dev-v0.4.0-3-gabc1234.apk</c> for a dev build.
    /// </summary>
    public static string ApkPath(string version, bool release) => $"Builds/XRClaw-{(release ? "" : "dev-")}{version}.apk";

    static string VersionTag(string version)
    {
        var match = NumericVersion.Match(version);
        if (!match.Success)
            throw new InvalidOperationException(
                $"a release build needs a vX.Y.Z version for its package id, but the version is '{version}'. " +
                "Tag the release first (docs/agents/release.md).");
        return $"v{match.Groups[1].Value}.{match.Groups[2].Value}.{match.Groups[3].Value}";
    }

    static void RequireOneId()
    {
        if (PackageId != PackageBase + ".dev")
            throw new InvalidOperationException($"PackageId '{PackageId}' is not '{PackageBase}.dev': fix it, or both ids at once.");
    }

    /// <summary>
    /// Minimum API 32, IL2CPP, ARM64, Vulkan. Cleartext HTTP is disallowed (<see cref="InsecureHttpOption.NotAllowed"/>):
    /// Wi-Fi mode uses HTTPS/WSS (#339, #402) and Headset Browser workspace pages route through the in-app loopback bridge
    /// (#404), while cable mode stays on <c>127.0.0.1</c> which Android permits without cleartext permissions.
    /// Development builds pass <see cref="Il2CppCodeGeneration.OptimizeSize"/> to reduce clang compilation time (#129).
    /// </summary>
    public static void ApplyAndroidSettings(Il2CppCodeGeneration il2CppGen, string packageId)
    {
        PlayerSettings.SetApplicationIdentifier(NamedBuildTarget.Android, packageId);
        PlayerSettings.Android.minSdkVersion = AndroidSdkVersions.AndroidApiLevel32;
        PlayerSettings.SetScriptingBackend(NamedBuildTarget.Android, ScriptingImplementation.IL2CPP);
        PlayerSettings.SetIl2CppCodeGeneration(NamedBuildTarget.Android, il2CppGen);
        PlayerSettings.Android.targetArchitectures = AndroidArchitecture.ARM64;
        PlayerSettings.SetUseDefaultGraphicsAPIs(BuildTarget.Android, false);
        PlayerSettings.SetGraphicsAPIs(BuildTarget.Android, new[] { GraphicsDeviceType.Vulkan });
        PlayerSettings.insecureHttpOption = InsecureHttpOption.NotAllowed;
        // Passthrough needs HDR off on the URP asset of the Android quality level (#77).
        var urp = new SerializedObject(AssetDatabase.LoadAssetAtPath<ScriptableObject>(MobileUrpAssetPath));
        var hdrProp = urp.FindProperty("m_SupportsHDR");
        if (hdrProp != null && hdrProp.boolValue)
        {
            hdrProp.boolValue = false;
            urp.ApplyModifiedPropertiesWithoutUndo();
            AssetDatabase.SaveAssets();
        }
    }
}
