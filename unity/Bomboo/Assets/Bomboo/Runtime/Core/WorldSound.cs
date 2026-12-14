using System.Collections.Generic;
using UnityEngine;

namespace Bomboo.Core
{
    /// <summary>
    /// One-shot sounds in the museum, heard from where they happen (a key turning, a shutter, the safe's alarm, a
    /// tile giving way). The clips are made by <see cref="AudioSynth.Ui"/> on first use and kept; a few pooled
    /// 3D audio sources play them. Nothing happens outside Play mode.
    /// </summary>
    public static class WorldSound
    {
        [Range(0, 1)] public static float Volume = 0.7f;
        static readonly Dictionary<UiSound, AudioClip> Clips = new Dictionary<UiSound, AudioClip>();
        static readonly List<AudioSource> Sources = new List<AudioSource>();
        static Transform _root;
        static int _next;

        public static void Play(UiSound sound, Vector3 at, float level = 1f)
        {
            if (!Application.isPlaying) return;
            if (!Clips.TryGetValue(sound, out var clip) || !clip)
            {
                var samples = AudioSynth.Ui(sound);
                clip = AudioClip.Create($"World {sound}", samples.Length, 1, AudioSynth.Rate, false);
                clip.SetData(samples, 0);
                Clips[sound] = clip;
            }
            var src = Source();
            src.transform.position = at;
            src.PlayOneShot(clip, Volume * level);
        }

        static AudioSource Source()
        {
            if (!_root)
            {
                _root = new GameObject("World Sounds").transform;
                Object.DontDestroyOnLoad(_root.gameObject);
                Sources.Clear();
            }
            if (Sources.Count < 6)
            {
                var go = new GameObject($"Source {Sources.Count + 1}");
                go.transform.SetParent(_root, false);
                var s = go.AddComponent<AudioSource>();
                s.playOnAwake = false;
                s.spatialBlend = 0.8f;   // mostly from where it happens, never inaudible
                s.minDistance = 1.5f;
                s.maxDistance = 12f;
                s.rolloffMode = AudioRolloffMode.Linear;
                Sources.Add(s);
                return s;
            }
            _next = (_next + 1) % Sources.Count;
            return Sources[_next];
        }
    }
}
