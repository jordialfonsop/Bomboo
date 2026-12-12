using System.Collections;
using System.Text;
using Bomboo.Core;
using Bomboo.Net;
using Bomboo.Player;
using UnityEngine;

namespace Bomboo.Museum
{
    /// <summary>
    /// Exhibit 4, the Trials of Maat (GAMEPLAY_PLAN §4.4), greybox. The Egypt wing is a tile bridge on free floor
    /// (placed by <see cref="MuseumLayout"/>): the origin is the start platform, where the Explorer stands, and the
    /// bridge runs along +z: 5 rows of paired tiles over a chasm patch on the real floor, then the end platform with
    /// Case 4. The live row's question floats above it; the Defuser browses its options on the LCD, each linked to
    /// a side. The right option's side holds. The other drops the Explorer: fade to black, a lit path over the chasm,
    /// the walk back to the start (STRUCTURE_PLAN §5.2), and a new question for that row. Crossed rows stay solid.
    /// Feet aren't tracked: standing on a tile means the head is over it for 0.25 s, and above 0.8 m (so a headset
    /// put down on a table never "steps").
    /// </summary>
    public sealed class MaatExhibit : ExhibitBase
    {
        public const float HalfWidth = 0.6f, Platform = 0.5f, TileX = 0.28f, TileWidth = 0.44f, MinPitch = 0.4f, MaxPitch = 0.65f;

        [Header("Set-piece")]
        public QuestionBank bank;
        [Tooltip("Row-major: [2r] the left tile (−x), [2r+1] the right tile (+x), as the Explorer faces +z.")]
        public Transform[] tiles = new Transform[10];
        public Transform chasm, startPlate, endPlate, returnPath, pickMarker;
        public Transform[] railings = new Transform[3];
        public Transform endGate;                 // the pylon past the end platform, with Case 4 in front
        public Transform questionBoard;
        public TMPro.TMP_Text question;
        public TMPro.TMP_Text label;
        [SerializeField] float dwellSeconds = 0.25f, minHeadHeight = 0.8f, rowDelay = 1.5f;

        public override ExhibitId Id => ExhibitId.MaatBridge;
        public MaatLogic Logic { get; private set; }
        public float Pitch { get; private set; }
        public float ChasmStart => Platform / 2f;
        public float ChasmEnd => ChasmStart + 5 * Pitch;
        /// <summary>The whole bridge, start platform to end platform, along +z.</summary>
        public static float Length(float pitch) => 2 * Platform + 5 * pitch;
        public static float PitchFor(float available) => Mathf.Clamp((available - 2 * Platform - 0.2f) / 5f, MinPitch, MaxPitch);

        enum Walk { Ready, Returning }
        Walk _walk;
        bool _falling;
        float _dwell, _rowAt = -1, _completeAt = -1, _crack = -1;
        int _dwellTile = -1, _cracked = -1;
        bool _pending = true;   // the live row's question hasn't gone to the console yet (at the start, after a cross or a fall)
        Vector3[] _home;

        // Multipliers over the sandstone texture: near white keeps it warm and light; crossed tiles turn gold.
        static readonly Color Sand = new Color(1f, 0.97f, 0.92f), Solid = new Color(1f, 0.86f, 0.45f),
            Crack = new Color(0.35f, 0.15f, 0.08f), Path = new Color(0.25f, 0.6f, 1f), Faint = new Color(1f, 0.95f, 0.6f);

        void Awake() { if (Pitch <= 0) Configure(0.55f); }

        /// <summary>Lays the bridge out for a row pitch (MuseumLayout picks it from the room's free floor).</summary>
        public void Configure(float pitch)
        {
            Pitch = Mathf.Clamp(pitch, MinPitch, MaxPitch);
            float zs = ChasmStart, ze = ChasmEnd, tileLength = Mathf.Min(Pitch - 0.08f, 0.55f);
            _home = new Vector3[tiles.Length];
            for (int i = 0; i < tiles.Length; i++)
            {
                if (!tiles[i]) continue;
                tiles[i].localPosition = _home[i] = new Vector3(i % 2 == 0 ? -TileX : TileX, -0.03f, zs + Pitch * (i / 2 + 0.5f));
                tiles[i].localRotation = Quaternion.identity;
                tiles[i].localScale = new Vector3(TileWidth, 0.1f, tileLength);
            }
            // The chasm is a pit mesh with a unit footprint (its depth is in the mesh): only x and z scale.
            if (chasm)
            {
                chasm.localPosition = new Vector3(0, -0.002f, (zs + ze) / 2);
                chasm.localRotation = Quaternion.identity;
                chasm.localScale = new Vector3(2 * HalfWidth, 1f, ze - zs);
            }
            Box(startPlate, -HalfWidth, HalfWidth, 0f, 0.006f, -Platform / 2 + 0.02f, zs - 0.02f);
            Box(endPlate, -HalfWidth, HalfWidth, 0f, 0.006f, ze + 0.02f, ze + Platform - 0.02f);
            Box(returnPath, -0.3f, 0.3f, -0.02f, 0.03f, zs, ze);
            // The end platform is fenced on three sides: it's only reachable over the bridge.
            if (railings.Length > 2)
            {
                // Built to length (the platform's size doesn't change): only moved with the pitch.
                Move(railings[0], -HalfWidth, ze + Platform / 2);
                Move(railings[1], HalfWidth, ze + Platform / 2);
                Move(railings[2], 0, ze + Platform);
            }
            if (endGate) endGate.localPosition = new Vector3(0, 0, ze + Platform / 2);
            if (returnPath) returnPath.gameObject.SetActive(false);
        }

        protected override void OnWake()
        {
            Logic = new MaatLogic(Run.Seed, (bank ? bank.Usable() : null) ?? QuestionBank.Defaults);
            _walk = Walk.Ready;
            _pending = true;
            _rowAt = _completeAt = _crack = -1;
            _cracked = -1;
            ResetTiles();
            Debug.Log($"[Bomboo] Maat: pitch {Pitch:F2} m; row 1: \"{Logic.Live.Question.text}\" solid {(Logic.Live.SolidLeft ? "LEFT" : "RIGHT")}");
        }

        protected override void OnEnterWing()
        {
            Bomb?.SetMode(BombMode.Quiz);
            if (Logic.AllCrossed) { Bomb?.QuizCrossed(MaatLogic.Rows - 1); return; }
            if (_rowAt < 0) _rowAt = Time.time;   // the first row shows now; after a cross or a fall it waits
            if (!_pending) SendRow();
        }

        protected override void OnReset()
        {
            Logic = null;
            _rowAt = _completeAt = -1;
            ResetTiles();
        }

        void SendRow()
        {
            var row = Logic.Live;
            _pending = false;
            Bomb?.ShowQuizRow(Logic.Current, row.Question.options, row.Left);
            Debug.Log($"[Bomboo] Maat: row {Logic.Current + 1} live: \"{row.Question.text}\" ({string.Join(" / ", row.Question.options)}), solid {(row.SolidLeft ? "LEFT" : "RIGHT")}");
        }

        public override void OnBombMessage(Message m)
        {
            if (Logic == null || State != ExhibitState.Engaged || !Protocol.TryParseQuizPick(m, out var option)) return;
            if (_pending || !Logic.Pick(option)) return;
            Debug.Log($"[Bomboo] Maat: the Defuser picked {Logic.Live.Question.options[option]} → {(Logic.Live.Left[option] ? "LEFT" : "RIGHT")}");
        }

        protected override void Update()
        {
            base.Update();
            if (Logic != null && State == ExhibitState.Engaged && !Run.IsPaused)
            {
                if (!Logic.AllCrossed && _pending && _rowAt >= 0 && Time.time >= _rowAt) SendRow();
                if (!_falling) Watch();
            }
            if (_completeAt > 0 && Time.time >= _completeAt)
            {
                _completeAt = -1;
                Complete();
            }
            Animate();
        }

        /// <summary>Where the Explorer's head is over the bridge.</summary>
        void Watch()
        {
            var head = Head;
            if (!head) return;
            var p = transform.InverseTransformPoint(head.position);
            bool inStrip = Mathf.Abs(p.x) < HalfWidth && p.y > minHeadHeight;
            if (!inStrip) { _dwell = 0; return; }
            if (p.z < ChasmStart)
            {
                if (_walk == Walk.Returning) { _walk = Walk.Ready; ResetTiles(); Debug.Log("[Bomboo] Maat: back on the start platform"); }
                _dwell = 0;
                return;
            }
            if (_walk == Walk.Returning) return;
            if (p.z > ChasmEnd)
            {
                if (Logic.AllCrossed && _completeAt < 0) Reached();
                return;
            }
            int row = Mathf.Clamp((int)((p.z - ChasmStart) / Pitch), 0, MaatLogic.Rows - 1);
            if (row < Logic.Current || _pending) { _dwell = 0; return; }   // crossed rows hold; wait for the question
            int tile;
            if (Mathf.Abs(p.x) > TileX + 0.3f) tile = -2;                                     // off the side, into the chasm
            else if (Mathf.Abs(p.x) < 0.08f) { _dwell = 0; return; }                         // between the two tiles: undecided
            else tile = row * 2 + (p.x < 0 ? 0 : 1);
            if (tile != _dwellTile) { _dwellTile = tile; _dwell = 0; }
            _dwell += Time.deltaTime;
            if (_dwell < dwellSeconds) return;
            _dwell = 0;
            if (tile == -2) StartCoroutine(Fall(-1, true, "stepped off the side"));
            else StepOn(row, tile % 2 == 0, true);
        }

        void StepOn(int row, bool left, bool walkBack)
        {
            int r = Logic.Current;
            var result = Logic.Step(row, left);
            if (result == MaatLogic.StepResult.Crossed)
            {
                Debug.Log($"[Bomboo] Maat: row {r + 1} crossed ({(left ? "LEFT" : "RIGHT")})");
                Bomb?.QuizCrossed(r);
                Correct(transform.position);
                _pending = true;
                _rowAt = Time.time + rowDelay;
                if (Logic.AllCrossed) Debug.Log("[Bomboo] Maat: every row crossed; on to the far platform");
            }
            else if (result == MaatLogic.StepResult.Fell)
            {
                Bomb?.QuizFell(r);
                _pending = true;
                _rowAt = Time.time + rowDelay;
                StartCoroutine(Fall(r * 2 + (left ? 0 : 1), walkBack, $"row {r + 1}, the {(left ? "LEFT" : "RIGHT")} tile cracked"));
            }
        }

        void Reached()
        {
            Debug.Log("[Bomboo] Maat: the far platform; Case 4 opens");
            _completeAt = Time.time + 1.5f;
        }

        IEnumerator Fall(int tile, bool walkBack, string why)
        {
            _falling = true;
            Debug.Log($"[Bomboo] Maat: fell ({why}); falls {Logic.Falls}" + (walkBack ? "; walk back on the lit path" : ""));
            if (tile >= 0) { _cracked = tile; _crack = Time.time; }
            var fade = Head ? Head.GetComponent<ViewFade>() : null;
            if (walkBack && fade) yield return fade.FadeOut();
            yield return new WaitForSeconds(0.3f);
            if (walkBack)
            {
                _walk = Walk.Returning;
                if (returnPath) returnPath.gameObject.SetActive(true);
                if (fade) yield return fade.FadeIn();
            }
            else ResetTiles();
            _falling = false;
        }

        void ResetTiles()
        {
            _cracked = -1;
            _crack = -1;
            if (_home != null)
                for (int i = 0; i < tiles.Length; i++)
                    if (tiles[i]) tiles[i].localPosition = _home[i];
            if (returnPath) returnPath.gameObject.SetActive(false);
        }

        /// <summary>Operator testing: "L"/"R" steps on the live row's tile, "end" reaches the far platform.</summary>
        public override bool DebugPoke(string target)
        {
            if (Logic == null || State != ExhibitState.Engaged || _falling) return false;
            var t = target.ToUpperInvariant();
            _walk = Walk.Ready;
            if (t == "END") { if (!Logic.AllCrossed) return false; Reached(); return true; }
            if (t != "L" && t != "R" || Logic.AllCrossed || _pending) return false;   // like a real step: only once the question is up
            StepOn(Logic.Current, t == "L", false);
            return true;
        }

        void Animate()
        {
            bool engaged = Logic != null && State == ExhibitState.Engaged;
            // The chasm only exists while this is the current exhibit (STRUCTURE_PLAN §7); the gate and Case 4 stay.
            bool open = State == ExhibitState.Awake || State == ExhibitState.Engaged;
            if (chasm && chasm.gameObject.activeSelf != open)
            {
                chasm.gameObject.SetActive(open);
                foreach (var t in tiles) if (t) t.gameObject.SetActive(open);
                foreach (var t in railings) if (t) t.gameObject.SetActive(open);
                if (startPlate) startPlate.gameObject.SetActive(open);
                if (endPlate) endPlate.gameObject.SetActive(open);
            }
            for (int i = 0; i < tiles.Length; i++)
            {
                if (!tiles[i]) continue;
                int row = i / 2;
                bool crossed = Logic != null && row < Logic.Current && (i % 2 == 0) == Logic.SolidLeftOf(row);
                var c = crossed ? Solid : Sand;
                if (i == _cracked && _crack >= 0)
                {
                    float t = Time.time - _crack;
                    c = Crack;
                    if (_home != null) tiles[i].localPosition = _home[i] + Vector3.down * (t < 0.15f ? 0f : 12f * (t - 0.15f) * (t - 0.15f));
                }
                Tint(tiles[i].GetComponent<Renderer>(), c);
            }

            // A faint marker on the tile the Defuser's pick points to, so a mis-heard "left" shows.
            if (pickMarker)
            {
                bool show = engaged && !Logic.AllCrossed && Logic.Picked >= 0 && !_pending;
                pickMarker.gameObject.SetActive(show);
                if (show && _home != null)
                {
                    int tile = Logic.Current * 2 + (Logic.Live.Left[Logic.Picked] ? 0 : 1);
                    pickMarker.localPosition = _home[tile] + new Vector3(0, 0.06f, 0);
                    Tint(pickMarker.GetComponent<Renderer>(), Faint * (0.5f + 0.2f * Mathf.Sin(Time.time * 4f)));
                }
            }

            if (questionBoard)
            {
                bool show = engaged && !Logic.AllCrossed && !_pending;
                questionBoard.gameObject.SetActive(show || (engaged && Logic.AllCrossed));
                int row = Logic == null ? 0 : Mathf.Min(Logic.Current, MaatLogic.Rows - 1);
                var target = new Vector3(0, 1.95f, ChasmStart + Pitch * (row + 0.5f) + (Logic != null && Logic.AllCrossed ? Pitch : 0));
                questionBoard.localPosition = Vector3.Lerp(questionBoard.localPosition, target, Time.deltaTime * 3f);
                if (question)
                    question.text = !engaged ? "" : Logic.AllCrossed ? "Maat finds you true.\nTo the far platform!" :
                        show ? $"ROW {Logic.Current + 1} OF 5\n{Wrap(Logic.Live.Question.text, 26)}" : "";
            }

            if (!label) return;
            if (State == ExhibitState.Done) label.text = "Egypt\nSolved";
            else if (!engaged) label.text = State == ExhibitState.Awake ? "Egypt\nThe Trials of Maat" : "";
            else if (_walk == Walk.Returning) label.text = "You fell!\nWalk back to the start\non the blue path";
            else if (Logic.AllCrossed) label.text = "Step onto the far platform";
            else label.text = "Read the question aloud.\nStep on the tile\nthe Defuser names.";
        }

        /// <summary>Breaks a question into lines for the floating board (kept short and centred).</summary>
        public static string Wrap(string text, int width)
        {
            var sb = new StringBuilder();
            int col = 0;
            foreach (var word in text.Split(' '))
            {
                if (col > 0 && col + 1 + word.Length > width) { sb.Append('\n'); col = 0; }
                else if (col > 0) { sb.Append(' '); col++; }
                sb.Append(word);
                col += word.Length;
            }
            return sb.ToString();
        }

        static void Move(Transform t, float x, float z)
        {
            if (t) t.localPosition = new Vector3(x, 0, z);
        }

        static void Box(Transform t, float x0, float x1, float y0, float y1, float z0, float z1)
        {
            if (!t) return;
            t.localPosition = new Vector3((x0 + x1) / 2f, (y0 + y1) / 2f, (z0 + z1) / 2f);
            t.localRotation = Quaternion.identity;
            t.localScale = new Vector3(Mathf.Max(0.01f, x1 - x0), Mathf.Max(0.001f, y1 - y0), Mathf.Max(0.01f, z1 - z0));
        }

        static void Tint(Renderer r, Color c) => Shade.Tint(r, c);
    }
}
