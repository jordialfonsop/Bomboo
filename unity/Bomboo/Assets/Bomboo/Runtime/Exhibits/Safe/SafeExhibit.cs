using Bomboo.Core;
using Bomboo.Net;
using Bomboo.Player;
using UnityEngine;

namespace Bomboo.Museum
{
    /// <summary>
    /// Exhibit 1, the Safe (GAMEPLAY_PLAN §4.1). Once its key opens the Renaissance wing, its alcove shows an
    /// empty frame: the masterpiece has been hidden among the paintings hung round the room (4–6 by difficulty,
    /// at random free wall spots each run), and one of them hides a digital wall safe. The bomb console's buzzer
    /// is a radar: its LCD meter fills the closer the Explorer's head is to that painting (SAFE,HUNT, then SAFE,NEAR); it makes no sound.
    /// The Explorer lifts paintings off the wall; behind the right one the safe shows and the console switches to
    /// the code (SAFE,START): knob A0 sets the digit, knob A1 the slot, ▶ locks it in (SAFE,TRY): wrong −15 s.
    /// The safe has no buttons: it must not be touched. A hand on it sets off its alarm (a siren, a red strobe,
    /// "DON'T TOUCH IT!" on the console, SAFE,ALARM) and costs −15 s. All 4 digits → its door swings open and
    /// the key for the next exhibit is inside.
    /// </summary>
    public sealed class SafeExhibit : ExhibitBase
    {
        [Header("Set-piece")]
        [Tooltip("The paintings hung round the room (as many as the difficulty asks for are used).")]
        public SafePainting[] paintings = new SafePainting[0];
        [Tooltip("The digital safe (moved behind the right painting each run).")]
        public Transform safeRoot;
        public Transform doorHinge;
        public TMPro.TMP_Text display;
        public Renderer statusLed;
        public Renderer beacon;
        public Light strobe;
        [Tooltip("The safe's front face: a hand inside this box (local to the safe, m) touches it.")]
        public Vector3 touchCentre = new Vector3(0, 0, -0.07f), touchSize = new Vector3(0.42f, 0.42f, 0.05f);
        [Tooltip("The painting hangs with its centre this high (m).")]
        public float hookHeight = 1.42f;
        public TMPro.TMP_Text label;

        public override ExhibitId Id => ExhibitId.Safe;
        public SafeLogic Logic { get; private set; }
        public SafePainting Real { get; private set; }
        public bool Revealed { get; private set; }

        static readonly Color Green = new Color(0.2f, 1f, 0.3f), Red = new Color(1f, 0.08f, 0.04f), Amber = new Color(1f, 0.55f, 0.08f);
        const float AlarmSeconds = 2.5f, AlarmCooldown = 4f;
        float _doorAngle, _redUntil, _completeAt = -1, _alarmUntil = -10, _nextAlarm, _nextRadar;
        int _near = -1;
        bool _wasRight;
        OVRCameraRig _rig;

        public static int PaintingsFor(Difficulty d) => d == Difficulty.Easy ? 4 : d == Difficulty.Hard ? 6 : 5;

        protected override void OnWake()
        {
            Logic = new SafeLogic(Run.Seed);
            Revealed = false;
            _completeAt = -1;
            _near = -1;
            _doorAngle = 0;
            HangPaintings();
            ShowLabel("Renaissance Art\nThe masterpiece is missing");
            Debug.Log($"[Bomboo] Safe: combination {Logic}; behind {(Real ? Real.name : "no painting")}");
        }

        /// <summary>The paintings on the run's wall spots; the safe behind a random one of them.</summary>
        void HangPaintings()
        {
            var layout = GetComponentInParent<MuseumLayout>(true);
            int want = Mathf.Min(PaintingsFor(Run.Difficulty), paintings.Length);
            var plan = layout ? layout.Plan(Run.Seed, paintings.Length) : null;
            int hung = 0;
            for (int i = 0; i < paintings.Length; i++)
            {
                if (!paintings[i]) continue;
                if (plan != null && i < want && i < plan.Paintings.Count)
                {
                    paintings[i].transform.SetParent(layout.OnWalls, true);   // on the real wall, whatever the wing does
                    var spot = plan.Paintings[i];
                    paintings[i].Hang(spot.Pos + Vector3.up * (hookHeight + spot.Lift), spot.Rot);
                    hung++;
                }
                else paintings[i].Hide();
            }
            Real = null;
            if (hung > 0)
            {
                var rng = SeededRandom.For(Run.Seed, ExhibitId.Safe);
                Real = paintings[rng.Next(hung)];
                if (layout) safeRoot.SetParent(layout.OnWalls, true);
                safeRoot.localScale = Vector3.one;
                safeRoot.SetPositionAndRotation(Real.HookPosition, Real.transform.rotation);
            }
            // Out of the world until its painting comes down: nothing of it (its beacon, its light, its bulk) can give the real painting away.
            safeRoot.gameObject.SetActive(Real && Revealed);
        }

        protected override void OnEnterWing()
        {
            Bomb?.SetMode(BombMode.Safe);
            if (Revealed) Bomb?.StartSafe(Logic.Combination.Length, Logic.EnteredDigits());
            else { Bomb?.SafeHunt(); _near = -1; }
            ShowLabel(Revealed ? "Renaissance Art\nThe Defuser enters the code" :
                "Renaissance Art\nOne painting hides the safe.\nThe Defuser's radar\nknows which one.");
        }

        protected override void OnReset()
        {
            Logic = null;
            Revealed = false;
            _doorAngle = 0;
            _completeAt = -1;
            _alarmUntil = -10;
            foreach (var p in paintings) if (p) p.Hide();
            if (safeRoot) safeRoot.gameObject.SetActive(false);
            Pose();
            ShowLabel("");
        }

        protected override void OnFinished()
        {
            // Skipped (an operator jump past it): the safe still shows, open, with the next key in it.
            if (!Revealed)
            {
                if (!Real) HangPaintings();
                if (Real)
                {
                    Real.Hide();
                    Revealed = true;
                    if (safeRoot) safeRoot.gameObject.SetActive(true);
                }
            }
            ShowLabel("Renaissance Art\nSolved");
        }

        public override void OnBombMessage(Message m)
        {
            if (Logic == null || State != ExhibitState.Engaged || !Revealed) return;
            if (Protocol.TryParseDial(m, out var digit)) { Logic.SetDial(digit); return; }
            if (Protocol.TryParseSlot(m, out var slot)) { Logic.SetSlot(slot); return; }
            if (!Protocol.TryParseSafeTry(m, out var index, out var tried)) return;
            switch (Logic.Try(index, tried))
            {
                case SafeLogic.TryResult.Correct:
                    Bomb?.SafeResult(index, true);
                    Correct(safeRoot.position);
                    Debug.Log($"[Bomboo] Safe: slot {index + 1} correct ({tried})");
                    if (Logic.Solved)
                    {
                        _completeAt = Time.time + 1.6f;   // the door swings open first, the key is inside
                        WorldSound.Play(UiSound.Unlock, safeRoot.position);
                        ShowLabel("Renaissance Art\nThe safe is open!\nTake the key");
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

        /// <summary>Operator testing: "reveal" finds the safe, "touch" sets off the alarm.</summary>
        public override bool DebugPoke(string target)
        {
            if (Logic == null || State != ExhibitState.Engaged) return false;
            switch (target.ToLowerInvariant())
            {
                case "reveal": if (Revealed) return false; Reveal(); return true;
                case "touch": if (!Revealed) return false; Alarm(); return true;
            }
            return false;
        }

        protected override void Update()
        {
            base.Update();
            bool engaged = Logic != null && State == ExhibitState.Engaged && !Run.IsPaused;
            if (engaged && !Revealed)
            {
                if (Real && Real.Moved) Reveal();
                else if (Time.time >= _nextRadar) Radar();
            }
            if (engaged && Revealed && !Logic.Solved && Time.time >= _nextAlarm && Touched()) Alarm();
            if (_completeAt > 0 && Time.time >= _completeAt)
            {
                _completeAt = -1;
                Complete();
            }

            bool doorOpen = Logic != null && Logic.Solved || State == ExhibitState.Done;
            _doorAngle = Mathf.MoveTowards(_doorAngle, doorOpen ? 110f : 0f, Time.deltaTime * (doorOpen ? 90f : 400f));
            Pose();
            Show();
        }

        /// <summary>The radar: 1 (far, ≥4 m) to 9 (≤0.5 m) from the Explorer's head to the safe's painting.</summary>
        void Radar()
        {
            _nextRadar = Time.time + 0.25f;
            if (!Real || !Head) return;
            var d = Head.position - Real.HookPosition;
            d.y *= 0.5f;   // height matters less than where they stand
            int level = Mathf.Clamp(Mathf.RoundToInt(Mathf.Lerp(9, 1, Mathf.InverseLerp(0.5f, 4f, d.magnitude))), 1, 9);
            if (level == _near) return;
            _near = level;
            Bomb?.SafeNear(level);
        }

        void Reveal()
        {
            Revealed = true;
            if (safeRoot) safeRoot.gameObject.SetActive(true);
            Debug.Log("[Bomboo] Safe: found behind the painting");
            Bomb?.SetMode(BombMode.Safe);
            Bomb?.StartSafe(Logic.Combination.Length, Logic.EnteredDigits());
            Correct(safeRoot.position);
            ShowLabel("Renaissance Art\nThe safe is found!\nDon't touch it: the Defuser\nenters the code");
        }

        /// <summary>A fingertip or a hand on the safe's front.</summary>
        bool Touched()
        {
            if (!safeRoot || !safeRoot.gameObject.activeInHierarchy) return false;
            var half = touchSize / 2;
            // From 5 cm in front of the door to 35 cm into the safe, 3 cm wider all round: the hands are solid and
            // stop at the door, but the tracked fingertip and hand go on into the safe, so a thin box at the face
            // missed nearly every touch.
            bool Inside(Vector3 world)
            {
                var p = safeRoot.InverseTransformPoint(world) - touchCentre;
                return Mathf.Abs(p.x) < half.x + 0.03f && Mathf.Abs(p.y) < half.y + 0.03f && p.z > -0.05f && p.z < 0.35f;
            }
            foreach (var p in Pokers.Current) if (Inside(p.point)) return true;
            if (!_rig) _rig = FindAnyObjectByType<OVRCameraRig>();
            if (_rig)
            {
                foreach (var anchor in new[] { _rig.leftHandAnchor, _rig.rightHandAnchor })
                {
                    if (!anchor.gameObject.activeInHierarchy) continue;
                    // The hand's centre, and its fingertips about 9 cm ahead of it.
                    if (Inside(anchor.position) || Inside(anchor.position + anchor.forward * 0.09f)) return true;
                }
            }
            return false;
        }

        void Alarm()
        {
            _alarmUntil = Time.time + AlarmSeconds;
            _nextAlarm = Time.time + AlarmCooldown;
            Debug.Log("[Bomboo] Safe: touched! Alarm");
            Bomb?.SafeAlarm();
            WorldSound.Play(UiSound.Alarm, safeRoot.position, 0.9f);
            Penalty("safe: touched");
        }

        void Pose()
        {
            if (doorHinge) doorHinge.localRotation = Quaternion.Euler(0, _doorAngle, 0);   // out of the wall, towards the Explorer (hinged on the left)
        }

        void Show()
        {
            bool alarm = Time.time < _alarmUntil;
            bool flash = (Time.time * 6f) % 1f < 0.5f;
            if (strobe)
            {
                strobe.enabled = alarm && flash;
                strobe.intensity = 3f;
            }
            if (beacon) Shade.Tint(beacon, Red, alarm ? (flash ? 6f : 0.4f) : 0.15f);

            bool open = Logic != null && Logic.Solved || State == ExhibitState.Done;
            if (statusLed)
            {
                bool right = !open && !alarm && Revealed && Logic != null && Logic.LampGreen;
                var c = open || right ? Green : alarm || Time.time < _redUntil ? Red : Amber;
                float level = open ? 2.5f : alarm ? (flash ? 3f : 0.3f) : right ? 3f : Revealed && State == ExhibitState.Engaged ? 1.2f + 0.6f * Mathf.Sin(Time.time * 3f) : 0.6f;
                if (right && !_wasRight) WorldSound.Play(UiSound.Hover, safeRoot.position, 0.6f);   // a soft tick as it turns right
                _wasRight = right;
                Shade.Tint(statusLed, c, level);
            }
            if (!display) return;
            if (open) { display.text = "<color=#5CFF7A>OPEN</color>"; return; }
            if (alarm) { display.text = flash ? "<color=#FF3020>ALARM</color>" : ""; return; }
            if (Logic == null || !Revealed) { display.text = "<color=#FF9A30>- - - -</color>"; return; }
            var sb = new System.Text.StringBuilder();
            for (int i = 0; i < Logic.Combination.Length; i++)
            {
                if (i > 0) sb.Append(' ');
                if (i < Logic.Open.Length && Logic.Open[i]) sb.Append("<color=#5CFF7A>").Append(Logic.Combination[i]).Append("</color>");
                else if (i == Logic.Slot)
                    sb.Append(Logic.Dial < 0 ? (flash ? "<color=#FFB040>_</color>" : " ") :
                        Logic.LampGreen ? $"<color=#5CFF7A><u>{Logic.Dial}</u></color>" : $"<color=#FFB040>{Logic.Dial}</color>");
                else sb.Append("<color=#7A5020>_</color>");
            }
            display.text = Time.time < _redUntil ? "<color=#FF3020>ERROR</color>" : sb.ToString();
        }

        void ShowLabel(string s)
        {
            if (label) label.text = s;
        }
    }
}
