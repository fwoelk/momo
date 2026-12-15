#if UNITY_EDITOR
using System;
using UnityEditor;
using UnityEditor.PackageManager;
using UnityEditor.PackageManager.Requests;
using UnityEngine;

namespace AgentMotion.Editor
{
    /// <summary>
    /// Validates at editor startup whether required packages (specifically XR Interaction Toolkit >= 3.0.0)
    /// are installed in the project, displaying an alert with an automated install/update option if missing.
    /// </summary>
    [InitializeOnLoad]
    public static class PackageStartupValidator
    {
        public const string PackageId = "com.unity.xr.interaction.toolkit";
        public const string RecommendedVersion = "3.7.0";
        public static readonly Version MinimumRequiredVersion = new Version(3, 0, 0);

        private static ListRequest s_ListRequest;

        static PackageStartupValidator()
        {
            EditorApplication.delayCall += CheckPackageRequirements;
        }

        [MenuItem("AgentMotion/Validate Dependencies")]
        public static void CheckPackageRequirements()
        {
            s_ListRequest = Client.List(true);
            EditorApplication.update += MonitorListRequest;
        }

        private static void MonitorListRequest()
        {
            if (s_ListRequest == null || !s_ListRequest.IsCompleted) return;

            EditorApplication.update -= MonitorListRequest;

            if (s_ListRequest.Status == StatusCode.Success)
            {
                bool packageFound = false;
                Version installedVersion = null;

                foreach (var pkg in s_ListRequest.Result)
                {
                    if (pkg.name == PackageId)
                    {
                        packageFound = true;
                        // Strip pre-release suffixes (e.g. 3.0.0-pre.1 -> 3.0.0)
                        string cleanVersion = pkg.version.Split('-')[0];
                        if (Version.TryParse(cleanVersion, out var parsed))
                        {
                            installedVersion = parsed;
                        }
                        break;
                    }
                }

                if (!packageFound)
                {
                    PromptInstallOrUpdate(
                        $"[AgentMotion] The required package '{PackageId}' is missing from this project.\n\n" +
                        $"Agent Motion requires '{PackageId}' version >= {MinimumRequiredVersion} (recommended {RecommendedVersion}) to function.");
                }
                else if (installedVersion != null && installedVersion < MinimumRequiredVersion)
                {
                    PromptInstallOrUpdate(
                        $"[AgentMotion] Installed '{PackageId}' version ({installedVersion}) is outdated.\n\n" +
                        $"Agent Motion requires version >= {MinimumRequiredVersion} (recommended {RecommendedVersion}).");
                }
                else
                {
                    Debug.Log($"[AgentMotion] Dependency check passed: '{PackageId}' ({installedVersion ?? new Version(3, 0, 0)}) is active.");
                }
            }
            else if (s_ListRequest.Status >= StatusCode.Failure)
            {
                Debug.LogWarning($"[AgentMotion] Could not verify package dependencies: {s_ListRequest.Error?.message}");
            }
        }

        private static void PromptInstallOrUpdate(string message)
        {
            Debug.LogError(message);

            bool install = EditorUtility.DisplayDialog(
                "Agent Motion - Dependency Requirement",
                message + $"\n\nWould you like to install '{PackageId}@{RecommendedVersion}' now?",
                "Install / Update",
                "Dismiss"
            );

            if (install)
            {
                Debug.Log($"[AgentMotion] Installing {PackageId}@{RecommendedVersion} via Package Manager...");
                Client.Add($"{PackageId}@{RecommendedVersion}");
            }
        }
    }
}
#endif

