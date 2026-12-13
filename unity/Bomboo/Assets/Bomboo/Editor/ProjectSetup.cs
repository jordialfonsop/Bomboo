using System.IO;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.SceneManagement;
using UnityEditor.XR.Management;
using UnityEditor.XR.Management.Metadata;
using UnityEditor.XR.OpenXR.Features;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.XR.Management;
using UnityEngine.XR.OpenXR;
using UnityEngine.XR.OpenXR.Features;
using UnityEngine.XR.OpenXR.Features.Interactions;
using UnityEngine.XR.OpenXR.Features.MetaQuestSupport;

namespace Bomboo.EditorTools
{
    /// <summary>
    /// One-shot project configuration for Quest 3 standalone (STRUCTURE_PLAN §2).
    /// Safe to run again: every step sets a value rather than toggling it.
    /// Batch mode: Unity.exe -batchmode -projectPath unity/Bomboo -executeMethod Bomboo.EditorTools.ProjectSetup.ConfigureForQuest -quit
    /// </summary>
    public static class ProjectSetup
    {
        public const string ApplicationId = "com.bomboo.game";
        const string MetaXrFeatureSetId = "com.meta.openxr.featureset.metaxr";
        const string OpenXRLoader = "UnityEngine.XR.OpenXR.OpenXRLoader";
        const string XrSettingsPath = "Assets/XR/XRGeneralSettingsPerBuildTarget.asset";

        [MenuItem("Bomboo/Setup/Configure Project for Quest")]
        public static void ConfigureForQuest()
        {
            Debug.Log("[Bomboo] Configuring project for Quest 3 standalone...");

            // Build target
            if (EditorUserBuildSettings.activeBuildTarget != BuildTarget.Android)
                EditorUserBuildSettings.SwitchActiveBuildTarget(BuildTargetGroup.Android, BuildTarget.Android);
            EditorUserBuildSettings.androidBuildSubtarget = MobileTextureSubtarget.ASTC;

            // Player settings
            var android = NamedBuildTarget.Android;
            PlayerSettings.companyName = "Bomboo";
            PlayerSettings.productName = "Bomboo";
            PlayerSettings.enableFrameTimingStats = true;   // CPU/GPU frame times for the budget check (PerfTour)
            // Plain log lines without a stack trace: keeps the headset's log readable (warnings and errors keep theirs).
            PlayerSettings.SetStackTraceLogType(LogType.Log, StackTraceLogType.None);
            PlayerSettings.SetApplicationIdentifier(android, ApplicationId);
            PlayerSettings.SetScriptingBackend(android, ScriptingImplementation.IL2CPP);
            PlayerSettings.Android.targetArchitectures = AndroidArchitecture.ARM64;
            PlayerSettings.Android.minSdkVersion = AndroidSdkVersions.AndroidApiLevel32;
            PlayerSettings.Android.targetSdkVersion = AndroidSdkVersions.AndroidApiLevelAuto;
            PlayerSettings.Android.forceInternetPermission = true;   // the bridge link (STRUCTURE_PLAN §3)
            PlayerSettings.SetUseDefaultGraphicsAPIs(BuildTarget.Android, false);
            PlayerSettings.SetGraphicsAPIs(BuildTarget.Android, new[] { GraphicsDeviceType.Vulkan });
            PlayerSettings.colorSpace = ColorSpace.Linear;
            PlayerSettings.defaultInterfaceOrientation = UIOrientation.LandscapeLeft;
            PlayerSettings.SplashScreen.show = false; // straight into the scene (allowed on Unity 6 Personal)
            SetActiveInputHandling(2); // 2 = both (Input System + legacy, which some SDK samples still use)

            ConfigureXR(BuildTargetGroup.Android);
            ConfigureXR(BuildTargetGroup.Standalone); // Editor play over Quest Link

            ConfigureUrpForQuest();
            ConfigureMixedReality();
            ApplyKnownWorkarounds();

            AssetDatabase.SaveAssets();
            Debug.Log("[Bomboo] Project configured.");
        }

        /// <summary>
        /// Bomboo is a passthrough mixed-reality app on the Quest 3 room layout (STRUCTURE_PLAN §5):
        /// passthrough and scene (Space Setup walls/floor/furniture, via MR Utility Kit) are required,
        /// and the app suppresses the boundary, so the Guardian plays no part.
        /// </summary>
        [MenuItem("Bomboo/Setup/Configure Mixed Reality")]
        public static void ConfigureMixedReality()
        {
            var config = OVRProjectConfig.CachedProjectConfig;
            config.insightPassthroughSupport = OVRProjectConfig.FeatureSupport.Required;
            config.sceneSupport = OVRProjectConfig.FeatureSupport.Required;
            config.anchorSupport = OVRProjectConfig.AnchorSupport.Enabled;
            config.boundaryVisibilitySupport = OVRProjectConfig.FeatureSupport.Required;
            OVRProjectConfig.CommitProjectConfig(config);
            AssetDatabase.SaveAssets();
            Debug.Log("[Bomboo] Mixed reality configured: passthrough + scene required, anchors on, boundary suppressible.");
        }

        /// <summary>
        /// Known problems found during P0 (see docs/SETUP_GUIDE.md, "Unity project"):
        /// 1. Meta's Project Setup Tool fix "Disable hand pinch detection through OVRInput" adds the define
        ///    OVR_DISABLE_HAND_PINCH_BUTTON_MAPPING; with Meta XR SDK 210 on Unity 6000.3 the editor then
        ///    crashes on every start (ucrtbase abort, 0xC0000409). We don't use OVRInput pinch, so strip it.
        /// 2. The URP template ships with Render Graph "Compatibility Mode" on, which Unity 6.3 refuses to build.
        /// </summary>
        [MenuItem("Bomboo/Setup/Apply Known Workarounds")]
        public static void ApplyKnownWorkarounds()
        {
            const string badDefine = "OVR_DISABLE_HAND_PINCH_BUTTON_MAPPING";
            foreach (var target in new[] { NamedBuildTarget.Android, NamedBuildTarget.Standalone })
            {
                PlayerSettings.GetScriptingDefineSymbols(target, out var defines);
                var kept = System.Array.FindAll(defines, d => d != badDefine);
                if (kept.Length != defines.Length)
                {
                    PlayerSettings.SetScriptingDefineSymbols(target, kept);
                    Debug.Log($"[Bomboo] Removed {badDefine} for {target.TargetName}");
                }
            }

            const string globalSettingsPath = "Assets/UniversalRenderPipelineGlobalSettings.asset";
            var global = AssetDatabase.LoadMainAssetAtPath(globalSettingsPath);
            if (global == null) return;
            var so = new SerializedObject(global);
            var it = so.GetIterator();
            while (it.Next(true))
            {
                if (it.name != "m_EnableRenderCompatibilityMode" || !it.boolValue) continue;
                it.boolValue = false;
                Debug.Log("[Bomboo] Turned off URP Render Graph compatibility mode");
            }
            so.ApplyModifiedPropertiesWithoutUndo();
        }

        static void SetActiveInputHandling(int value)
        {
            var assets = AssetDatabase.LoadAllAssetsAtPath("ProjectSettings/ProjectSettings.asset");
            if (assets.Length == 0) return;
            var so = new SerializedObject(assets[0]);
            var prop = so.FindProperty("activeInputHandler");
            if (prop == null) return;
            prop.intValue = value;
            so.ApplyModifiedPropertiesWithoutUndo();
        }

        static XRGeneralSettingsPerBuildTarget GetOrCreateXrSettings()
        {
            if (EditorBuildSettings.TryGetConfigObject(XRGeneralSettings.k_SettingsKey, out XRGeneralSettingsPerBuildTarget existing) && existing != null)
                return existing;
            var found = AssetDatabase.LoadAssetAtPath<XRGeneralSettingsPerBuildTarget>(XrSettingsPath);
            if (found == null)
            {
                Directory.CreateDirectory(Path.GetDirectoryName(XrSettingsPath)!);
                found = ScriptableObject.CreateInstance<XRGeneralSettingsPerBuildTarget>();
                AssetDatabase.CreateAsset(found, XrSettingsPath);
                AssetDatabase.SaveAssets();
            }
            EditorBuildSettings.AddConfigObject(XRGeneralSettings.k_SettingsKey, found, true);
            return found;
        }

        static void ConfigureXR(BuildTargetGroup group)
        {
            var perTarget = GetOrCreateXrSettings();
            if (!perTarget.HasSettingsForBuildTarget(group)) perTarget.CreateDefaultSettingsForBuildTarget(group);
            if (!perTarget.HasManagerSettingsForBuildTarget(group)) perTarget.CreateDefaultManagerSettingsForBuildTarget(group);

            var general = perTarget.SettingsForBuildTarget(group);
            general.InitManagerOnStart = true;
            XRPackageMetadataStore.AssignLoader(perTarget.ManagerSettingsForBuildTarget(group), OpenXRLoader, group);
            EditorUtility.SetDirty(general);

            FeatureHelpers.RefreshFeatures(group); // populate the feature list before enabling features
            var openxr = OpenXRSettings.GetSettingsForBuildTargetGroup(group);
            if (openxr == null)
            {
                Debug.LogWarning($"[Bomboo] OpenXR settings for {group} not found yet; run the setup again after the import finishes.");
                return;
            }
            openxr.renderMode = OpenXRSettings.RenderMode.SinglePassInstanced;

            Enable<OculusTouchControllerProfile>(openxr);
            Enable<MetaQuestTouchPlusControllerProfile>(openxr);
            if (group == BuildTargetGroup.Android) Enable<MetaQuestFeature>(openxr);

            var metaSet = OpenXRFeatureSetManager.GetFeatureSetWithId(group, MetaXrFeatureSetId);
            if (metaSet != null)
            {
                metaSet.isEnabled = true;
                OpenXRFeatureSetManager.SetFeaturesFromEnabledFeatureSets(group);
            }
            EditorUtility.SetDirty(openxr);
        }

        static void Enable<T>(OpenXRSettings settings) where T : OpenXRFeature
        {
            var feature = settings.GetFeature<T>();
            if (feature != null) feature.enabled = true;
            else Debug.LogWarning($"[Bomboo] OpenXR feature {typeof(T).Name} not found.");
        }

        /// <summary>Use the template's "Performant" URP asset on Android, with Quest-friendly settings (VISUALS_PLAN §8).</summary>
        static void ConfigureUrpForQuest()
        {
            var urp = AssetDatabase.LoadAssetAtPath<UniversalRenderPipelineAsset>("Assets/Settings/URP-Performant.asset");
            if (urp == null) { Debug.LogWarning("[Bomboo] URP-Performant.asset not found."); return; }
            urp.msaaSampleCount = 4;
            urp.supportsHDR = false;
            // The Quest 3's runtime hands the app a 1680 x 1760 eye buffer by default, about 81 % of the panel's
            // 2064 x 2208, which looks soft. In XR, URP passes this scale to the headset's eye buffers, so 1.25
            // renders at the panel's own resolution (2100 x 2200 per eye). Measured: still 90 fps (VISUALS_PLAN §8).
            urp.renderScale = 1.25f;
            EditorUtility.SetDirty(urp);

            // Make the Performant quality level the default on Android
            var names = QualitySettings.names;
            int performant = System.Array.FindIndex(names, n => n.Contains("Performant"));
            if (performant < 0) return;
            var qs = new SerializedObject(AssetDatabase.LoadAllAssetsAtPath("ProjectSettings/QualitySettings.asset")[0]);
            var perPlatform = qs.FindProperty("m_PerPlatformDefaultQuality");
            for (int i = 0; i < perPlatform.arraySize; i++)
            {
                var entry = perPlatform.GetArrayElementAtIndex(i);
                if (entry.FindPropertyRelative("first").stringValue == "Android")
                    entry.FindPropertyRelative("second").intValue = performant;
            }
            qs.ApplyModifiedPropertiesWithoutUndo();
        }
    }
}
