using System.Collections;
using System.Text;
using Bomboo.Core;
using Bomboo.Net;
using Bomboo.Player;
using UnityEngine;

namespace Bomboo.Museum
{
    /// <summary>
    /// Exhibit 4, the Trials of Maat (GAMEPLAY_PLAN §4.4). The Egypt wing is a tile bridge on free floor
    /// (placed by <see cref="MuseumLayout"/>), under a steel floor hatch until the key opens it: the origin is the
    /// start platform and the bridge runs along +z: 5 rows of paired tiles over a chasm, then the end platform.
    /// The trial begins when the Explorer stands on the start platform. The live row's question floats above it;
    /// the Defuser tilts between its two answers on the LCD, one per tile. The right answer's tile holds; the
    /// other gives way: a red flash, the tile crumbles, and the Explorer walks back to the start platform on a lit
    /// path to start again from row 1 with five new questions. Crossing row 5 ends it; the key floats ahead.
    /// Feet aren't tracked: standing on a tile means the head is over it for 0.25 s, and above 0.8 m (so a headset
    /// put down on a table never "steps").
    /// </summary>
    public sealed class MaatExhibit : ExhibitBase
    {
        public const float HalfWidth = 0.6f, Platform = 0.5f, TileX = 0.28f, TileWidth = 0.44f, MinPitch = 0.46f, MaxPitch = 0.72f;
        /// <summary>The safe stone strip at the start of every row: step sideways on it without risk.</summary>
        /// <summary>The safe band at the start of each row: a 10 cm stone strip with a 5 cm gap of pit on each side.</summary>
        public const float Strip = 0.2f, StripStone = 0.1f;

        [Header("Set-piece")]
        public QuestionBank bank;
        [Tooltip("Row-major: [2r] the left tile (−x), [2r+1] the right tile (+x), as the Explorer faces +z.")]
        public Transform[] tiles = new Transform[10];
        public Transform chasm, startPlate, endPlate, returnPath, pickMarker;
        public Transform[] railings = new Transform[3];
        public Transform endGate;                 // the obelisks past the end platform
        [Tooltip("The hatch's two steel plates (sized to the bridge by Configure; the Shutter slides them apart).")]
        public Transform hatchLeft, hatchRight;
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
        float _dwell, _rowAt = -1, _completeAt = -1, _crack = -1, _redUntil = -1;
        /// <summary>The trial's time limit, from stepping off the start platform's wait to the far side.</summary>
        public const float TrialSeconds = 120f;
        float _trialLeft = -1, _timeUpUntil = -1;
        int _dwellTile = -1, _cracked = -1;
        bool _pending = true;   // the live row's question hasn't gone to the console yet (at the start, after a cross or a fall)
        bool _begun;            // the Explorer has stood on the start platform (after the key, or after a fall)
        float _onStart;
        Vector3[] _home;

        // Multipliers over the sandstone texture: near white keeps it warm and light; crossed tiles turn gold.
        static readonly Color Sand = new Color(1f, 0.97f, 0.92f), Solid = new Color(1f, 0.86f, 0.45f),
            Crack = new Color(0.35f, 0.15f, 0.08f), Path = new Color(0.25f, 0.6f, 1f), Faint = new Color(1f, 0.95f, 0.6f);

        void Awake() { if (Pitch <= 0) Configure(0.55f); }

        Transform[] _strips;

        /// <summary>A stone strip across the bridge before each row (copies of the start platform's slab).</summary>
        void Strips(float zs)
        {
            if (!startPlate) return;
            if (_strips == null)
            {
                _strips = new Transform[MaatLogic.Rows];
                for (int r = 0; r < _strips.Length; r++)
                {
                    _strips[r] = Instantiate(startPlate.gameObject, startPlate.parent).transform;
                    _strips[r].name = $"Safe Strip {r + 1}";
                }
            }
            for (int r = 0; r < _strips.Length; r++)
            {
                Box(_strips[r], -HalfWidth, HalfWidth, 0f, 0.006f, zs + Pitch * r + (Strip - StripStone) / 2, zs + Pitch * r + (Strip + StripStone) / 2);
                _strips[r].gameObject.SetActive(!chasm || chasm.gameObject.activeSelf);   // only while the pit is open
            }
        }

        MeshFilter _floor;

        /// <summary>
        /// The real floor round the pit, drawn as depth only: the pit's walls show through its opening and nowhere
        /// else (without it, they showed through the real floor from a low or far angle).
        /// </summary>
        void FloorAround(float zs, float ze)
        {
            var mat = Bomboo.Player.RoomOccluders.Material;
            if (!mat) return;
            if (!_floor)
            {
                var go = new GameObject("Floor Round The Pit");
                go.transform.SetParent(transform, false);
                _floor = go.AddComponent<MeshFilter>();
                var r = go.AddComponent<MeshRenderer>();
                r.sharedMaterial = mat;
                r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                r.receiveShadows = false;
                _floor.sharedMesh = new Mesh { name = "PitFloor" };
            }
            const float y = -0.004f, far = 4f;
            float x0 = -HalfWidth, x1 = HalfWidth;
            var v = new[]
            {
                new Vector3(x0 - far, y, zs - far), new Vector3(x1 + far, y, zs - far), new Vector3(x1 + far, y, ze + far), new Vector3(x0 - far, y, ze + far),
                new Vector3(x0, y, zs), new Vector3(x1, y, zs), new Vector3(x1, y, ze), new Vector3(x0, y, ze),
            };
            // Four quads between the outer square (0-3) and the opening (4-7), facing up.
            var one = new[] { 0, 4, 1, 1, 4, 5,  1, 5, 2, 2, 5, 6,  2, 6, 3, 3, 6, 7,  3, 7, 0, 0, 7, 4 };
            var t = new int[one.Length * 2];   // both windings: it works whichever way the shader culls
            for (int i = 0; i < one.Length; i += 3)
            {
                t[i] = one[i]; t[i + 1] = one[i + 1]; t[i + 2] = one[i + 2];
                t[one.Length + i] = one[i]; t[one.Length + i + 1] = one[i + 2]; t[one.Length + i + 2] = one[i + 1];
            }
            var m = _floor.sharedMesh;
            m.Clear();
            m.vertices = v;
            m.triangles = t;
            m.RecalculateNormals();
            m.RecalculateBounds();
        }

        /// <summary>Lays the bridge out for a row pitch (MuseumLayout picks it from the room's free floor).</summary>
        public void Configure(float pitch)
        {
            Pitch = Mathf.Clamp(pitch, MinPitch, MaxPitch);
            float zs = ChasmStart, ze = ChasmEnd, tileLength = Mathf.Min(Pitch - Strip - 0.05f, 0.5f);   // a clear gap of pit between the tiles and the strips
            _home = new Vector3[tiles.Length];
            for (int i = 0; i < tiles.Length; i++)
            {
                if (!tiles[i]) continue;
                tiles[i].localPosition = _home[i] = new Vector3(i % 2 == 0 ? -TileX : TileX, -0.03f, zs + Pitch * (i / 2) + Strip + (Pitch - Strip) / 2);
                tiles[i].localRotation = Quaternion.identity;
                tiles[i].localScale = new Vector3(TileWidth, 0.1f, tileLength);
            }
            // The chasm is a pit mesh with a unit footprint (its depth is in the mesh): only x and z scale.
            if (chasm)
            {
                chasm.localPosition = new Vector3(0, -0.002f, (zs + ze) / 2);
                chasm.localRotation = Quaternion.identity;
                chasm.localScale = new Vector3(2 * HalfWidth, 1f, ze - zs);
                FloorAround(zs, ze);
                Strips(zs);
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
            // The lock: a steel box over the chasm and the end platform, in two halves meeting in the middle.
            HatchHalf(hatchLeft, -HalfWidth - 0.05f, 0f, zs, ze + Platform + 0.05f, -1);
            HatchHalf(hatchRight, 0f, HalfWidth + 0.05f, zs, ze + Platform + 0.05f, 1);
            var shutter = GetComponentInChildren<Shutter>(true);
            if (shutter) shutter.Rebase();
        }

        protected override void OnWake()
        {
            Logic = new MaatLogic(Run.Seed, (bank ? bank.Usable() : null) ?? QuestionBank.Defaults);
            _walk = Walk.Ready;
            _pending = true;
            _begun = false;
            _rowAt = _completeAt = _crack = -1;
            _trialLeft = _timeUpUntil = -1;
            _cracked = -1;
            ResetTiles();
            Debug.Log($"[Bomboo] Maat: pitch {Pitch:F2} m; row 1: \"{Logic.Live.Question.text}\" solid {(Logic.Live.SolidLeft ? "LEFT" : "RIGHT")}");
        }

        protected override void OnEnterWing()
        {
            Bomb?.SetMode(BombMode.Quiz);   // "WAITING VR" until the Explorer is on the start platform
            if (Logic.AllCrossed) { Bomb?.QuizCrossed(MaatLogic.Rows - 1); return; }
            if (_begun && !_pending) SendRow();
        }

        protected override void OnReset()
        {
            Logic = null;
            _rowAt = _completeAt = -1;
            _trialLeft = _timeUpUntil = -1;
            _begun = false;
            ResetTiles();
        }

        void SendRow()
        {
            var row = Logic.Live;
            _pending = false;
            Bomb?.ShowQuizRow(Logic.Current, row.Question.options, row.Left);
            if (_trialLeft > 0) Bomb?.QuizTime(Mathf.CeilToInt(_trialLeft));   // keeps the console's countdown in step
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
                if (_begun && !Logic.AllCrossed && _pending && _rowAt >= 0 && Time.time >= _rowAt) SendRow();
                if (_begun && !_falling && !Logic.AllCrossed && _trialLeft > 0)
                {
                    _trialLeft -= Time.deltaTime;
                    if (_trialLeft <= 0) TimeUp();
                }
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
                _dwell = 0;
                if (_begun) return;
                // On the start platform: the trial begins (or begins again after a fall) once they've stood there a moment.
                _onStart += Time.deltaTime;
                if (_onStart < 0.5f || p.z < -Platform / 2) return;
                _onStart = 0;
                _begun = true;
                if (_walk == Walk.Returning) { _walk = Walk.Ready; ResetTiles(); }
                _rowAt = Time.time;
                _trialLeft = TrialSeconds;
                Bomb?.QuizTime((int)TrialSeconds);
                Debug.Log($"[Bomboo] Maat: on the start platform; the trial begins ({TrialSeconds:F0} s)");
                return;
            }
            _onStart = 0;
            if (_walk == Walk.Returning || !_begun) return;
            if (p.z > ChasmEnd) return;
            int row = Mathf.Clamp((int)((p.z - ChasmStart) / Pitch), 0, MaatLogic.Rows - 1);
            if (row < Logic.Current || _pending) { _dwell = 0; return; }   // crossed rows hold; wait for the question
            if (p.z - ChasmStart - row * Pitch < Strip) { _dwell = 0; return; }   // on the row's safe strip: no step yet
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
                Correct(tiles[r * 2 + (left ? 0 : 1)] ? tiles[r * 2 + (left ? 0 : 1)].position : transform.position);
                _pending = true;
                _rowAt = Time.time + rowDelay;
                if (Logic.AllCrossed) Reached();
            }
            else if (result == MaatLogic.StepResult.Fell)
            {
                Bomb?.QuizFell(r);
                _trialLeft = -1;   // a fresh 2:00 from the start platform
                _pending = true;
                _begun = false;   // back to the start platform, then row 1 with new questions
                StartCoroutine(Fall(r * 2 + (left ? 0 : 1), walkBack, $"row {r + 1}, the {(left ? "LEFT" : "RIGHT")} tile cracked"));
            }
        }

        /// <summary>The 2 minutes ran out: back to the start platform, row 1 with new questions.</summary>
        void TimeUp()
        {
            int r = Logic.Current;
            Logic.TimeUp();
            Bomb?.QuizTimeUp(r);
            _trialLeft = -1;
            _pending = true;
            _begun = false;
            _timeUpUntil = Time.time + 3f;
            StartCoroutine(Fall(-1, true, "the 2 minutes ran out"));
        }

        void Reached()
        {
            _trialLeft = -1;
            Bomb?.QuizTime(0);
            Debug.Log("[Bomboo] Maat: every row crossed; Maat finds you true");
            _completeAt = Time.time + 1.2f;
        }

        IEnumerator Fall(int tile, bool walkBack, string why)
        {
            _falling = true;
            Debug.Log($"[Bomboo] Maat: fell ({why}); falls {Logic.Falls}; back to row 1 with new questions");
            if (tile >= 0) { _cracked = tile; _crack = Time.time; }
            WorldSound.Play(UiSound.Fall, tile >= 0 && tiles[tile] ? tiles[tile].position : transform.position);
            var fade = Head ? Head.GetComponent<ViewFade>() : null;
            _redUntil = Time.time + 2.5f;
            if (walkBack && fade) yield return fade.FadeOut(new Color(0.6f, 0f, 0f), 0.75f);
            yield return new WaitForSeconds(0.5f);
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

        /// <summary>Operator testing: "start" stands on the start platform, "L"/"R" steps on the live row's tile.</summary>
        public override bool DebugPoke(string target)
        {
            if (Logic == null || State != ExhibitState.Engaged || _falling) return false;
            var t = target.ToUpperInvariant();
            _walk = Walk.Ready;
            if (t == "START") { if (_begun) return false; _begun = true; ResetTiles(); _rowAt = Time.time; return true; }
            if (t != "L" && t != "R" || Logic.AllCrossed || _pending) return false;   // like a real step: only once the question is up
            StepOn(Logic.Current, t == "L", false);
            return true;
        }

        void Animate()
        {
            bool engaged = Logic != null && State == ExhibitState.Engaged;
            // The chasm only exists while this is the current exhibit (STRUCTURE_PLAN §7); the gate and Case 4 stay.
            bool open = State == ExhibitState.Engaged;
            if (chasm && chasm.gameObject.activeSelf != open)
            {
                chasm.gameObject.SetActive(open);
                foreach (var t in tiles) if (t) t.gameObject.SetActive(open);
                foreach (var t in railings) if (t) t.gameObject.SetActive(open);
                if (startPlate) startPlate.gameObject.SetActive(open);
                if (endPlate) endPlate.gameObject.SetActive(open);
                if (_strips != null) foreach (var t in _strips) if (t) t.gameObject.SetActive(open);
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

            // The Defuser's pick isn't shown in the headset: only their voice says which tile.
            if (pickMarker && pickMarker.gameObject.activeSelf) pickMarker.gameObject.SetActive(false);
            if (startPlate)
                Tint(startPlate.GetComponent<Renderer>(), engaged && !_begun ? Color.Lerp(Sand, Path, 0.5f + 0.5f * Mathf.Sin(Time.time * 4f)) : Sand);

            if (questionBoard)
            {
                bool show = engaged && _begun && !Logic.AllCrossed && !_pending;
                questionBoard.gameObject.SetActive(show || (engaged && Logic.AllCrossed));
                int row = Logic == null ? 0 : Mathf.Min(Logic.Current, MaatLogic.Rows - 1);
                var target = new Vector3(0, 1.95f, ChasmStart + Pitch * (row + 0.5f) + (Logic != null && Logic.AllCrossed ? Pitch : 0));
                questionBoard.localPosition = Vector3.Lerp(questionBoard.localPosition, target, Time.deltaTime * 3f);
                if (question)
                    question.text = !engaged ? "" : Logic.AllCrossed ? "Maat finds you true.\nTake the key!" :
                        show ? $"ROW {Logic.Current + 1} OF 5   {Clock()}\n{Wrap(Logic.Live.Question.text, 26)}" : "";
            }

            if (!label) return;
            if (State == ExhibitState.Done) label.text = "Egypt\nSolved";
            else if (!engaged) label.text = State == ExhibitState.Awake ? "Egypt\nThe Trials of Maat" : "";
            else if (Time.time < _timeUpUntil) label.text = "<color=#FF4030>TIME'S UP!</color>\nBack to the start:\nnew questions";
            else if (Time.time < _redUntil) label.text = "<color=#FF4030>YOU FELL!</color>\nBack to the start:\nnew questions";
            else if (_walk == Walk.Returning || !_begun) label.text = _walk == Walk.Returning
                ? "Walk back to the start\nplatform on the blue path"
                : "Stand on the glowing\nstart platform to begin";
            else if (Logic.AllCrossed) label.text = "Maat finds you true!";
            else label.text = $"{Clock()}\nRead the question aloud.\nStep on the tile\nthe Defuser names.";
        }

        /// <summary>The trial's countdown, amber, red in the last 20 s.</summary>
        string Clock()
        {
            if (_trialLeft < 0) return "";
            int t = Mathf.CeilToInt(_trialLeft);
            return $"<color={(t <= 20 ? "#FF4030" : "#FFC860")}>TIME {t / 60}:{t % 60:00}</color>";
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

        public const float HatchHeight = 0.06f;   // a steel floor plate over the pit, not a box

        /// <summary>
        /// Places one half of the steel box: the half itself (what the Shutter slides) at its footprint's centre,
        /// its Body sized to the footprint, a brass trim along its inner (seam) edge, and the icon on its front face.
        /// </summary>
        static void HatchHalf(Transform t, float x0, float x1, float z0, float z1, int side)
        {
            if (!t) return;
            float w = x1 - x0, l = z1 - z0;
            t.localPosition = new Vector3((x0 + x1) / 2f, 0, (z0 + z1) / 2f);
            t.localRotation = Quaternion.identity;
            t.localScale = Vector3.one;
            var body = t.Find("Body");
            if (body) { body.localPosition = new Vector3(0, HatchHeight / 2, 0); body.localScale = new Vector3(w, HatchHeight, l); }
            var trim = t.Find("Seam Trim");
            if (trim) { trim.localPosition = new Vector3(-side * (w / 2 - 0.008f), HatchHeight + 0.004f, 0); trim.localScale = new Vector3(0.016f, 0.008f, l); }
            var icon = t.Find("Icon");
            if (icon) { icon.localPosition = new Vector3(0, HatchHeight + 0.004f, 0); icon.localRotation = Quaternion.Euler(90f, 0, 0); icon.localScale = Vector3.one * 1.6f; }   // flat on top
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
