using System.Collections;
using System.Collections.Generic;
using UnityEngine;

namespace Bomboo.Spikes
{
    /// <summary>
    /// Spike S5 (STRUCTURE_PLAN §5.2 and §10): a 5-row tile bridge over a chasm, walked for real (room-scale).
    /// One tile per row is cracked. Standing on it, or stepping off the side into the chasm:
    /// the tile drops → 0.3 s fade to black → fade back in with a blue path over the chasm →
    /// the player walks back to the start platform on it → the bridge resets.
    /// The world never moves under the player, so it stays aligned with the real room.
    /// Feet aren't tracked, so the head position is the proxy (with a short dwell, so leaning to look isn't a step).
    /// Pass: 5 testers, nobody uncomfortable, nobody feels a fall was unfair.
    /// </summary>
    public class S5TileBridge : MonoBehaviour
    {
        [System.Serializable]
        public class Tile { public Transform transform; public bool cracked; [System.NonSerialized] public Vector3 home; }

        /// <summary>Row-major: row r → [2r] the left tile (+z), [2r+1] the right tile (−z), walking along +x.</summary>
        public List<Tile> tiles = new();
        public Transform head;                 // CenterEyeAnchor
        public Bomboo.Player.ViewFade fade;
        public Transform returnPath;
        public TextMesh label;
        [SerializeField] float dwellSeconds = 0.25f;

        public static int Falls, Crossings;

        enum State { Away, Ready, Returning }
        State _state;
        bool _busy;
        float _dwell, _xs, _xe, _zc, _z0, _z1, _pitch;

        /// <summary>Called by RoomFitLayout: start platform ends at xs, end platform starts at xe, bridge centre line zc, chasm z0..z1.</summary>
        public void Configure(float xs, float xe, float zc, float z0, float z1)
        {
            (_xs, _xe, _zc, _z0, _z1) = (xs, xe, zc, z0, z1);
            _pitch = (xe - xs) / 5f;
            float length = Mathf.Min(_pitch - 0.08f, 0.55f);
            for (int i = 0; i < tiles.Count; i++)
            {
                var t = tiles[i];
                t.transform.localPosition = new Vector3(xs + _pitch * (i / 2 + 0.5f), -0.03f, zc + (i % 2 == 0 ? 0.35f : -0.35f));
                t.transform.localRotation = Quaternion.identity;
                t.transform.localScale = new Vector3(length, 0.1f, 0.5f);
                t.home = t.transform.localPosition;
            }
            if (returnPath)
            {
                returnPath.localPosition = new Vector3((xs + xe) / 2f, -0.02f, zc);
                returnPath.localScale = new Vector3(xe - xs, 0.05f, 0.6f);
            }
            if (label)
            {
                label.transform.localPosition = new Vector3(xe + 0.3f, 1.8f, zc);
                label.transform.localRotation = Quaternion.Euler(0, 90, 0);
            }
        }

        void Start()
        {
            if (returnPath) returnPath.gameObject.SetActive(false);
            Report();
        }

        void Update()
        {
            if (_busy || head == null || _pitch <= 0) return;
            var p = transform.InverseTransformPoint(head.position);
            bool inStrip = p.z > _z0 && p.z < _z1;
            bool inStart = inStrip && p.x < _xs;
            bool inEnd = inStrip && p.x > _xe;

            if (_state == State.Returning)
            {
                if (inStart) { ResetTiles(); _state = State.Ready; Report(); }
                return;
            }
            if (inStart) { _state = State.Ready; _dwell = 0; return; }
            if (inEnd)
            {
                if (_state == State.Ready) { Crossings++; BeginReturn(); }
                return;
            }
            if (!inStrip) { _dwell = 0; return; }

            float dz = p.z - _zc;
            if (Mathf.Abs(dz) > 0.65f) { StartCoroutine(Fall(null)); return; }   // stepped off the side
            if (Mathf.Abs(dz) < 0.08f) { _dwell = 0; return; }                   // between the two tiles: undecided
            int row = Mathf.Clamp((int)((p.x - _xs) / _pitch), 0, 4);
            var tile = tiles[row * 2 + (dz > 0 ? 0 : 1)];
            if (!tile.cracked) { _dwell = 0; return; }
            _dwell += Time.deltaTime;
            if (_dwell >= dwellSeconds) StartCoroutine(Fall(tile));
        }

        IEnumerator Fall(Tile tile)
        {
            _busy = true;
            _dwell = 0;
            Falls++;
            if (tile != null) StartCoroutine(Drop(tile.transform));
            if (fade) yield return fade.FadeOut();
            yield return new WaitForSeconds(0.3f);
            BeginReturn();
            if (fade) yield return fade.FadeIn();
            _busy = false;
        }

        void BeginReturn()
        {
            _state = State.Returning;
            if (returnPath) returnPath.gameObject.SetActive(true);
            Report();
        }

        void ResetTiles()
        {
            foreach (var t in tiles) t.transform.localPosition = t.home;
            if (returnPath) returnPath.gameObject.SetActive(false);
        }

        static IEnumerator Drop(Transform t)
        {
            var start = t.localPosition;
            for (float time = 0; time < 0.4f; time += Time.deltaTime)
            {
                t.localPosition = start + Vector3.down * (20f * time * time);
                yield return null;
            }
        }

        void Report()
        {
            var text = $"S5 BRIDGE\nfalls {Falls}   crossings {Crossings}" +
                       (_state == State.Returning ? "\nwalk back to the start\non the blue path" : "");
            if (label) label.text = text;
            Debug.Log($"[Bomboo] S5 falls={Falls} crossings={Crossings} state={_state}");
        }
    }
}
