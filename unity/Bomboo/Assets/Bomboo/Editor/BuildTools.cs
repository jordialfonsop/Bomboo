using System;
using System.IO;
using System.Linq;
using Bomboo.Spikes;
using UnityEditor;
using UnityEditor.Build.Reporting;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace Bomboo.EditorTools
{
    /// <summary>
    /// P0 tools: the hello scene, Meta's project-setup fixes, and the Quest APK build.
    /// Each entry point works from the menu or from batch mode (-executeMethod).
    /// </summary>
    public static class BuildTools
    {
        public const string HelloScenePath = "Assets/Bomboo/Scenes/P0_Hello.unity";
        public const string ApkPath = "Builds/Bomboo-dev.apk";
        const string CameraRigPrefab = "Packages/com.meta.xr.sdk.core/Prefabs/OVRCameraRig.prefab";

        [MenuItem("Bomboo/Setup/Create P0 Hello Scene")]
        public static void CreateHelloScene()
        {
            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);

            var rigPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(CameraRigPrefab);
            if (rigPrefab == null) throw new InvalidOperationException($"Missing {CameraRigPrefab}");
            var rig = (GameObject)PrefabUtility.InstantiatePrefab(rigPrefab);
            rig.transform.position = Vector3.zero;
            var manager = rig.GetComponent<OVRManager>();
            if (manager != null) manager.trackingOriginType = OVRManager.TrackingOrigin.FloorLevel;

            var light = new GameObject("Directional Light").AddComponent<Light>();
            light.type = LightType.Directional;
            light.transform.rotation = Quaternion.Euler(50f, -30f, 0f);

            var floor = GameObject.CreatePrimitive(PrimitiveType.Plane);
            floor.name = "Floor";
            floor.transform.localScale = new Vector3(1f, 1f, 1f); // 10 × 10 m

            // Four coloured markers 2 m away: north/east/south/west, so orientation is easy to check
            AddMarker("North (red)", new Vector3(0, 1.2f, 2f), Color.red);
            AddMarker("East (green)", new Vector3(2f, 1.2f, 0), Color.green);
            AddMarker("South (blue)", new Vector3(0, 1.2f, -2f), Color.blue);
            AddMarker("West (yellow)", new Vector3(-2f, 1.2f, 0), Color.yellow);

            new GameObject("P0 Heartbeat").AddComponent<P0Heartbeat>();

            Directory.CreateDirectory(Path.GetDirectoryName(HelloScenePath)!);
            EditorSceneManager.SaveScene(scene, HelloScenePath);
            EditorBuildSettings.scenes = new[] { new EditorBuildSettingsScene(HelloScenePath, true) };
            Debug.Log($"[Bomboo] Created {HelloScenePath}");
        }

        static void AddMarker(string name, Vector3 position, Color color)
        {
            var cube = GameObject.CreatePrimitive(PrimitiveType.Cube);
            cube.name = name;
            cube.transform.position = position;
            cube.transform.localScale = Vector3.one * 0.3f;
            var shader = Shader.Find("Universal Render Pipeline/Lit");
            var mat = new Material(shader) { color = color };
            var matPath = $"Assets/Bomboo/Scenes/Materials/{name.Split(' ')[0]}.mat";
            Directory.CreateDirectory(Path.GetDirectoryName(matPath)!);
            AssetDatabase.CreateAsset(mat, matPath);
            cube.GetComponent<Renderer>().sharedMaterial = mat;
        }

        /// <summary>
        /// Applies every auto-fixable item of Meta's Project Setup Tool, then exits.
        /// Batch mode: run WITHOUT -quit (it exits itself once the fixes finish).
        /// </summary>
        public static void ApplyMetaFixesAndExit()
        {
            var android = OVRProjectSetup.FixAllAsync(BuildTargetGroup.Android);
            var start = EditorApplication.timeSinceStartup;
            void Wait()
            {
                bool timedOut = EditorApplication.timeSinceStartup - start > 300;
                if (!android.IsCompleted && !timedOut) return;
                EditorApplication.update -= Wait;
                ProjectSetup.ApplyKnownWorkarounds(); // one of Meta's fixes adds a define that crashes Unity 6.3
                AssetDatabase.SaveAssets();
                Debug.Log($"[Bomboo] Meta project setup fixes: {(timedOut ? "TIMED OUT" : android.Status.ToString())}");
                EditorApplication.Exit(timedOut || android.IsFaulted ? 1 : 0);
            }
            EditorApplication.update += Wait;
        }

        [MenuItem("Bomboo/Build/Quest APK (dev)")]
        public static void BuildQuestApk() => ExitInBatch(Build(ApkPath));

        static void ExitInBatch(bool ok)
        {
            if (Application.isBatchMode) EditorApplication.Exit(ok ? 0 : 1);
        }

        /// <summary>
        /// The release APK, <c>Builds/Bomboo-&lt;version&gt;.apk</c>. The version comes from the BOMBOO_VERSION
        /// environment variable (as "1.0.0"; default: the project's) and is saved in the project settings.
        /// Signing: with BOMBOO_KEYSTORE (a .keystore path), BOMBOO_KEYSTORE_PASS, BOMBOO_KEY_ALIAS and
        /// BOMBOO_KEY_PASS set, it signs with that key; without them Unity's debug key, which is enough to
        /// install from a laptop (an APK signed with another key can't update it: uninstall first).
        /// The passwords are only read from the environment, never saved.
        /// </summary>
        [MenuItem("Bomboo/Build/Quest APK (release)")]
        public static void BuildReleaseApk()
        {
            var version = Environment.GetEnvironmentVariable("BOMBOO_VERSION");
            if (!string.IsNullOrWhiteSpace(version))
            {
                var parts = version.Trim().Split('.').Select(p => int.TryParse(p, out var n) ? n : 0).Concat(new[] { 0, 0, 0 }).Take(3).ToArray();
                PlayerSettings.bundleVersion = version.Trim();
                PlayerSettings.Android.bundleVersionCode = parts[0] * 10000 + parts[1] * 100 + parts[2];
                AssetDatabase.SaveAssets();
            }

            var keystore = Environment.GetEnvironmentVariable("BOMBOO_KEYSTORE");
            bool signed = !string.IsNullOrEmpty(keystore) && File.Exists(keystore);
            PlayerSettings.Android.useCustomKeystore = signed;
            if (signed)
            {
                PlayerSettings.Android.keystoreName = Path.GetFullPath(keystore);
                PlayerSettings.Android.keystorePass = Environment.GetEnvironmentVariable("BOMBOO_KEYSTORE_PASS") ?? "";
                PlayerSettings.Android.keyaliasName = Environment.GetEnvironmentVariable("BOMBOO_KEY_ALIAS") ?? "bomboo";
                PlayerSettings.Android.keyaliasPass = Environment.GetEnvironmentVariable("BOMBOO_KEY_PASS") ?? PlayerSettings.Android.keystorePass;
            }
            Debug.Log($"[Bomboo] Release {PlayerSettings.bundleVersion} (code {PlayerSettings.Android.bundleVersionCode}), signed with {(signed ? "your key" : "the debug key")}");
            bool ok = false;
            try { ok = Build($"Builds/Bomboo-{PlayerSettings.bundleVersion}.apk"); }
            finally
            {
                // Don't leave the key's path or passwords in the project settings.
                PlayerSettings.Android.useCustomKeystore = false;
                PlayerSettings.Android.keystoreName = "";
                PlayerSettings.Android.keystorePass = "";
                PlayerSettings.Android.keyaliasName = "";
                PlayerSettings.Android.keyaliasPass = "";
                AssetDatabase.SaveAssets();
            }
            ExitInBatch(ok);
        }

        /// <summary>
        /// Live depth (real chairs, people and the player's own body hide the museum) needs Unity OpenXR: Meta's
        /// occlusion feature on Android; without it Meta's EnvironmentDepthManager reports "not supported".
        /// </summary>
        public static void EnableDepthOcclusion()
        {
            var settings = UnityEngine.XR.OpenXR.OpenXRSettings.GetSettingsForBuildTargetGroup(BuildTargetGroup.Android);
            var occlusion = settings ? settings.GetFeature<UnityEngine.XR.OpenXR.Features.Meta.AROcclusionFeature>() : null;
            if (!occlusion) { Debug.LogWarning("[Bomboo] OpenXR: no Meta Quest Occlusion feature (is com.unity.xr.meta-openxr installed?)"); return; }
            var session = settings.GetFeature<UnityEngine.XR.OpenXR.Features.Meta.ARSessionFeature>();   // occlusion needs it
            if ((session && !session.enabled) || !occlusion.enabled)
            {
                if (session) session.enabled = true;
                occlusion.enabled = true;
                EditorUtility.SetDirty(settings);
                AssetDatabase.SaveAssets();
            }
            Debug.Log("[Bomboo] OpenXR: Meta Quest Occlusion on (live depth)");
        }

        static bool Build(string path)
        {
            var scenes = EditorBuildSettings.scenes.Where(s => s.enabled).Select(s => s.path).ToArray();
            if (scenes.Length == 0) scenes = new[] { HelloScenePath };
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);

            EnableDepthOcclusion();
            PlayerSettings.enableFrameTimingStats = true;   // PerfTour reads the CPU/GPU frame times
            PlayerSettings.SetStackTraceLogType(LogType.Log, StackTraceLogType.None);   // a readable headset log
            var report = BuildPipeline.BuildPlayer(new BuildPlayerOptions
            {
                scenes = scenes,
                locationPathName = path,
                target = BuildTarget.Android,
                targetGroup = BuildTargetGroup.Android,
                options = BuildOptions.None,
            });

            var s = report.summary;
            Debug.Log($"[Bomboo] Build {s.result}: {s.outputPath} ({s.totalSize / (1024 * 1024)} MB) in {s.totalTime:mm\\:ss}, {s.totalErrors} errors");
            return s.result == BuildResult.Succeeded;
        }
    }
}
