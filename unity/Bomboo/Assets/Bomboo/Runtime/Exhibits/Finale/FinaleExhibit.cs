using System.Collections;
using Bomboo.Core;
using Bomboo.Net;
using Oculus.Interaction;
using UnityEngine;

namespace Bomboo.Museum
{
    /// <summary>
    /// Exhibit 5, the Four-Key Cable Defusal (GAMEPLAY_PLAN §4.5), in the Main Hall. The bomb sits under a glass
    /// cover until the last key opens it; then a steel box on the wall beside each wing (at a random spot each run)
    /// springs open and lets down a black cable. Nothing on a cable says where it goes: when the Explorer grabs
    /// one, the console shows its wing's emblem and the socket it belongs in. The Explorer carries each cable to
    /// the bomb, trailing it from its box, and pushes it into a socket (I–IV): the right one takes it, a wrong one
    /// sparks, throws it out and costs −15 s. All 4 in: defused.
    /// </summary>
    public sealed class FinaleExhibit : ExhibitBase
    {
        [Header("Set-piece")]
        [Tooltip("The 4 wings' exhibits, in order (their cases hold the segments and cables).")]
        public ExhibitBase[] wings = new ExhibitBase[4];
        [Tooltip("Each wing's cable box (placed on the wall beside its wing each run); +z goes into the wall.")]
        public Transform[] anchors = new Transform[4];
        [Tooltip("Each box's door (swings down when the bomb's cover lifts).")]
        public Transform[] boxDoors = new Transform[4];
        [Tooltip("Where each cable leaves its box (the rope's fixed end).")]
        public Transform[] cableExits = new Transform[4];
        public HangingCable[] ropes = new HangingCable[4];
        public Grabbable[] cables = new Grabbable[4];
        public Transform[] sockets = new Transform[4];
        public Renderer[] socketLamps = new Renderer[4];
        [Tooltip("Every pool icon's plate under each socket: socket s, icon k at s * icons + k (one is shown per run).")]
        public GameObject[] socketIcons = new GameObject[0];
        string[] _hint = new string[4];
        int[] _icon = new int[4];
        public TMPro.TMP_Text label;
        public float plugReach = 0.08f;

        public override ExhibitId Id => ExhibitId.Finale;
        public DefusalLogic Logic { get; private set; }

        public static readonly Color[] SocketColours =
            { new Color(0.9f, 0.15f, 0.1f), new Color(0.15f, 0.35f, 1f), new Color(0.15f, 0.85f, 0.25f), new Color(1f, 0.8f, 0.1f) };
        static readonly Color Green = new Color(0.2f, 1f, 0.3f), Spark = new Color(1f, 1f, 0.9f);
        readonly float[] _spark = new float[4], _door = new float[4];
        readonly bool[] _grabbed = new bool[4];
        readonly int[] _coolSocket = { -1, -1, -1, -1 };
        float _completeAt = -1;
        readonly Coroutine[] _home = new Coroutine[4];
        readonly int[] _seat = { -1, -1, -1, -1 };   // the socket each plugged cable sits in

        void Awake()
        {
            for (int i = 0; i < cables.Length; i++)
            {
                if (!cables[i]) continue;
                cables[i].gameObject.SetActive(false);
                int cable = i;
                cables[i].WhenPointerEventRaised += e =>
                {
                    if (e.Type == PointerEventType.Select) { if (_home[cable] != null) { StopCoroutine(_home[cable]); _home[cable] = null; } Grabbed(cable); OnlyThis(cable); }
                    else if ((e.Type == PointerEventType.Unselect || e.Type == PointerEventType.Cancel) && cables[cable].SelectingPointsCount == 0) { Bomb?.CodeDrop(cable); LetGo(cable); OnlyThis(-1); }
                };
            }
        }

        protected override void OnWake()
        {
            Logic = new DefusalLogic(Run.Seed);
            _completeAt = -1;
            for (int i = 0; i < 4; i++) { Pool(i); _spark[i] = 0; _grabbed[i] = false; }
            PlaceBoxes();
            (_icon, _hint) = SocketRiddles.Pick(Run.Seed);
            int n = SocketRiddles.All.Length;
            for (int k = 0; k < socketIcons.Length; k++)
                if (socketIcons[k]) socketIcons[k].SetActive(k % n == _icon[k / n]);
            Debug.Log($"[Bomboo] Finale: socket icons {string.Join(" ", System.Array.ConvertAll(_icon, i => SocketRiddles.All[i].Name))}");
            Debug.Log($"[Bomboo] Finale: sockets {string.Join(" ", System.Array.ConvertAll(Logic.Sockets, DefusalLogic.Roman))}");
        }

        protected override void OnEnterWing()
        {
            Bomb?.SetMode(BombMode.Code);
            Bomb?.StartCode(0, DefusalLogic.Cables);
            for (int i = 0; i < DefusalLogic.Cables; i++)
            {
                if (!Logic.Released[i])
                {
                    Logic.Release(i);
                    Eject(i);
                }
                if (_grabbed[i]) Bomb?.CodeClue(i, Hint(i), Logic.Sockets[i]);
                if (Logic.Plugged[i]) Bomb?.CodeIn(i);
            }
            Debug.Log("[Bomboo] Finale: the glass cover lifts; the cable boxes open");
            StartCoroutine(ReportCables());
        }

        /// <summary>A check a moment after the wing opens: where each cable is (a cable from a past game shows up here).</summary>
        IEnumerator ReportCables()
        {
            yield return new WaitForSeconds(2f);
            for (int i = 0; i < cables.Length; i++)
            {
                if (!cables[i]) continue;
                var p = cables[i].transform.position;
                float near = float.MaxValue;
                foreach (var s in sockets) if (s) near = Mathf.Min(near, Vector3.Distance(p, s.position));
                Debug.Log($"[Bomboo] Finale: cable {i + 1} {(cables[i].gameObject.activeInHierarchy ? "out" : "hidden")} at {p:F2}, {near:F2} m from the nearest socket, {Vector3.Distance(p, HomePoint(i)):F2} m from its box");
            }
        }

        /// <summary>Each wing's cable box on its wall spot from the run's wall plan.</summary>
        void PlaceBoxes()
        {
            var layout = GetComponentInParent<MuseumLayout>(true);
            var plan = layout ? layout.Plan(Run.Seed, 6) : null;
            for (int i = 0; i < anchors.Length; i++)
            {
                if (!anchors[i]) continue;
                if (layout) { anchors[i].SetParent(layout.OnWalls, true); anchors[i].localScale = Vector3.one; }   // on the real wall
                bool has = plan != null && plan.Cables[i].Valid;
                if (has) anchors[i].SetPositionAndRotation(plan.Cables[i].Pos + Vector3.up * plan.CableHeight[i], plan.Cables[i].Rot);
                else if (wings.Length > i && wings[i])   // no wall to use: beside the wing, on the floor side
                    anchors[i].SetPositionAndRotation(wings[i].transform.position + wings[i].transform.right * 1.1f + Vector3.up * 0.9f, wings[i].transform.rotation);
                anchors[i].gameObject.SetActive(true);
                _door[i] = 0;
                if (ropes.Length > i && ropes[i])
                {
                    // The most it reels out: enough to run down to the floor, across it and up to the bomb, with slack.
                    var to = sockets.Length > 0 && sockets[0] ? sockets[0].position : anchors[i].position + anchors[i].forward * -2f;
                    var flat = to - anchors[i].position; flat.y = 0;
                    float floorY = Player.RoomSpace.Current != null ? Player.RoomSpace.Current.FloorY : 0f;
                    ropes[i].length = (anchors[i].position.y - floorY) + flat.magnitude * 1.2f + (to.y - floorY) + 0.8f;
                }
            }
        }

        protected override void OnReset()
        {
            Logic = null;
            _completeAt = -1;
            for (int i = 0; i < 4; i++) { Pool(i); _door[i] = 0; _grabbed[i] = false; if (anchors[i]) anchors[i].gameObject.SetActive(false); }
        }

        /// <summary>One cable in the hands at a time: while <paramref name="held"/> is held, no other can be grabbed (−1: all free again).</summary>
        void OnlyThis(int held)
        {
            for (int j = 0; j < cables.Length; j++)
            {
                if (j == held || !cables[j]) continue;
                bool free = held < 0 && Logic != null && Logic.Released[j] && !Logic.Plugged[j] && _seat[j] < 0;
                SetGrabbable(j, free);
            }
        }

        /// <summary>The riddle about the icon on the socket this cable goes in.</summary>
        string Hint(int cable) => _hint[Logic.Sockets[cable]];


        /// <summary>The Explorer picked up a cable: the console shows its hint.</summary>
        void Grabbed(int cable)
        {
            if (Logic == null || State != ExhibitState.Engaged || !Logic.Released[cable] || Logic.Plugged[cable]) return;
            _grabbed[cable] = true;
            Debug.Log($"[Bomboo] Finale: cable {cable + 1} grabbed; hint \"{Hint(cable)}\" -> {SocketRiddles.All[_icon[Logic.Sockets[cable]]].Name}");
            Bomb?.CodeOk(cable, Hint(cable), Logic.Sockets[cable]);
        }

        // ---------- Cables ----------

        /// <summary>The plug's place inside its box: standing pin-down in the middle, the cable reeled in above it.</summary>
        Vector3 HomePoint(int i)
        {
            var a = anchors[i];
            return a ? a.TransformPoint(new Vector3(0, -0.03f, -0.055f)) : transform.position + Vector3.up;
        }

        Quaternion HomeRotation(int i) => anchors[i] ? anchors[i].rotation : Quaternion.identity;

        void Eject(int i)
        {
            var c = cables[i];
            if (!c) return;
            _seat[i] = -1;
            c.transform.SetPositionAndRotation(HomePoint(i), HomeRotation(i));   // inside its box, pin down
            var rb = c.GetComponent<Rigidbody>();   // a cable plugged last game: its body still thinks it's in the socket
            if (rb)
            {
                if (!rb.isKinematic) { rb.linearVelocity = Vector3.zero; rb.angularVelocity = Vector3.zero; }
                rb.position = c.transform.position;
                rb.rotation = c.transform.rotation;
                rb.interpolation = RigidbodyInterpolation.Interpolate;
            }
            Physics.SyncTransforms();
            SetGrabbable(i, true);
            c.gameObject.SetActive(true);
            if (ropes.Length > i && ropes[i]) { ropes[i].gameObject.SetActive(true); ropes[i].ResetRope(); }
        }

        /// <summary>Let go without plugging it in: it glides back into its box and the cable reels in after it.</summary>
        void LetGo(int i)
        {
            if (Logic == null || !Logic.Released[i] || Logic.Plugged[i] || !cables[i] || !cables[i].gameObject.activeInHierarchy) return;
            if (_home[i] != null) StopCoroutine(_home[i]);
            _home[i] = StartCoroutine(GoHome(i));
        }

        IEnumerator GoHome(int i)
        {
            yield return new WaitForSeconds(0.35f);   // a moment, in case it's being passed to the other hand
            if (cables[i].SelectingPointsCount > 0 || Logic == null || Logic.Plugged[i]) { _home[i] = null; yield break; }
            var t = cables[i].transform;
            Vector3 p0 = t.position, p1 = HomePoint(i);
            Quaternion r0 = t.rotation, r1 = HomeRotation(i);
            // In front of the box first, then into it.
            var front = anchors[i] ? p1 - anchors[i].forward * 0.25f : p1;
            float seconds = Mathf.Clamp(Vector3.Distance(p0, p1) * 0.35f, 0.4f, 1.4f);
            for (float k = 0; k < 1; k += Time.deltaTime / seconds)
            {
                float e = k * k * (3 - 2 * k);
                var a = Vector3.Lerp(p0, front, e);
                var b = Vector3.Lerp(front, p1, e);
                t.SetPositionAndRotation(Vector3.Lerp(a, b, e), Quaternion.Slerp(r0, r1, e));
                yield return null;
            }
            t.SetPositionAndRotation(p1, r1);
            _home[i] = null;
        }

        void Pool(int i)
        {
            _seat[i] = -1;
            if (_home[i] != null) { StopCoroutine(_home[i]); _home[i] = null; }
            _coolSocket[i] = -1;
            if (cables[i]) cables[i].gameObject.SetActive(false);
            if (ropes.Length > i && ropes[i]) ropes[i].gameObject.SetActive(false);
        }

        void SetGrabbable(int i, bool on)
        {
            if (!cables[i]) return;
            foreach (var g in cables[i].GetComponents<GrabInteractable>()) g.enabled = on;
            foreach (var g in cables[i].GetComponents<Oculus.Interaction.HandGrab.HandGrabInteractable>()) g.enabled = on;
        }

        void WatchSockets()
        {
            for (int i = 0; i < DefusalLogic.Cables; i++)
            {
                if (!Logic.Released[i] || Logic.Plugged[i] || !cables[i] || !cables[i].gameObject.activeSelf) continue;
                var p = cables[i].transform.position;
                if (_coolSocket[i] >= 0)
                {
                    if (Vector3.Distance(p, sockets[_coolSocket[i]].position) > plugReach * 2.5f) _coolSocket[i] = -1;
                    continue;
                }
                for (int s = 0; s < sockets.Length; s++)
                    if (sockets[s] && Vector3.Distance(p, sockets[s].position) < plugReach) { TryPlug(i, s); break; }
            }
        }

        void TryPlug(int cable, int socket)
        {
            switch (Logic.Plug(cable, socket))
            {
                case DefusalLogic.PlugResult.In:
                case DefusalLogic.PlugResult.Defused:
                    Debug.Log($"[Bomboo] Finale: cable {cable + 1} in socket {DefusalLogic.Roman(socket)} ({Logic.PluggedCount}/4)");
                    Bomb?.CodeIn(cable);
                    Correct(sockets[socket].position);
                    StartCoroutine(Snap(cable, socket));
                    if (Logic.Defused) { Debug.Log("[Bomboo] Finale: all 4 cables in: DEFUSED"); _completeAt = Time.time + 1.5f; }
                    break;
                case DefusalLogic.PlugResult.Wrong:
                    Debug.Log($"[Bomboo] Finale: cable {cable + 1} in the wrong socket {DefusalLogic.Roman(socket)}: sparks");
                    Penalty("finale: wrong socket");
                    _spark[socket] = 0.6f;
                    _coolSocket[cable] = socket;
                    StartCoroutine(PopOut(cable, socket));
                    break;
            }
        }

        IEnumerator Snap(int cable, int socket)
        {
            if (_home[cable] != null) { StopCoroutine(_home[cable]); _home[cable] = null; }
            _seat[cable] = socket;
            SetGrabbable(cable, false);   // ends the grab
            var rb = cables[cable].GetComponent<Rigidbody>();
            if (rb) { rb.interpolation = RigidbodyInterpolation.None; rb.isKinematic = true; }
            Seat(cable);
            yield return null;
            Seat(cable);
            Debug.Log($"[Bomboo] Finale: cable {cable + 1} seated in socket {DefusalLogic.Roman(socket)} at {cables[cable].transform.position:F3}");
        }

        /// <summary>Pushed home: the pin down in the socket, the plug's body sitting in the brass collar.</summary>
        void Seat(int cable)
        {
            int socket = _seat[cable];
            if (socket < 0 || !cables[cable] || !sockets[socket]) return;
            var pose = (sockets[socket].position - sockets[socket].up * 0.01f, sockets[socket].rotation);
            var t = cables[cable].transform;
            if ((t.position - pose.Item1).sqrMagnitude > 1e-8f || Quaternion.Angle(t.rotation, pose.Item2) > 0.01f)
                t.SetPositionAndRotation(pose.Item1, pose.Item2);
        }

        /// <summary>A plugged cable stays in its socket whatever else touches it (a late grab update, physics).</summary>
        void LateUpdate()
        {
            if (Logic == null) return;
            for (int i = 0; i < DefusalLogic.Cables; i++)
                if (Logic.Plugged[i] && _seat[i] >= 0) Seat(i);
        }

        /// <summary>
        /// A wrong socket: in the hand, the cable just sparks and stays held (it can't count again until pulled away from
        /// that socket). Switching its grab off to end the grab left the hand stuck holding nothing, so the cable couldn't
        /// be grabbed again until another one was. Dropped there, it pops out and goes home.
        /// </summary>
        IEnumerator PopOut(int cable, int socket)
        {
            yield return null;
            if (!cables[cable] || cables[cable].SelectingPointsCount > 0) yield break;
            var s = sockets[socket];
            cables[cable].transform.position = s.position + (s.parent ? -s.parent.forward : Vector3.back) * 0.3f + Vector3.up * 0.1f;
            LetGo(cable);
        }

        /// <summary>Operator testing: "G2" grabs cable 2 (its hint shows); "P23" pushes cable 2 into socket III (the cable must be out).</summary>
        public override bool DebugPoke(string target)
        {
            if (Logic == null || State != ExhibitState.Engaged) return false;
            if (target.Length == 2 && char.ToUpperInvariant(target[0]) == 'G')
            {
                int g = target[1] - '1';
                if (g < 0 || g > 3 || !Logic.Released[g] || Logic.Plugged[g]) return false;
                Grabbed(g);
                return true;
            }
            if (target.Length != 3 || char.ToUpperInvariant(target[0]) != 'P') return false;
            int cable = target[1] - '1', socket = target[2] - '1';
            if (cable < 0 || cable > 3 || socket < 0 || socket > 3 || !Logic.Released[cable] || Logic.Plugged[cable]) return false;
            TryPlug(cable, socket);
            return true;
        }

        // ---------- Every frame ----------

        protected override void Update()
        {
            base.Update();
            if (Logic != null && State == ExhibitState.Engaged && !Run.IsPaused && _completeAt < 0) WatchSockets();
            if (_completeAt > 0 && Time.time >= _completeAt)
            {
                _completeAt = -1;
                Complete();
            }
            Animate();
        }

        void Animate()
        {
            // The boxes' doors swing down once the cover is off.
            bool open = State == ExhibitState.Engaged || State == ExhibitState.Done;
            for (int i = 0; i < boxDoors.Length; i++)
            {
                if (!boxDoors[i]) continue;
                _door[i] = Mathf.MoveTowards(_door[i], open ? 1f : 0f, Time.deltaTime * 2f);
                boxDoors[i].localRotation = Quaternion.Euler(-150f * _door[i] * _door[i] * (3 - 2 * _door[i]), 0, 0);
            }

            for (int s = 0; s < socketLamps.Length; s++)
            {
                if (!socketLamps[s]) continue;
                _spark[s] = Mathf.Max(0, _spark[s] - Time.deltaTime);
                bool taken = false;
                if (Logic != null) for (int c = 0; c < 4; c++) taken |= Logic.Plugged[c] && Logic.Sockets[c] == s;
                var col = _spark[s] > 0 ? (Time.time % 0.1f < 0.05f ? Spark : SocketColours[s]) : taken ? Green : SocketColours[s] * 0.6f;
                Tint(socketLamps[s], col);
            }
            if (!label) return;
            if (State == ExhibitState.Done) label.text = "DEFUSED";
            else if (Logic == null || State != ExhibitState.Engaged) label.text = State == ExhibitState.Awake ? "Main Hall\nThe last key opens the bomb" : "";
            else if (Logic.Defused) label.text = "All cables in!";
            else label.text = $"Bring the 4 cables from the walls.\nGrab one: the Defuser sees where it goes.\ncables in {Logic.PluggedCount}/4";
        }

        static void Tint(Renderer r, Color c) => Shade.Tint(r, c);
    }
}
