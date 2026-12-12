using System.Collections;
using Bomboo.Core;
using Bomboo.Net;
using Oculus.Interaction;
using UnityEngine;

namespace Bomboo.Museum
{
    /// <summary>
    /// Exhibit 5, the Four-Key Cable Defusal (GAMEPLAY_PLAN §4.5), in the Main Hall. Each wing's display case opens
    /// once its exhibit is solved and its cable (with the wing's emblem) comes out. When the Explorer grabs a cable,
    /// the console shows its hint (emblem → socket). The Explorer carries each cable to the bomb and pushes it into
    /// a socket (I–IV): the right one takes it, a wrong one sparks, throws it out and costs −15 s. All 4 in: defused.
    /// </summary>
    public sealed class FinaleExhibit : ExhibitBase
    {
        [Header("Set-piece")]
        [Tooltip("The 4 wings' exhibits, in order (their cases hold the segments and cables).")]
        public ExhibitBase[] wings = new ExhibitBase[4];
        public Transform[] cases = new Transform[4];
        public TMPro.TMP_Text[] plaques = new TMPro.TMP_Text[4];
        public Grabbable[] cables = new Grabbable[4];
        public Transform[] sockets = new Transform[4];
        public Renderer[] socketLamps = new Renderer[4];
        public TMPro.TMP_Text label;
        public float plugReach = 0.08f;

        public override ExhibitId Id => ExhibitId.Finale;
        public DefusalLogic Logic { get; private set; }

        public static readonly Color[] SocketColours =
            { new Color(0.9f, 0.15f, 0.1f), new Color(0.15f, 0.35f, 1f), new Color(0.15f, 0.85f, 0.25f), new Color(1f, 0.8f, 0.1f) };
        static readonly Color Green = new Color(0.2f, 1f, 0.3f), Spark = new Color(1f, 1f, 0.9f);
        DefusalLogic _plaqueLogic;   // from the run's seed, so the plaques show before the finale wakes
        int _plaqueSeed;
        readonly float[] _spark = new float[4];
        readonly int[] _coolSocket = { -1, -1, -1, -1 };
        float _completeAt = -1;

        void Awake()
        {
            for (int i = 0; i < cables.Length; i++)
            {
                if (!cables[i]) continue;
                cables[i].gameObject.SetActive(false);
                int cable = i;
                cables[i].WhenPointerEventRaised += e => { if (e.Type == PointerEventType.Select) Grabbed(cable); };
            }
        }

        protected override void OnWake()
        {
            Logic = new DefusalLogic(Run.Seed);
            _completeAt = -1;
            for (int i = 0; i < 4; i++) { Pool(i); _spark[i] = 0; }
            Debug.Log($"[Bomboo] Finale: sockets {string.Join(" ", System.Array.ConvertAll(Logic.Sockets, DefusalLogic.Roman))}");
        }

        protected override void OnEnterWing()
        {
            Bomb?.SetMode(BombMode.Code);
            Bomb?.StartCode(0, DefusalLogic.Cables);
            for (int i = 0; i < DefusalLogic.Cables; i++)
            {
                if (Logic.Released[i]) Bomb?.CodeClue(i, Emblem(i), Logic.Sockets[i]);
                if (Logic.Plugged[i]) Bomb?.CodeIn(i);
            }
        }

        protected override void OnReset()
        {
            Logic = null;
            _completeAt = -1;
            for (int i = 0; i < 4; i++) Pool(i);
        }

        /// <summary>The case's lid is open (true if the case has no <see cref="DisplayCase"/>).</summary>
        bool CaseOpen(int i)
        {
            var c = cases.Length > i && cases[i] ? cases[i].GetComponent<DisplayCase>() : null;
            return !c || c.IsOpen;
        }

        static NavIcon Emblem(int cable) => Exhibits.Icon(Exhibits.Order[cable]);

        /// <summary>Each case that's open lets its cable out (in front of the case).</summary>
        void WatchCases()
        {
            for (int i = 0; i < DefusalLogic.Cables; i++)
            {
                if (Logic.Released[i] || wings.Length <= i || !wings[i] || wings[i].State != ExhibitState.Done || !CaseOpen(i)) continue;
                Logic.Release(i);
                Debug.Log($"[Bomboo] Finale: case {i + 1} open, its cable is out (goes to socket {DefusalLogic.Roman(Logic.Sockets[i])})");
                Eject(i);
            }
        }

        /// <summary>The Explorer picked up a cable: the console shows its hint.</summary>
        void Grabbed(int cable)
        {
            if (Logic == null || State != ExhibitState.Engaged || !Logic.Released[cable] || Logic.Plugged[cable]) return;
            Debug.Log($"[Bomboo] Finale: cable {cable + 1} grabbed; hint {Emblem(cable)} -> {DefusalLogic.Roman(Logic.Sockets[cable])}");
            Bomb?.CodeOk(cable, Emblem(cable), Logic.Sockets[cable]);
        }

        // ---------- Cables ----------

        Vector3 EjectPoint(int i)
        {
            var c = cases[i];
            if (!c) return transform.position + Vector3.up;
            var away = c.parent ? -c.parent.forward : Vector3.back;
            return c.position + away * 0.3f + Vector3.up * 0.05f;
        }

        void Eject(int i)
        {
            var c = cables[i];
            if (!c) return;
            c.transform.SetPositionAndRotation(EjectPoint(i), Quaternion.identity);
            SetGrabbable(i, true);
            c.gameObject.SetActive(true);
        }

        void Pool(int i)
        {
            _coolSocket[i] = -1;
            if (cables[i]) cables[i].gameObject.SetActive(false);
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
            SetGrabbable(cable, false);   // ends the grab
            yield return null;
            var t = cables[cable].transform;
            t.SetPositionAndRotation(sockets[socket].position, sockets[socket].rotation);
        }

        IEnumerator PopOut(int cable, int socket)
        {
            SetGrabbable(cable, false);
            yield return null;
            var s = sockets[socket];
            cables[cable].transform.position = s.position + (s.parent ? -s.parent.forward : Vector3.back) * 0.3f + Vector3.up * 0.1f;
            SetGrabbable(cable, true);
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
            if (Logic != null && State == ExhibitState.Engaged && !Run.IsPaused && _completeAt < 0) { WatchCases(); WatchSockets(); }
            if (_completeAt > 0 && Time.time >= _completeAt)
            {
                _completeAt = -1;
                Complete();
            }
            Animate();
        }

        void Animate()
        {
            // The plaques: a case shows its emblem once its exhibit is solved.
            var game = GameManager.Instance;
            int seed = game != null && game.Logic != null ? game.Logic.Seed : 0;
            if (seed != _plaqueSeed) { _plaqueSeed = seed; _plaqueLogic = seed != 0 ? new DefusalLogic(seed) : null; }
            var source = Logic ?? _plaqueLogic;
            for (int i = 0; i < plaques.Length; i++)
            {
                if (!plaques[i]) continue;
                bool open = source != null && wings.Length > i && wings[i] && wings[i].State == ExhibitState.Done && CaseOpen(i);
                string text = open ? Emblem(i).ToString().ToUpperInvariant() : "";
                if (open && Logic != null && Logic.Released[i]) text += Logic.Plugged[i] ? "\ncable in" : "\ncable out";
                if (plaques[i].text != text) plaques[i].text = text;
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
            else if (Logic == null || State != ExhibitState.Engaged) label.text = State == ExhibitState.Awake ? "Main Hall\nThe bomb: come here" : "";
            else if (Logic.Defused) label.text = "All cables in!";
            else label.text = $"Grab a cable: the Defuser sees where it goes.\nPlug each cable into the socket they name.\ncables out {Logic.ReleasedCount}/4, in {Logic.PluggedCount}/4";
        }

        static void Tint(Renderer r, Color c) => Shade.Tint(r, c);
    }
}
