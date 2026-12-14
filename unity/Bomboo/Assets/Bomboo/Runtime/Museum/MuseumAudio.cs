using System.Threading.Tasks;
using Bomboo.Core;
using UnityEngine;

namespace Bomboo.Museum
{
    /// <summary>
    /// The museum's music and ambience (P7). The music follows the run: a slow theme in the lobby, a livelier one
    /// while exploring, a faster one with a ticking clock in the last minute, and an ending when the bomb is
    /// defused or explodes; it ducks while the run is paused. Each wing and the Main Hall has a quiet room sound
    /// that only carries a few metres. Everything is made by <see cref="AudioSynth"/> on a worker thread at start
    /// (no audio files). The game plays at full level: the loudness is the headset's own volume, set on the headset.
    /// </summary>
    public sealed class MuseumAudio : MonoBehaviour
    {
        [Range(0, 1)] public float musicLevel = 0.45f;
        [Range(0, 1)] public float ambienceLevel = 0.6f;
        [Tooltip("Music level while the run is paused, as a share of the normal level.")]
        [Range(0, 1)] public float pausedShare = 0.3f;
        [Tooltip("Room sounds fade out completely at this distance (m).")]
        public float ambienceReach = 3.5f;
        public float crossfadeSeconds = 2f;

        static readonly MusicState[] Loops = { MusicState.Lobby, MusicState.Exploring, MusicState.Hurry };

        Task<float[][]> _making;
        AudioClip[] _loops, _endings, _rooms, _stages;
        int _stage;
        AudioSource _a, _b, _ending;
        AudioSource _current;
        MusicState _state = MusicState.Silent;
        RunPhase _lastPhase = (RunPhase)(-1);
        float _endingUntil;
        bool _roomsPlaced;

        void Start()
        {
            // The loudness is the headset's own volume. Earlier versions set a level from the laptop and saved it
            // (often 0 while testing): forget it, so nothing is left muted.
            AudioListener.volume = 1f;
            if (PlayerPrefs.HasKey("bomboo.volume")) { PlayerPrefs.DeleteKey("bomboo.volume"); PlayerPrefs.Save(); }
            _a = Source("Music A");
            _b = Source("Music B");
            _ending = Source("Music Ending");
            _ending.loop = false;
            var started = Time.realtimeSinceStartup;
            _making = Task.Run(() =>
            {
                var all = new float[14][];
                for (int i = 0; i < 3; i++) all[i] = AudioSynth.Loop(Loops[i]);
                for (int k = 1; k <= 4; k++) all[9 + k] = AudioSynth.Loop(MusicState.Exploring, k);   // fuller the further in
                all[3] = AudioSynth.Ending(MusicState.Defused);
                all[4] = AudioSynth.Ending(MusicState.Exploded);
                for (int i = 0; i < 5; i++) all[5 + i] = AudioSynth.Room((Ambience)i);
                return all;
            });
            Debug.Log("[Bomboo] Sound: making the music and room sounds…");
        }

        AudioSource Source(string name)
        {
            var go = new GameObject(name);
            go.transform.SetParent(transform, false);
            var s = go.AddComponent<AudioSource>();
            s.playOnAwake = false;
            s.loop = true;
            s.spatialBlend = 0;
            s.volume = 0;
            return s;
        }

        void Update()
        {
            if (_loops == null)
            {
                if (_making == null || !_making.IsCompleted) return;
                if (_making.IsFaulted) { Debug.LogWarning($"[Bomboo] Sound: couldn't make the music ({_making.Exception?.GetBaseException().Message})"); enabled = false; return; }
                var all = _making.Result;
                _loops = new AudioClip[3];
                for (int i = 0; i < 3; i++) _loops[i] = Clip($"Music {Loops[i]}", all[i]);
                _endings = new[] { Clip("Ending Defused", all[3]), Clip("Ending Exploded", all[4]) };
                _rooms = new AudioClip[5];
                for (int i = 0; i < 5; i++) _rooms[i] = Clip($"Room {(Ambience)i}", all[5 + i]);
                _stages = new AudioClip[5];
                _stages[0] = _loops[1];
                for (int k = 1; k <= 4; k++) _stages[k] = Clip($"Music Exploring {k + 1}", all[9 + k]);
                Debug.Log($"[Bomboo] Sound: ready (theme RMS {AudioSynth.Rms(all[1]):0.00})");
            }

            if (!_roomsPlaced) PlaceRooms();

            var gm = GameManager.Instance;
            if (gm == null) return;
            var run = gm.Logic;
            if (run.Phase != _lastPhase)
            {
                if (run.Phase == RunPhase.Defused || run.Phase == RunPhase.Exploded)
                {
                    _ending.clip = _endings[run.Phase == RunPhase.Defused ? 0 : 1];
                    _ending.volume = musicLevel;
                    _ending.Play();
                    _endingUntil = Time.time + _ending.clip.length;
                }
                _lastPhase = run.Phase;
            }

            MusicState want;
            if (Time.time < _endingUntil) want = MusicState.Silent;
            else switch (run.Phase)
            {
                case RunPhase.Intro:
                case RunPhase.Exhibit: want = run.Hurry ? MusicState.Hurry : MusicState.Exploring; break;
                case RunPhase.Defused:
                case RunPhase.Exploded: want = MusicState.Silent; break;
                default: want = MusicState.Lobby; break;
            }
            int stage = Mathf.Clamp(run.ExhibitIndex, 0, 4);
            if (want != _state || (want == MusicState.Exploring && stage != _stage)) { _stage = stage; Switch(want); }

            float level = musicLevel * (run.IsPaused && run.IsRunning ? pausedShare : 1f);
            float step = Time.deltaTime / Mathf.Max(0.05f, crossfadeSeconds) * musicLevel;
            foreach (var s in new[] { _a, _b })
            {
                float target = s == _current && _state != MusicState.Silent ? level : 0f;
                s.volume = Mathf.MoveTowards(s.volume, target, step);
                if (s != _current && s.volume <= 0f && s.isPlaying) s.Stop();
            }
        }

        void Switch(MusicState to)
        {
            _state = to;
            if (to == MusicState.Silent) { _current = null; return; }
            var clip = to == MusicState.Exploring && _stages != null ? _stages[_stage] : _loops[System.Array.IndexOf(Loops, to)];
            var next = _current == _a ? _b : _a;
            next.clip = clip;
            next.volume = 0;
            // Lobby → exploring → last minute share one tempo-free harmony: starting each loop at its top is fine.
            next.Play();
            _current = next;
            Debug.Log($"[Bomboo] Sound: music {to}{(to == MusicState.Exploring ? $" (stage {_stage + 1}/5)" : "")}");
        }

        void PlaceRooms()
        {
            var layout = FindAnyObjectByType<MuseumLayout>();
            if (layout == null || !layout.Placed) return;
            _roomsPlaced = true;
            for (int i = 0; i < 4 && i < layout.wings.Length; i++)
                if (layout.wings[i] != null) Room(layout.wings[i], (Ambience)i, new Vector3(0, 1.3f, 0.4f));
            if (layout.mainHall != null) Room(layout.mainHall, Ambience.MainHall, new Vector3(0, 1.5f, 0));
        }

        void Room(Transform at, Ambience which, Vector3 local)
        {
            var go = new GameObject($"Room Sound {which}");
            go.transform.SetParent(at, false);
            go.transform.localPosition = local;
            var s = go.AddComponent<AudioSource>();
            s.clip = _rooms[(int)which];
            s.loop = true;
            s.spatialBlend = 1f;
            s.rolloffMode = AudioRolloffMode.Linear;
            s.minDistance = 0.6f;
            s.maxDistance = ambienceReach;
            s.dopplerLevel = 0;
            s.volume = ambienceLevel;
            s.time = Random.Range(0f, s.clip.length * 0.9f);   // the rooms don't tick in step
            s.Play();
        }

        static AudioClip Clip(string name, float[] samples)
        {
            var clip = AudioClip.Create(name, samples.Length, 1, AudioSynth.Rate, false);
            clip.SetData(samples, 0);
            return clip;
        }
    }
}
