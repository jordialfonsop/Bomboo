using UnityEngine;

namespace Bomboo.Spikes
{
    /// <summary>
    /// P0 check: asks for 90 Hz and logs the measured frame rate every 5 s, so a standalone build
    /// can be verified with `adb logcat -s Unity` without looking inside the headset.
    /// </summary>
    public class P0Heartbeat : MonoBehaviour
    {
        [SerializeField] float targetHz = 90f;
        float _elapsed;
        int _frames;

        void Start()
        {
            if (OVRManager.display != null) OVRManager.display.displayFrequency = targetHz;
            Debug.Log($"[Bomboo] P0 hello scene running. XR device: '{UnityEngine.XR.XRSettings.loadedDeviceName}'");
        }

        void Update()
        {
            _frames++;
            _elapsed += Time.unscaledDeltaTime;
            if (_elapsed < 5f) return;
            float refresh = OVRManager.display != null ? OVRManager.display.displayFrequency : 0f;
            Debug.Log($"[Bomboo] fps={_frames / _elapsed:F1} refresh={refresh:F0}Hz");
            _elapsed = 0f;
            _frames = 0;
        }
    }
}
