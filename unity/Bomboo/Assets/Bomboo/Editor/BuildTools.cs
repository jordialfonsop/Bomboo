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
        public static void BuildQuestApk()
        {
            var scenes = EditorBuildSettings.scenes.Where(s => s.enabled).Select(s => s.path).ToArray();
            if (scenes.Length == 0) scenes = new[] { HelloScenePath };
            Directory.CreateDirectory(Path.GetDirectoryName(ApkPath)!);

            PlayerSettings.enableFrameTimingStats = true;   // PerfTour reads the CPU/GPU frame times
            PlayerSettings.SetStackTraceLogType(LogType.Log, StackTraceLogType.None);   // a readable headset log
            var report = BuildPipeline.BuildPlayer(new BuildPlayerOptions
            {
                scenes = scenes,
                locationPathName = ApkPath,
                target = BuildTarget.Android,
                targetGroup = BuildTargetGroup.Android,
                options = BuildOptions.None,
            });

            var s = report.summary;
            Debug.Log($"[Bomboo] Build {s.result}: {s.outputPath} ({s.totalSize / (1024 * 1024)} MB) in {s.totalTime:mm\\:ss}, {s.totalErrors} errors");
            if (Application.isBatchMode) EditorApplication.Exit(s.result == BuildResult.Succeeded ? 0 : 1);
        }
    }
}
