using Bomboo.Core;
using Bomboo.Net;
using Bomboo.Player;
using UnityEngine;

namespace Bomboo.Museum
{
    /// <summary>
    /// Exhibit 1, the Safe (GAMEPLAY_PLAN §4.1). A painting on the Renaissance wing's wall swings open when the
    /// Explorer touches its handle, showing a safe. The safe's dial follows the Defuser's knob A0 (DIAL); knob A1
    /// picks the slot (SLOT), shown by an amber code light. A small lamp on the lock glows green while the dial is
    /// on the right digit for that slot (only the Explorer sees it). ▶ on the console (SAFE,TRY) locks the digit
    /// into the slot: right → its code light turns green, wrong → −15 s. All 4 → the door opens.
    /// </summary>
    public sealed class SafeExhibit : ExhibitBase
    {
        [Header("Set-piece")]
        public Transform paintingHinge;
        public Transform paintingHandle;
        public Transform doorHinge;
        public Transform dial;
        public TMPro.TMP_Text dialDigit;
        public Renderer lamp;
        public Renderer[] codeLights = new Renderer[SafeLogic.DefaultLength];
        public TMPro.TMP_Text label;

        public override ExhibitId Id => ExhibitId.Safe;
        public SafeLogic Logic { get; private set; }

        static readonly Color Off = new Color(0.08f, 0.08f, 0.08f), Green = new Color(0.2f, 1f, 0.3f), Red = new Color(1f, 0.1f, 0.05f),
            Amber = new Color(1f, 0.55f, 0.08f);
        bool _paintingOpen;
        float _paintingAngle, _doorAngle, _dialAngle, _redUntil, _completeAt = -1;

        protected override void OnWake()
        {
            Logic = new SafeLogic(Run.Seed);
            _paintingOpen = false;
            _completeAt = -1;
            ShowLabel("Renaissance Art\nTouch the painting's handle");
            Debug.Log($"[Bomboo] Safe: combination {Logic}");
        }

        protected override void OnEnterWing()
        {
            Bomb?.SetMode(BombMode.Safe);
            Bomb?.StartSafe(Logic.Combination.Length, Logic.EnteredDigits());
        }

        protected override void OnReset()
        {
            Logic = null;
            _paintingOpen = false;
            _paintingAngle = _doorAngle = _dialAngle = 0;
            _completeAt = -1;
            Pose();
            ShowLabel("");
        }

        protected override void OnFinished()
        {
            _paintingOpen = true;
            ShowLabel("Renaissance Art\nSolved");
        }

        public override void OnBombMessage(Message m)
        {
            if (Logic == null || State != ExhibitState.Engaged) return;
            if (Protocol.TryParseDial(m, out var digit))
            {
                Logic.SetDial(digit);
                return;
            }
            if (Protocol.TryParseSlot(m, out var slot))
            {
                Logic.SetSlot(slot);
                return;
            }
            if (!Protocol.TryParseSafeTry(m, out var index, out var tried)) return;
            switch (Logic.Try(index, tried))
            {
                case SafeLogic.TryResult.Correct:
                    Bomb?.SafeResult(index, true);
                    Correct(transform.position);
                    Debug.Log($"[Bomboo] Safe: slot {index + 1} correct ({tried})");
                    if (Logic.Solved)
                    {
                        _completeAt = Time.time + 1.5f;   // let the door swing first
                        ShowLabel("Renaissance Art\nThe safe is open!");
                    }
                    break;
                case SafeLogic.TryResult.Wrong:
                    Bomb?.SafeResult(index, false);
                    Debug.Log($"[Bomboo] Safe: slot {index + 1} wrong ({tried})");
                    _redUntil = Time.time + 0.6f;
                    Penalty("safe: wrong digit");
                    break;
            }
        }

        protected override void Update()
        {
            base.Update();
            if (Logic != null && State != ExhibitState.Dormant && !_paintingOpen && paintingHandle && Pokers.Touching(paintingHandle.position, 0.12f))
            {
                _paintingOpen = true;
                Debug.Log("[Bomboo] Safe: painting swung open");
                ShowLabel("Renaissance Art\nThe Defuser turns the dial and picks the slot");
            }
            if (_completeAt > 0 && Time.time >= _completeAt)
            {
                _completeAt = -1;
                Complete();
            }

            float k = 1f - Mathf.Exp(-Time.deltaTime / 0.08f);   // ~80 ms easing, as GAMEPLAY_PLAN §4.1
            _paintingAngle = Mathf.Lerp(_paintingAngle, _paintingOpen ? 105f : 0f, 1f - Mathf.Exp(-Time.deltaTime / 0.25f));
            bool doorOpen = Logic != null && Logic.Solved || State == ExhibitState.Done;
            _doorAngle = Mathf.Lerp(_doorAngle, doorOpen ? 100f : 0f, 1f - Mathf.Exp(-Time.deltaTime / 0.35f));
            if (Logic != null && Logic.Dial >= 0) _dialAngle = Mathf.LerpAngle(_dialAngle, -Logic.Dial * 36f, k);
            Pose();

            if (dialDigit) dialDigit.text = Logic != null && Logic.Dial >= 0 ? Logic.Dial.ToString() : "";
            var lampColor = Time.time < _redUntil ? Red : Logic != null && Logic.LampGreen ? Green : Off;
            Tint(lamp, lampColor);
            for (int i = 0; i < codeLights.Length; i++)
            {
                bool open = Logic != null && i < Logic.Open.Length && Logic.Open[i] || State == ExhibitState.Done;
                bool selected = Logic != null && !open && i == Logic.Slot && State == ExhibitState.Engaged;
                Tint(codeLights[i], open ? Green : selected ? Amber * (0.6f + 0.4f * Mathf.Sin(Time.time * 6f)) : Off);
            }
        }

        void Pose()
        {
            if (paintingHinge) paintingHinge.localRotation = Quaternion.Euler(0, _paintingAngle, 0);
            if (doorHinge) doorHinge.localRotation = Quaternion.Euler(0, _doorAngle, 0);
            if (dial) dial.localRotation = Quaternion.Euler(0, 0, _dialAngle);
        }

        static void Tint(Renderer r, Color c) => Shade.Tint(r, c);

        void ShowLabel(string s)
        {
            if (label) label.text = s;
        }
    }
}
