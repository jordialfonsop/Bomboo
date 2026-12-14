using Bomboo.Core;
using UnityEngine;

namespace Bomboo.Museum
{
    /// <summary>
    /// What covers an exhibit until its key opens it: a steel roller shutter over a wing's alcove (it rolls up into
    /// its housing), the steel hatch over the Maat's bridge (its plates slide apart) or the glass cover over the
    /// bomb (it lifts). Each carries the exhibit's console icon, so the Defuser's NAV icon says which lock is next.
    /// Closed while the exhibit is dormant or waiting for its key; opens once it's unlocked; closes again when a
    /// new run resets it. What's under it stays hidden while it's closed.
    /// </summary>
    public sealed class Shutter : MonoBehaviour
    {
        public enum Kind { RollUp, SlideApart, Lift }

        public ExhibitBase exhibit;
        public Kind kind = Kind.RollUp;
        [Tooltip("RollUp: the curtain, its pivot at the top (it shrinks up into the housing).\nSlideApart / Lift: the parts that move.")]
        public Transform[] movers = new Transform[0];
        [Tooltip("SlideApart / Lift: each mover's local offset when fully open.")]
        public Vector3[] openOffsets = new Vector3[0];
        [Tooltip("Hidden while closed (the set-piece behind the shutter).")]
        public GameObject[] hiddenWhileClosed = new GameObject[0];
        [Tooltip("Hidden once fully open (the housing, the lock post), or nothing.")]
        public GameObject[] hiddenWhenOpen = new GameObject[0];
        public float openSeconds = 1.4f;

        float _t = -1;   // 0 = closed, 1 = open
        Vector3[] _closed;
        bool _wasOpen;

        void Awake() => Rebase();

        /// <summary>Takes the movers' current poses as closed (after the bridge is resized for the room).</summary>
        public void Rebase()
        {
            _closed = new Vector3[movers.Length];
            for (int i = 0; i < movers.Length; i++) if (movers[i]) _closed[i] = kind == Kind.RollUp ? movers[i].localScale : movers[i].localPosition;
            _applied = false;
            if (_t > 0 && _t < 1) _t = 0;
        }

        void Update()
        {
            bool open = exhibit && exhibit.Unlocked;
            float target = open ? 1f : 0f;
            if (_t < 0) _t = target;                      // first frame: no animation
            if (open && !_wasOpen && _t < 0.5f) WorldSound.Play(UiSound.Shutter, transform.position, 0.8f);
            _wasOpen = open;
            if (Mathf.Approximately(_t, target) && _applied) return;
            _t = Mathf.MoveTowards(_t, target, Time.deltaTime / (target > 0 ? openSeconds : 0.3f));
            Apply();
        }

        bool _applied;

        /// <summary>Straight to open or closed (a resumed run, the showcase pictures).</summary>
        public void Show(bool open) { _t = open ? 1 : 0; Apply(); }

        void Apply()
        {
            _applied = true;
            if (_closed == null) Awake();
            float k = _t * _t * (3 - 2 * _t);
            for (int i = 0; i < movers.Length; i++)
            {
                var m = movers[i];
                if (!m) continue;
                if (kind == Kind.RollUp)
                {
                    var s = _closed[i];
                    m.localScale = new Vector3(s.x, Mathf.Max(0.001f, s.y * (1f - k)), s.z);
                    m.gameObject.SetActive(k < 0.999f);
                }
                else
                {
                    var off = i < openOffsets.Length ? openOffsets[i] : Vector3.zero;
                    m.localPosition = _closed[i] + off * k;
                    m.gameObject.SetActive(k < 0.999f || kind != Kind.Lift);
                }
            }
            foreach (var g in hiddenWhileClosed) if (g && g.activeSelf != (_t > 0.001f)) g.SetActive(_t > 0.001f);
            foreach (var g in hiddenWhenOpen) if (g && g.activeSelf != (_t < 0.999f)) g.SetActive(_t < 0.999f);
        }
    }
}
