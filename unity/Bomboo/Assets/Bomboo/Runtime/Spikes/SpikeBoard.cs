using UnityEngine;
using UnityEngine.XR;

namespace Bomboo.Spikes
{
    /// <summary>
    /// Status board next to the start spot (spike S1 + S2): measured frame rate, display refresh,
    /// controller tracking, the room layout, and the S2 network status. Also logs S1 every 5 s for `adb logcat -s Unity`.
    /// Pass for S1: 90 Hz steady, both controllers tracked.
    /// </summary>
    public class SpikeBoard : MonoBehaviour
    {
        public TextMesh text;
        [SerializeField] float targetHz = 90f;

        int _frames, _seconds;
        float _elapsed, _fps, _worstMs, _frameWorst;

        void Start()
        {
            if (OVRManager.display != null) OVRManager.display.displayFrequency = targetHz;
            Debug.Log($"[Bomboo] P1 spikes scene running. XR device: '{XRSettings.loadedDeviceName}'");
            Invoke(nameof(LogRenderDiagnostics), 8f);
        }

        /// <summary>
        /// What is actually being drawn: the active render pipeline, renderers whose shader this device can't run
        /// (those draw magenta), and anything drawn close to the eyes. For checking the passthrough view without a screenshot.
        /// </summary>
        void LogRenderDiagnostics()
        {
            var rp = UnityEngine.Rendering.GraphicsSettings.currentRenderPipeline;
            var cam = Camera.main;
            Debug.Log($"[Bomboo] Render: pipeline={(rp ? rp.name : "BUILT-IN")} camera={(cam ? cam.name : "none")} " +
                      $"clear={(cam ? cam.clearFlags.ToString() : "-")} bg={(cam ? cam.backgroundColor.ToString() : "-")}");
            foreach (var r in FindObjectsByType<Renderer>(FindObjectsSortMode.None))
            {
                if (!r.enabled || !r.gameObject.activeInHierarchy) continue;
                bool near = cam && r.bounds.SqrDistance(cam.transform.position) < 1.5f * 1.5f;
                foreach (var m in r.sharedMaterials)
                {
                    bool bad = m == null || m.shader == null || !m.shader.isSupported;
                    if (bad || near)
                        Debug.Log($"[Bomboo] Render: {(bad ? "UNSUPPORTED " : "")}{(near ? "NEAR " : "")}{r.name} " +
                                  $"shader={(m && m.shader ? m.shader.name : "none")} bounds={r.bounds.size}");
                }
            }
        }

        static string LinkStatus()
        {
            var link = Bomboo.Net.BombLink.Current;
            if (link == null) return "Link: off";
            var rtt = double.IsNaN(link.RoundTripMs) ? "-" : $"{link.RoundTripMs:F0} ms";
            return $"Link: {link.State}  {link.TransportStatus}  RTT {rtt}  console {link.BoardPort ?? "-"}";
        }

        void Update()
        {
            _frames++;
            _elapsed += Time.unscaledDeltaTime;
            _frameWorst = Mathf.Max(_frameWorst, Time.unscaledDeltaTime * 1000f);
            if (_elapsed >= 1f)
            {
                _fps = _frames / _elapsed;
                _worstMs = _frameWorst;
                _frames = 0; _elapsed = 0; _frameWorst = 0;
                if (++_seconds % 5 == 0) LogS1();
            }

            if (text == null) return;
            float refresh = OVRManager.display != null ? OVRManager.display.displayFrequency : 0f;
            text.text =
                $"S1  {_fps:F0} fps  (display {refresh:F0} Hz, worst frame {_worstMs:F0} ms)\n" +
                $"    L {Tracking(XRNode.LeftHand)}   R {Tracking(XRNode.RightHand)}\n" +
                $"    {RoomFitLayout.Status}\n" +
                LinkStatus() + "\n" +
                $"S4  hits {S4ThrowRange.Hits} / throws {S4ThrowRange.Throws}\n" +
                $"S5  falls {S5TileBridge.Falls}   crossings {S5TileBridge.Crossings}";
        }

        /// <summary>Tracking as Unity's XR input sees it (works whatever the Meta plugin reports), plus the device name.</summary>
        static string Tracking(XRNode node)
        {
            var d = InputDevices.GetDeviceAtXRNode(node);
            if (!d.isValid) return "--";
            bool tracked = d.TryGetFeatureValue(CommonUsages.isTracked, out var t) && t;
            return $"{(tracked ? "tracked" : "not tracked")} ({d.name})";
        }

        void LogS1()
        {
            float refresh = OVRManager.display != null ? OVRManager.display.displayFrequency : 0f;
            bool ovrL = OVRInput.GetControllerPositionTracked(OVRInput.Controller.LTouch);
            bool ovrR = OVRInput.GetControllerPositionTracked(OVRInput.Controller.RTouch);
            Debug.Log($"[Bomboo] S1 fps={_fps:F1} refresh={refresh:F0}Hz worstFrame={_worstMs:F1}ms " +
                      $"L={Tracking(XRNode.LeftHand)} R={Tracking(XRNode.RightHand)} ovrL={ovrL} ovrR={ovrR} " +
                      $"active={OVRInput.GetActiveController()} | {RoomFitLayout.Status}");
        }
    }
}
