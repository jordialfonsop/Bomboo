using System;
using System.Collections;
using System.Collections.Generic;
using System.Threading.Tasks;
using UnityEngine;
using UnityEngine.XR;

namespace Bomboo.Core
{
    /// <summary>The moments GAMEPLAY_PLAN §6 gives the same feedback everywhere.</summary>
    public enum FeedbackEvent
    {
        /// <summary>A right step: a digit, a hit, a stone, a crossed row, a cable in.</summary>
        Correct,
        /// <summary>A wrong answer (−15 s).</summary>
        Penalty,
        /// <summary>An exhibit solved: its display case unlocks.</summary>
        ExhibitSolved,
        /// <summary>The timer went under 60 s.</summary>
        Hurry,
        Defused,
        Exploded,
        Paused,
    }

    /// <summary>
    /// The Quest side of the feedback language (GAMEPLAY_PLAN §6): one call plays the sound, the controller
    /// pulse and, for a penalty, the "−15 s" in front of the Explorer. The console side needs nothing from here:
    /// the board already answers PEN, END and the exhibits' OK/BAD lines with its LCD and backlight (the buzzer
    /// stays muted). Sounds are short synthesised tones, kept quiet (<see cref="volume"/>); no audio files.
    /// Created on first use; outside Play mode it only raises <see cref="Played"/> (for tests).
    /// </summary>
    public sealed class FeedbackService : MonoBehaviour
    {
        [Tooltip("Master volume of the feedback sounds. Quiet on purpose.")]
        [Range(0, 1)] public float volume = 0.25f;
        [Tooltip("Controller pulses (hand tracking has none).")]
        public bool haptics = true;

        /// <summary>Every event, in Play mode or not, with where it happened (or the zero vector).</summary>
        public static event Action<FeedbackEvent, Vector3> Played;
        public static bool Muted;

        static FeedbackService _instance;
        AudioSource _audio;
        readonly Dictionary<FeedbackEvent, AudioClip> _clips = new Dictionary<FeedbackEvent, AudioClip>();
        static readonly List<InputDevice> Devices = new List<InputDevice>();

        /// <summary>Makes the service and its sounds now, on a worker thread, so the first of each event (a defuse
        /// right after the app starts, say) doesn't stall a frame making its sound.</summary>
        public static void Warm()
        {
            if (!Application.isPlaying || _instance) return;
            _instance = new GameObject("Feedback Service").AddComponent<FeedbackService>();
        }

        public static void Play(FeedbackEvent e, Vector3 at = default)
        {
            Played?.Invoke(e, at);
            if (!Application.isPlaying) return;
            Debug.Log($"[Bomboo] Feedback: {e}");
            if (!_instance) _instance = new GameObject("Feedback Service").AddComponent<FeedbackService>();
            _instance.Do(e);
        }

        void Awake()
        {
            if (_instance && _instance != this) { Destroy(gameObject); return; }
            _instance = this;
            _audio = gameObject.AddComponent<AudioSource>();
            _audio.playOnAwake = false;
            _audio.spatialBlend = 0f;
            _making = Task.Run(() =>
            {
                var all = new Dictionary<FeedbackEvent, float[]>();
                foreach (FeedbackEvent e in Enum.GetValues(typeof(FeedbackEvent))) all[e] = Samples(e);
                return all;
            });
        }

        Task<Dictionary<FeedbackEvent, float[]>> _making;

        void Update()
        {
            if (_making == null || !_making.IsCompleted) return;
            if (_making.Status == TaskStatus.RanToCompletion)
                foreach (var kv in _making.Result)
                    if (!_clips.ContainsKey(kv.Key)) _clips[kv.Key] = Clip(kv.Key, kv.Value);
            _making = null;
        }

        void Do(FeedbackEvent e)
        {
            if (!Muted && volume > 0)
            {
                if (!_clips.TryGetValue(e, out var clip)) _clips[e] = clip = Clip(e, Samples(e));
                _audio.PlayOneShot(clip, volume);
            }
            if (haptics) Pulse(e);
            if (e == FeedbackEvent.Penalty) StartCoroutine(Popup($"-{RunRules.PenaltySeconds} s", new Color(1f, 0.25f, 0.2f)));
            else if (e == FeedbackEvent.Hurry) StartCoroutine(Popup("1:00 LEFT", new Color(1f, 0.55f, 0.2f)));
        }

        static void Pulse(FeedbackEvent e)
        {
            float amp, secs;
            switch (e)
            {
                case FeedbackEvent.Correct: amp = 0.25f; secs = 0.05f; break;
                case FeedbackEvent.Penalty: amp = 0.6f; secs = 0.25f; break;
                case FeedbackEvent.ExhibitSolved: amp = 0.4f; secs = 0.15f; break;
                case FeedbackEvent.Exploded: amp = 0.8f; secs = 0.6f; break;
                case FeedbackEvent.Defused: amp = 0.4f; secs = 0.3f; break;
                default: return;
            }
            Devices.Clear();
            InputDevices.GetDevicesWithCharacteristics(InputDeviceCharacteristics.Controller | InputDeviceCharacteristics.HeldInHand, Devices);
            foreach (var d in Devices)
                if (d.TryGetHapticCapabilities(out var caps) && caps.supportsImpulse) d.SendHapticImpulse(0, amp, secs);
        }

        // ---------- The "−15 s" in front of the Explorer ----------

        IEnumerator Popup(string text, Color colour)
        {
            var cam = Camera.main;
            if (!cam) yield break;
            var go = new GameObject("Feedback Popup");
            var mesh = go.AddComponent<TMPro.TextMeshPro>();   // the default font from TMP Settings
            mesh.text = text;
            mesh.fontSize = 0.9f;
            mesh.fontStyle = TMPro.FontStyles.Bold;
            mesh.alignment = TMPro.TextAlignmentOptions.Center;
            mesh.textWrappingMode = TMPro.TextWrappingModes.NoWrap;
            mesh.color = colour;
            var head = cam.transform;
            var forward = Vector3.ProjectOnPlane(head.forward, Vector3.up).normalized;
            if (forward == Vector3.zero) forward = Vector3.forward;
            var start = head.position + forward * 0.9f - Vector3.up * 0.1f;
            go.transform.SetPositionAndRotation(start, Quaternion.LookRotation(forward));
            for (float t = 0; t < 1.2f; t += Time.deltaTime)
            {
                go.transform.position = start + Vector3.up * (0.12f * t);
                var c = colour;
                c.a = t < 0.8f ? 1f : 1f - (t - 0.8f) / 0.4f;
                mesh.color = c;
                yield return null;
            }
            Destroy(go);
        }

        // ---------- Tones ----------

        const int Rate = 44100;

        /// <summary>Short, soft sounds made of sine notes (and a little filtered noise for the explosion).</summary>
        /// Pure (no Unity calls), so it runs on any thread.
        static float[] Samples(FeedbackEvent e)
        {
            switch (e)
            {
                case FeedbackEvent.Correct: return Notes(0.09f, 0.18f, 1320, 1760);
                case FeedbackEvent.Penalty: return Notes(0f, 0.35f, new[] { 150f }, 0.4f);
                case FeedbackEvent.ExhibitSolved: return Notes(0.12f, 0.3f, 523, 659, 784);
                case FeedbackEvent.Hurry: return Notes(0.18f, 0.15f, 330, 330);
                case FeedbackEvent.Defused: return Notes(0.11f, 0.5f, 523, 659, 784, 1047);
                case FeedbackEvent.Paused: return Notes(0.16f, 0.12f, 220, 196, 175);
                case FeedbackEvent.Exploded: return Rumble(0.9f);
                default: return Notes(0, 0.1f, 440);
            }
        }

        static AudioClip Clip(FeedbackEvent e, float[] data)
        {
            var clip = AudioClip.Create($"Feedback {e}", data.Length, 1, Rate, false);
            clip.SetData(data, 0);
            return clip;
        }

        /// <summary>Notes one after another, <paramref name="step"/> s apart, each ringing for <paramref name="ring"/> s.
        /// A 0 frequency is a rest.</summary>
        static float[] Notes(float step, float ring, params float[] freqs) => Notes(step, ring, freqs, 0f);

        /// <param name="buzz">0 = a soft bell; towards 1 = a duller, buzzier tone (the penalty).</param>

        static float[] Notes(float step, float ring, float[] freqs, float buzz)
        {
            int n = Mathf.CeilToInt((step * (freqs.Length - 1) + ring) * Rate);
            var data = new float[n];
            for (int k = 0; k < freqs.Length; k++)
            {
                if (freqs[k] <= 0) continue;
                int from = Mathf.RoundToInt(step * k * Rate), len = Mathf.RoundToInt(ring * Rate);
                for (int i = 0; i < len && from + i < n; i++)
                {
                    float t = (float)i / Rate;
                    float env = Math.Min(1f, t / 0.005f) * (float)Math.Exp(-t * 5f / ring);
                    float ph = 2 * (float)Math.PI * freqs[k] * t;
                    float s = (float)Math.Sin(ph) + 0.3f * (float)Math.Sin(2 * ph) * (1 - buzz) + buzz * 0.5f * (float)Math.Sin(3 * ph);
                    data[from + i] += 0.35f * env * s;
                }
            }
            return data;
        }

        static float[] Rumble(float secs)
        {
            int n = Mathf.CeilToInt(secs * Rate);
            var data = new float[n];
            var rng = new System.Random(7);
            float lp = 0;
            for (int i = 0; i < n; i++)
            {
                float t = (float)i / Rate;
                lp += 0.04f * ((float)rng.NextDouble() * 2 - 1 - lp);   // low-passed noise: a thud, not a hiss
                data[i] = 2.5f * lp * Math.Min(1f, t / 0.01f) * (float)Math.Exp(-t * 4f);
            }
            return data;
        }
    }
}
