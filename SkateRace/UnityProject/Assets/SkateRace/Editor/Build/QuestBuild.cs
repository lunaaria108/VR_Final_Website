using System;
using System.IO;
using System.Linq;
using System.Reflection;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEditor.XR.Management;
using UnityEditor.XR.Management.Metadata;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.XR.Management;

namespace SkateRace.EditorTools
{
    /// <summary>
    /// SkateRace > Quest: Apply Settings / Build APK.
    /// Applies everything the Quest needs (Oculus XR runtime, ARM64 + IL2CPP, Android 12L+, Vulkan,
    /// linear colour, hand tracking) and builds Builds/SkateRace.apk next to the Unity project.
    /// Same idea as Meta's Project Setup Tool "Fix All", but repeatable from the command line.
    /// </summary>
    public static class QuestBuild
    {
        const string ScenePath = "Assets/SkateRace/Scenes/SkateRaceTest.unity";
        const string ApkPath = "../Builds/SkateRace.apk";

        [MenuItem("SkateRace/Quest: Apply Settings", priority = 40)]
        public static void ApplySettings()
        {
            if (EditorUserBuildSettings.activeBuildTarget != BuildTarget.Android)
                EditorUserBuildSettings.SwitchActiveBuildTarget(BuildTargetGroup.Android, BuildTarget.Android);

            var nbt = NamedBuildTarget.Android;
            PlayerSettings.SetScriptingBackend(nbt, ScriptingImplementation.IL2CPP);
            PlayerSettings.Android.targetArchitectures = AndroidArchitecture.ARM64;
            PlayerSettings.Android.minSdkVersion = AndroidSdkVersions.AndroidApiLevel32;
            PlayerSettings.colorSpace = ColorSpace.Linear;
            PlayerSettings.SetUseDefaultGraphicsAPIs(BuildTarget.Android, false);
            PlayerSettings.SetGraphicsAPIs(BuildTarget.Android, new[] { GraphicsDeviceType.Vulkan });
            PlayerSettings.SetApplicationIdentifier(nbt, "com.skaterace.test");
            if (string.IsNullOrEmpty(PlayerSettings.companyName) || PlayerSettings.companyName == "DefaultCompany")
                PlayerSettings.companyName = "SkateRace";
            PlayerSettings.Android.forceInternetPermission = true;
            EditorUserBuildSettings.androidBuildSubtarget = MobileTextureSubtarget.ASTC;

            EnableOculusLoader();
            ConfigureOculusSettings();
            ConfigureMetaProject();
            AssetDatabase.SaveAssets();
            Debug.Log("[SkateRace] Quest settings applied");
        }

        [MenuItem("SkateRace/Quest: Build APK", priority = 41)]
        public static void BuildApk()
        {
            ApplySettings();
            Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(ApkPath)));
            var report = BuildPipeline.BuildPlayer(new BuildPlayerOptions
            {
                scenes = new[] { ScenePath },
                locationPathName = ApkPath,
                target = BuildTarget.Android,
                targetGroup = BuildTargetGroup.Android,
                options = BuildOptions.None,
            });
            var s = report.summary;
            Debug.Log($"[SkateRace] Build {s.result}: {Path.GetFullPath(ApkPath)} ({s.totalSize / (1024 * 1024)} MB, {s.totalErrors} errors, {s.totalTime:mm\\:ss})");
            if (Application.isBatchMode && s.result != BuildResult.Succeeded) EditorApplication.Exit(1);
        }

        static void EnableOculusLoader()
        {
            Directory.CreateDirectory("Assets/XR");
            EditorBuildSettings.TryGetConfigObject(XRGeneralSettings.k_SettingsKey, out XRGeneralSettingsPerBuildTarget perTarget);
            if (perTarget == null)
            {
                perTarget = ScriptableObject.CreateInstance<XRGeneralSettingsPerBuildTarget>();
                AssetDatabase.CreateAsset(perTarget, "Assets/XR/XRGeneralSettingsPerBuildTarget.asset");
                EditorBuildSettings.AddConfigObject(XRGeneralSettings.k_SettingsKey, perTarget, true);
            }
            if (!perTarget.HasSettingsForBuildTarget(BuildTargetGroup.Android)) perTarget.CreateDefaultSettingsForBuildTarget(BuildTargetGroup.Android);
            if (!perTarget.HasManagerSettingsForBuildTarget(BuildTargetGroup.Android)) perTarget.CreateDefaultManagerSettingsForBuildTarget(BuildTargetGroup.Android);
            var gs = perTarget.SettingsForBuildTarget(BuildTargetGroup.Android);
            gs.InitManagerOnStart = true;
            bool ok = XRPackageMetadataStore.AssignLoader(gs.AssignedSettings, "Unity.XR.Oculus.OculusLoader", BuildTargetGroup.Android);
            EditorUtility.SetDirty(gs);
            EditorUtility.SetDirty(perTarget);
            Debug.Log($"[SkateRace] Oculus XR loader for Android: {(ok || gs.AssignedSettings.activeLoaders.Any(l => l != null && l.GetType().Name == "OculusLoader") ? "enabled" : "FAILED")}");
        }

        static void ConfigureOculusSettings()
        {
            EditorBuildSettings.TryGetConfigObject("Unity.XR.Oculus.Settings", out ScriptableObject settings);
            if (settings == null) { Debug.LogWarning("[SkateRace] OculusSettings not found – using plugin defaults"); return; }
            SetField(settings, "TargetQuest2", true);
            SetField(settings, "TargetQuest3", true);
            SetField(settings, "TargetQuest3S", true);
            SetEnumField(settings, "m_StereoRenderingModeAndroid", "Multiview");
            EditorUtility.SetDirty(settings);
        }

        /// <summary>Meta XR Core SDK project config: hand tracking + Quest 2/3 (via reflection, so a renamed API only logs a warning).</summary>
        static void ConfigureMetaProject()
        {
            var t = FindType("OVRProjectConfig");
            if (t == null) { Debug.LogWarning("[SkateRace] OVRProjectConfig not found – set hand tracking in Meta > Tools > Project Setup Tool"); return; }
            object cfg = t.GetProperty("CachedProjectConfig", BindingFlags.Public | BindingFlags.Static)?.GetValue(null)
                      ?? t.GetMethod("GetProjectConfig", BindingFlags.Public | BindingFlags.Static, null, Type.EmptyTypes, null)?.Invoke(null, null);
            if (cfg == null) { Debug.LogWarning("[SkateRace] Could not load OVRProjectConfig"); return; }
            SetEnumField(cfg, "handTrackingSupport", "ControllersAndHands");
            var commit = t.GetMethod("CommitProjectConfig", BindingFlags.Public | BindingFlags.Static);
            commit?.Invoke(null, new[] { cfg });
            Debug.Log("[SkateRace] Meta project: hand tracking = Controllers And Hands");

            // Android manifest with the Quest VR / hand-tracking entries (same as Meta > Tools > Create store-compatible AndroidManifest.xml)
            var pre = FindType("OVRManifestPreprocessor");
            var gen = pre?.GetMethod("GenerateManifestForSubmission", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static);
            if (gen != null && !File.Exists("Assets/Plugins/Android/AndroidManifest.xml"))
            {
                try { gen.Invoke(null, null); Debug.Log("[SkateRace] Quest AndroidManifest.xml generated"); }
                catch (Exception e) { Debug.LogWarning("[SkateRace] Manifest generation failed: " + e.InnerException?.Message); }
            }
        }

        static Type FindType(string name) =>
            AppDomain.CurrentDomain.GetAssemblies().Select(a => a.GetType(name, false)).FirstOrDefault(x => x != null);

        static void SetField(object o, string name, object value)
        {
            var f = o.GetType().GetField(name, BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance);
            if (f != null && f.FieldType == value.GetType()) f.SetValue(o, value);
        }

        static void SetEnumField(object o, string name, string valueName)
        {
            var f = o.GetType().GetField(name, BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance);
            if (f != null && f.FieldType.IsEnum && Enum.GetNames(f.FieldType).Contains(valueName))
                f.SetValue(o, Enum.Parse(f.FieldType, valueName));
        }
    }
}
