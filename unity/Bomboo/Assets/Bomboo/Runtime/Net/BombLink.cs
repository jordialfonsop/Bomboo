using System;
using System.Collections.Generic;
using UnityEngine;

namespace Bomboo.Net
{
    public enum LinkState
    {
        /// <summary>Looking for the laptop bridge.</summary>
        NoLaptop,
        /// <summary>Connected to the bridge, but the bomb console is unplugged (or hasn't said HELLO yet).</summary>
        NoBombConsole,
        /// <summary>Bridge and bomb console both there: play.</summary>
        Ready,
    }

    /// <summary>
    /// The only way the game talks to the bomb console (STRUCTURE_PLAN §8): a typed API over protocol v2
    /// (GAMEPLAY_PLAN §5). Exhibits call <c>BombLink.Current.ShowNav(NavIcon.Paw)</c> and listen to events like
    /// <see cref="Button"/>; they never build protocol text. Events fire on the main thread, from <see cref="Poll"/>.
    /// Lines sent while the console isn't <see cref="LinkState.Ready"/> are dropped; listen to
    /// <see cref="ConsoleReady"/> to (re)send the current state, which also covers an Arduino reset.
    /// </summary>
    public sealed class BombLink : IDisposable
    {
        /// <summary>The game's link, set by <see cref="BombLinkHost"/>.</summary>
        public static BombLink Current { get; internal set; }

        IBridgeTransport _transport;
        bool _bridgeUp, _boardUp;

        public LinkState State { get; private set; } = LinkState.NoLaptop;
        public string BridgeEndpoint => _transport.Endpoint;
        public double RoundTripMs => _transport.RoundTripMs;
        public string TransportStatus => _transport.Status;
        /// <summary>The Arduino's port on the laptop ("COM11", "virtual"), while it's connected.</summary>
        public string BoardPort { get; private set; }
        /// <summary>From the console's last HELLO; null until one arrives.</summary>
        public BoardCapabilities Capabilities { get; private set; }
        /// <summary>For the connection panel (STRUCTURE_PLAN §3.4). Empty when the console matches the GDD.</summary>
        public IReadOnlyList<string> Warnings { get; private set; } = Array.Empty<string>();

        public event Action<LinkState> StateChanged;
        /// <summary>The console said HELLO (connected, reconnected or reset): send it the current state.</summary>
        public event Action<BoardCapabilities> ConsoleReady;
        public event Action<BombButton, bool> Button;
        public event Action<OperatorCommand> Operator;
        /// <summary>Every other line from the console (exhibit messages: DIAL, SAFE,TRY, …).</summary>
        public event Action<Message> Received;

        public BombLink(IBridgeTransport transport)
        {
            _transport = transport;
        }

        public void Start() => _transport.Start();

        /// <summary>Switches to another connection (e.g. a manual laptop address), keeping every subscriber.</summary>
        public void ReplaceTransport(IBridgeTransport transport)
        {
            _transport.Dispose();
            _transport = transport;
            _bridgeUp = _boardUp = false;
            BoardPort = null;
            Capabilities = null;
            UpdateState();
            _transport.Start();
        }

        /// <summary>Handles everything that arrived. Call once a frame on the main thread.</summary>
        public void Poll()
        {
            while (_transport.TryGetEvent(out var e))
            {
                switch (e.Kind)
                {
                    case LinkEventKind.Connected:
                        _bridgeUp = true;
                        Log($"laptop bridge connected ({e.Text})");
                        break;
                    case LinkEventKind.Disconnected:
                        _bridgeUp = _boardUp = false;
                        BoardPort = null;
                        Log($"laptop bridge lost ({e.Text})");
                        break;
                    case LinkEventKind.Line:
                        OnLine(new Message(e.Text));
                        break;
                }
                UpdateState();
            }
        }

        void OnLine(Message m)
        {
            if (m.Is("BRIDGE"))
            {
                if (m.Is("BRIDGE", "ARDUINO"))
                {
                    _boardUp = m[2] == "UP";
                    BoardPort = _boardUp ? m[3] : null;
                    if (!_boardUp) Capabilities = null;
                    Log(_boardUp ? $"bomb console on {BoardPort}" : "bomb console unplugged");
                }
                else Debug.LogWarning($"[Bomboo] Link: the bridge says {m}");
                return;
            }
            if (m.Is("HELLO", "BOMBOO") && BoardCapabilities.TryParse(m.Raw, out var caps))
            {
                Capabilities = caps;
                var warnings = caps.Warnings();
                Warnings = warnings;
                Log($"bomb console says {m}");
                foreach (var w in warnings) Debug.LogWarning("[Bomboo] Link: " + w);
                UpdateState();
                if (State == LinkState.Ready) ConsoleReady?.Invoke(caps);
                return;
            }
            if (Protocol.TryParseButton(m, out var button, out var down)) { Button?.Invoke(button, down); return; }
            if (Protocol.TryParseOperator(m, out var op)) { Log($"operator: {op}"); Operator?.Invoke(op); return; }
            if (m.Is("ERR")) Debug.LogWarning($"[Bomboo] Link: the bomb console says {m}");
            Received?.Invoke(m);
        }

        void UpdateState()
        {
            var s = !_bridgeUp ? LinkState.NoLaptop : _boardUp && Capabilities != null ? LinkState.Ready : LinkState.NoBombConsole;
            if (s == State) return;
            State = s;
            Log($"state {s}");
            StateChanged?.Invoke(s);
        }

        static void Log(string text) => Debug.Log("[Bomboo] Link: " + text);

        // ---------- To the bomb console ----------

        /// <summary>
        /// A line for the laptop bridge itself (STATE,… / INFO,… for the operator's app), sent whenever the bridge is
        /// connected, with or without the bomb console. The bridge keeps these and never passes them to the board.
        /// </summary>
        public bool SendToBridge(string line) => _bridgeUp && _transport.Send(line);

        /// <summary>Sends a raw protocol line. Prefer the typed methods. False if the console isn't ready.</summary>
        public bool Send(string line) => State == LinkState.Ready && _transport.Send(line);

        public bool SetMode(BombMode mode) => Send(Protocol.Mode(mode));
        public bool ShowNav(NavIcon icon) => Send(Protocol.Nav(icon));
        public bool SyncTimer(int msLeft) => Send(Protocol.Timer(msLeft));
        public bool StopTimer() => Send(Protocol.TimerStop());
        public bool ShowPenalty(int seconds) => Send(Protocol.Penalty(seconds));
        public bool SetBacklight(Color32 c) => Send(Protocol.Backlight(c.r, c.g, c.b));
        public bool SetStrip(string pattern) => Send(Protocol.Strip(pattern));
        public bool PlaySound(string id) => Send(Protocol.Sound(id));
        public bool StartSafe(int digits, string entered = "") => Send(Protocol.SafeStart(digits, entered));
        public bool SafeHunt() => Send(Protocol.SafeHunt());
        public bool SafeNear(int level) => Send(Protocol.SafeNear(level));
        public bool SafeAlarm() => Send(Protocol.SafeAlarm());
        public bool SafeResult(int index, bool correct) => Send(correct ? Protocol.SafeOk(index) : Protocol.SafeBad(index));
        public bool StartPulse(int sweepMs, int zoneStart, int zoneLength) => Send(Protocol.PulseStart(sweepMs, zoneStart, zoneLength));
        public bool PulseSpeed(int sweepMs) => Send(Protocol.PulseSpeed(sweepMs));
        public bool StopPulse() => Send(Protocol.PulseStop());
        public bool ShowHits(int hits, int gapSeconds) => Send(Protocol.Hits(hits, gapSeconds));
        public bool ShowSequence(string colours) => Send(Protocol.SeqShow(colours));
        public bool HideSequence() => Send(Protocol.SeqHide());
        public bool SequenceTurn(bool explorer, int step, int total) => Send(Protocol.SeqTurn(explorer, step, total));
        public bool SequenceError() => Send(Protocol.SeqError());
        public bool SequenceDone() => Send(Protocol.SeqDone());

        /// <summary>A row's options (QOPT each), then QUIZ,ROW.</summary>
        public bool ShowQuizRow(int row, string[] options, bool[] left)
        {
            bool ok = true;
            for (int i = 0; i < options.Length; i++) ok &= Send(Protocol.QuizOption(i, options.Length, left[i], options[i]));
            return ok & Send(Protocol.QuizRow(row));
        }
        public bool QuizCrossed(int row) => Send(Protocol.QuizOk(row));
        public bool QuizFell(int row) => Send(Protocol.QuizFall(row));
        public bool QuizTime(int seconds) => Send(Protocol.QuizTime(seconds));
        public bool QuizTimeUp(int row) => Send(Protocol.QuizTimeUp(row));

        public bool StartCode(int length, int count) => Send(Protocol.CodeStart(length, count));
        public bool CodeOk(int cable, string hint, int socket) => Send(Protocol.CodeOk(cable, hint, socket));
        public bool CodeClue(int cable, string hint, int socket) => Send(Protocol.CodeClue(cable, hint, socket));
        public bool CodeBad() => Send(Protocol.CodeBad());
        public bool CodeIn(int cable) => Send(Protocol.CodeIn(cable));
        public bool CodeDrop(int cable) => Send(Protocol.CodeDrop(cable));

        public void Dispose() => _transport.Dispose();
    }
}
