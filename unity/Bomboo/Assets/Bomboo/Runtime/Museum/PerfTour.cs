using System.Collections;
using System.Collections.Generic;
using System.Linq;
using Bomboo.Core;
using UnityEngine;

namespace Bomboo.Museum
{
    /// <summary>
    /// The budget check on the device (VISUALS_PLAN §8) without anyone in the headset. Started only by launching
    /// the app with <c>--ez bomboo.perf true</c>, and only in the lobby: once the museum is placed, it moves the
    /// camera rig so the headset's view stands where the Explorer would stand at each exhibit, the Main Hall,
    /// each portal window and around the room, holds each view for a few seconds, and logs the frame rate, the
    /// CPU and GPU frame times (FrameTimingManager), and the renderers, draw calls (renderer × material, before
    /// batching) and triangles the view contains. Then it puts the rig back.
    /// The passthrough doesn't move with the rig, so in the headset the museum would look like it swims.
    /// </summary>
    public sealed class PerfTour : MonoBehaviour
    {
        public float settleSeconds = 1.5f, measureSeconds = 4f;
        public const string IntentFlag = "bomboo.perf";

        /// <summary>True while the tour runs: <see cref="MuseumReveal"/> keeps the museum shown in the lobby for it.</summary>
        public static bool Active { get; private set; }

        struct View { public string Name; public Vector3 Eye; public Vector3 Forward; }

        IEnumerator Start()
        {
            if (!Requested()) yield break;
            Debug.Log("[Bomboo] Perf: tour requested");
            Active = true;
            MuseumLayout layout = null;
            while (!(layout = FindAnyObjectByType<MuseumLayout>()) || !layout.Placed) yield return null;
            yield return new WaitForSeconds(3f);

            var game = GameManager.Instance;
            if (game && game.Logic.Phase != RunPhase.Lobby && game.Logic.Phase != RunPhase.Connecting)
            {
                Debug.Log($"[Bomboo] Perf: skipped, the run is in {game.Logic.Phase}");
                Active = false;
                yield break;
            }
            var rig = FindAnyObjectByType<OVRCameraRig>();
            if (!rig || !rig.centerEyeAnchor) { Debug.LogWarning("[Bomboo] Perf: no camera rig"); Active = false; yield break; }

            var root = rig.transform;
            var head = rig.centerEyeAnchor;
            var cam = head.GetComponent<Camera>();
            root.GetPositionAndRotation(out var homePos, out var homeRot);
            // MRUK's world lock keeps the tracking space on the room every frame; it would fight the tour's moves.
            var mruk = Meta.XR.MRUtilityKit.MRUK.Instance;
            bool worldLock = mruk && mruk.EnableWorldLock;
            if (worldLock) mruk.EnableWorldLock = false;
            var renderers = FindObjectsByType<Renderer>(FindObjectsSortMode.None);
            var lights = FindObjectsByType<Light>(FindObjectsSortMode.None);

            var results = new List<string>();
            foreach (var v in Views(layout))
            {
                float t0 = Time.realtimeSinceStartup;
                var main = new List<double>(); var render = new List<double>(); var gpu = new List<double>();
                int frames = 0;
                while (Time.realtimeSinceStartup - t0 < settleSeconds + measureSeconds)
                {
                    Aim(root, head, v);
                    yield return null;
                    if (Time.realtimeSinceStartup - t0 < settleSeconds) continue;
                    frames++;
                    FrameTimingManager.CaptureFrameTimings();
                    var ft = new FrameTiming[1];
                    if (FrameTimingManager.GetLatestTimings(1, ft) > 0)
                    {
                        // The main thread's own work (its frame minus the wait for the display), the render thread's, the GPU's.
                        if (ft[0].cpuMainThreadFrameTime > 0) main.Add(ft[0].cpuMainThreadFrameTime - ft[0].cpuMainThreadPresentWaitTime);
                        if (ft[0].cpuRenderThreadFrameTime > 0) render.Add(ft[0].cpuRenderThreadFrameTime);
                        if (ft[0].gpuFrameTime > 0) gpu.Add(ft[0].gpuFrameTime);
                    }
                }
                Count(renderers, lights, out int visible, out int draws, out long tris, out int liveLights);
                // On the Quest the GPU time often reads 0 here: the headset's own log (VrApi "App=") has it.
                string g = gpu.Count > 0 ? $"gpu {Avg(gpu):0.0} ms (p95 {P95(gpu):0.0})" : "gpu n/a";
                string line = $"{v.Name,-22} {frames / measureSeconds,5:0.0} fps  main {Avg(main):0.0} ms (p95 {P95(main):0.0})  render {Avg(render):0.0} ms  {g}  | {visible} renderers, ~{draws} draws, {tris / 1000f:0.0} k tris, {liveLights} lights";
                Debug.Log("[Bomboo] Perf: " + line);
                results.Add(line);
            }
            root.SetPositionAndRotation(homePos, homeRot);
            if (worldLock) mruk.EnableWorldLock = true;
            Active = false;
            string summary = $"done, {results.Count} views at {(OVRManager.display != null ? OVRManager.display.displayFrequency : 0):0} Hz";
            Debug.Log("[Bomboo] Perf: " + summary);
            try
            {
                var path = System.IO.Path.Combine(Application.persistentDataPath, "perf.txt");
                System.IO.File.WriteAllLines(path, results.Append(summary));
                Debug.Log("[Bomboo] Perf: written to " + path);
            }
            catch (System.Exception e) { Debug.LogWarning("[Bomboo] Perf: can't write the results: " + e.Message); }
        }

        static bool Requested()
        {
#if UNITY_ANDROID && !UNITY_EDITOR
            try
            {
                using var player = new AndroidJavaClass("com.unity3d.player.UnityPlayer");
                using var activity = player.GetStatic<AndroidJavaObject>("currentActivity");
                using var intent = activity.Call<AndroidJavaObject>("getIntent");
                return intent != null && intent.Call<bool>("getBooleanExtra", IntentFlag, false);
            }
            catch (System.Exception e) { Debug.LogWarning("[Bomboo] Perf: can't read the launch intent: " + e.Message); return false; }
#else
            return System.Environment.GetCommandLineArgs().Contains("-" + IntentFlag);
#endif
        }

        /// <summary>Moves the rig so the centre eye sits at the view's eye, looking along it, whatever the headset's own pose.</summary>
        static void Aim(Transform root, Transform head, View v)
        {
            var relRot = Quaternion.Inverse(root.rotation) * head.rotation;
            var relPos = root.InverseTransformPoint(head.position);
            var want = Quaternion.LookRotation(v.Forward, Vector3.up);
            root.rotation = want * Quaternion.Inverse(relRot);
            root.position = v.Eye - root.rotation * relPos;
        }

        static IEnumerable<View> Views(MuseumLayout layout)
        {
            const float eye = 1.6f;
            Vector3 Down(Vector3 f, float deg) => Quaternion.AngleAxis(deg, Vector3.Cross(Vector3.up, f).normalized) * f;
            var points = new List<Vector3>();
            for (int i = 0; i < layout.wings.Length; i++)
            {
                var w = layout.wings[i];
                if (!w || !w.gameObject.activeInHierarchy) continue;
                points.Add(w.position);
                yield return new View { Name = $"wing {i + 1} {w.name}", Eye = w.TransformPoint(0, eye, 0), Forward = Down(w.forward, 12f) };
            }
            if (layout.mainHall)
            {
                var h = layout.mainHall;
                points.Add(h.position);
                yield return new View { Name = "main hall", Eye = h.TransformPoint(0, eye, -1.1f), Forward = Down(h.forward, 22f) };
            }
            foreach (var p in layout.portals)
                if (p && p.gameObject.activeInHierarchy)
                    yield return new View { Name = p.name.Replace("Portal Window: ", "portal "), Eye = p.TransformPoint(0, eye, -1.4f), Forward = Down(p.forward, 5f) };
            if (points.Count == 0) yield break;
            var c = points.Aggregate(Vector3.zero, (a, b) => a + b) / points.Count;
            c.y = eye;
            for (int yaw = 0; yaw < 360; yaw += 90)
                yield return new View { Name = $"room centre {yaw}°", Eye = c, Forward = Down(Quaternion.Euler(0, yaw, 0) * Vector3.forward, 10f) };
            yield return new View { Name = "passthrough only", Eye = c, Forward = Vector3.up };
        }

        static void Count(Renderer[] renderers, Light[] lights, out int visible, out int draws, out long tris, out int liveLights)
        {
            visible = 0; draws = 0; tris = 0; liveLights = 0;
            foreach (var r in renderers)
            {
                if (!r || !r.enabled || !r.gameObject.activeInHierarchy || !r.isVisible) continue;
                visible++;
                Mesh mesh = r is SkinnedMeshRenderer s ? s.sharedMesh : r.TryGetComponent<MeshFilter>(out var mf) ? mf.sharedMesh : null;
                int subs = mesh ? mesh.subMeshCount : 1;
                draws += Mathf.Max(1, Mathf.Min(subs, r.sharedMaterials.Length));
                if (mesh) for (int s2 = 0; s2 < subs; s2++) tris += mesh.GetIndexCount(s2) / 3;
            }
            foreach (var l in lights) if (l && l.enabled && l.gameObject.activeInHierarchy && l.intensity > 0) liveLights++;
        }

        static double Avg(List<double> xs) => xs.Count == 0 ? 0 : xs.Average();
        static double P95(List<double> xs) => xs.Count == 0 ? 0 : xs.OrderBy(x => x).ElementAt(Mathf.Min(xs.Count - 1, (int)(xs.Count * 0.95f)));
    }
}
