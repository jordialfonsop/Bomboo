using Bomboo.Core;
using UnityEngine;

namespace Bomboo.Museum
{
    /// <summary>
    /// A wing's glass display case (VISUALS_PLAN §4): locked (dark glass) while its exhibit is unsolved; when the
    /// exhibit is solved a beam of light travels from the wing's set-piece to the case, then the lid slides open
    /// and the case lights up warm. The finale's plaque and cable belong to the open case
    /// (<see cref="FinaleExhibit"/> shows the plaque once <see cref="IsOpen"/>). Greybox until the art pass.
    /// </summary>
    public sealed class DisplayCase : MonoBehaviour
    {
        public ExhibitBase exhibit;
        [Tooltip("The case's glass body (tinted by state).")]
        public Renderer glass;
        [Tooltip("The lid's hinge, on the case's back top edge (the lid is its child).")]
        public Transform lid;
        [Tooltip("Where the unlock beam starts: the wing's set-piece.")]
        public Transform beamFrom;
        public LineRenderer beam;
        public Light glow;
        public float beamSeconds = 1.2f, lidSeconds = 0.8f;
        [Tooltip("How far the lid swings open (less for a case against a wall).")]
        public float lidAngle = 105f;

        public enum CaseState { Locked, Unlocking, Open }
        public CaseState State { get; private set; } = CaseState.Locked;
        public bool IsOpen => State == CaseState.Open;

        static readonly int BaseColor = Shader.PropertyToID("_BaseColor");
        static readonly Color LockedGlass = new Color(0.06f, 0.07f, 0.1f, 0.62f), OpenGlass = new Color(1f, 0.92f, 0.78f, 0.12f);
        MaterialPropertyBlock _block;
        Quaternion _lidClosed;
        bool _lidKnown;
        float _t;   // seconds into the unlock

        void OnEnable()
        {
            if (!exhibit) return;
            exhibit.StateChanged += OnExhibit;
            Show(exhibit.State == ExhibitState.Done);
        }

        void OnDisable()
        {
            if (exhibit) exhibit.StateChanged -= OnExhibit;
        }

        void OnExhibit(ExhibitState s)
        {
            if (s == ExhibitState.Done && State == CaseState.Locked)
            {
                State = CaseState.Unlocking;
                _t = 0;
                Debug.Log($"[Bomboo] Case {(int)exhibit.Id + 1}: unlocking");
            }
            else if (s != ExhibitState.Done) Show(false);
        }

        /// <summary>Straight to locked or open, no animation (a reset, a resumed run, the showcase pictures).</summary>
        public void Show(bool open)
        {
            State = open ? CaseState.Open : CaseState.Locked;
            _t = open ? beamSeconds + lidSeconds : 0;
            Apply();
        }

        void Update()
        {
            if (State != CaseState.Unlocking) return;
            _t += Time.deltaTime;
            if (_t >= beamSeconds + lidSeconds)
            {
                State = CaseState.Open;
                Debug.Log($"[Bomboo] Case {(int)exhibit.Id + 1}: open");
            }
            Apply();
        }

        void Apply()
        {
            if (lid && !_lidKnown) { _lidClosed = lid.localRotation; _lidKnown = true; }   // as built: closed
            float beamT = Mathf.Clamp01(_t / beamSeconds), lidT = Mathf.Clamp01((_t - beamSeconds) / lidSeconds);
            if (beam)
            {
                // The beam grows from the set-piece to the case, then fades while the lid opens.
                bool on = State == CaseState.Unlocking;
                beam.enabled = on;
                if (on && beamFrom)
                {
                    var from = beamFrom.position;
                    var to = transform.position;
                    beam.positionCount = 2;
                    beam.SetPosition(0, from);
                    beam.SetPosition(1, Vector3.Lerp(from, to, Smooth(beamT)));
                    var c = new Color(1f, 0.85f, 0.5f, 1f - lidT);
                    beam.startColor = beam.endColor = c;
                }
            }
            if (lid)
            {
                // Swings up and back on its hinge, like a jewellery case.
                lid.localRotation = _lidClosed * Quaternion.Euler(lidAngle * Smooth(lidT), 0, 0);
            }
            if (glass)
            {
                _block ??= new MaterialPropertyBlock();
                glass.GetPropertyBlock(_block);
                _block.SetColor(BaseColor, Color.Lerp(LockedGlass, OpenGlass, lidT));
                glass.SetPropertyBlock(_block);
            }
            if (glow)
            {
                glow.enabled = lidT > 0;
                glow.intensity = 1.2f * lidT;
            }
        }

        static float Smooth(float t) => t * t * (3 - 2 * t);
    }
}
