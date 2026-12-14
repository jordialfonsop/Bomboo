using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using Bomboo.Net;

namespace Bomboo.EditorTools
{
    /// <summary>
    /// The laptop bridge and the bomb console, faked inside the Editor (STRUCTURE_PLAN §8), so every exhibit can be
    /// built and tested without the laptop or the board. It behaves like BombooBridge with its --virtual board:
    /// "BRIDGE,ARDUINO,UP" + HELLO on connect, the display state the Quest sets, BTN edges for button presses,
    /// OP,… for operator commands, and cable pulls for testing pause and recovery.
    /// The exhibits' mode logic (what the knob and buttons do in each mode) comes with firmware v2 in P3.
    /// Driven from the Bomb Console window (menu Bomboo → Fake Bomb Console).
    /// </summary>
    public sealed class FakeBridge : IBridgeTransport
    {
        public const string Port = "fake";
        public const string FullProfile = "LCD:RGB,POT:1,BTN:4,STRIP:30,BUZ";
        /// <summary>Today's board: 2 buttons and no strip, for trying the exhibits' fallbacks.</summary>
        public const string TodaysBoard = "LCD:RGB,POT:1,BTN:2,BUZ";

        readonly ConcurrentQueue<LinkEvent> _events = new ConcurrentQueue<LinkEvent>();
        readonly object _gate = new object();
        bool _started;

        /// <summary>The one in use while playing, for the Bomb Console window.</summary>
        public static FakeBridge Active { get; private set; }

        public bool LaptopConnected { get; private set; } = true;
        public bool ConsolePlugged { get; private set; } = true;
        /// <summary>Capabilities announced in HELLO (after "HELLO,BOMBOO,2,"); VIRTUAL is added.</summary>
        public string Profile { get; set; } = FullProfile;

        // What the bomb console shows
        public string Mode { get; private set; } = "LOBBY";
        public string Nav { get; private set; } = "";
        public int? TimerMs { get; private set; }
        public byte[] Backlight { get; private set; } = { 0, 40, 60 };
        public string Strip { get; private set; } = "OFF";
        public string LastPenalty { get; private set; }
        public string LastSound { get; private set; }
        /// <summary>Knob A0: the Safe's digit, the Sequence's direction.</summary>
        public int Knob { get; private set; } = 512;
        /// <summary>Knob A1: the Safe's slot.</summary>
        public int SlotKnob { get; private set; } = 512;
        /// <summary>The potentiometer on A2: the Trials of Maat's answer. It rests at its top end.</summary>
        public int Pot { get; private set; } = 1023;
        /// <summary>The console's SAFE mode (Exhibit 1), as the firmware runs it.</summary>
        public SafeConsole Safe { get; } = new SafeConsole();
        /// <summary>The console's PULSE mode (Exhibit 2), as the firmware runs it.</summary>
        public PulseConsole Pulse { get; } = new PulseConsole();
        /// <summary>The console's SEQ mode (Exhibit 3), as the firmware runs it.</summary>
        public SeqConsole Seq { get; } = new SeqConsole();
        /// <summary>The console's QUIZ mode (Exhibit 4), as the firmware runs it.</summary>
        public QuizConsole Quiz { get; } = new QuizConsole();
        /// <summary>The console's CODE mode (Exhibit 5), as the firmware runs it.</summary>
        public CodeConsole Code { get; } = new CodeConsole();
        /// <summary>Milliseconds, for the pulse light and the lockouts; tests can move time by hand.</summary>
        public Func<long> Clock { get; set; } = () => Environment.TickCount;
        readonly List<string> _out = new List<string>();
        /// <summary>Every line the game sent, newest last (for the window's log).</summary>
        public ConcurrentQueue<string> Sent { get; } = new ConcurrentQueue<string>();

        public event Action Changed;

        public string HelloLine => $"HELLO,BOMBOO,2,{Profile},VIRTUAL";
        public string Endpoint => _started && LaptopConnected ? "fake bridge (Editor)" : null;
        public double RoundTripMs => _started && LaptopConnected ? 0 : double.NaN;
        public string Status => !LaptopConnected ? "fake bridge: laptop 'unplugged'" : $"fake bridge: console {(ConsolePlugged ? "plugged" : "unplugged")}";

        public void Start()
        {
            _started = true;
            Active = this;
            if (LaptopConnected) Connect();
        }

        void Connect()
        {
            _events.Enqueue(LinkEvent.Connected(Endpoint));
            if (ConsolePlugged) Boot();
            else _events.Enqueue(LinkEvent.Line(Protocol.BridgeDown));
        }

        /// <summary>The console starts fresh, as a real Uno would after a reset or a replug.</summary>
        void Boot()
        {
            lock (_gate) { Mode = "LOBBY"; Nav = ""; TimerMs = null; Backlight = new byte[] { 0, 40, 60 }; Strip = "OFF"; LastPenalty = null; }
            _events.Enqueue(LinkEvent.Line($"{Protocol.BridgeUp},{Port}"));
            _events.Enqueue(LinkEvent.Line(HelloLine));
            Changed?.Invoke();
        }

        public bool TryGetEvent(out LinkEvent e) => _events.TryDequeue(out e);

        public bool Send(string line)
        {
            if (!_started || !LaptopConnected) return false;
            // STATE,… and INFO,… are for the laptop's operator app; the real bridge keeps them too.
            if (line.StartsWith("STATE,", System.StringComparison.Ordinal) || line.StartsWith("INFO,", System.StringComparison.Ordinal)) return true;
            Sent.Enqueue(line);
            while (Sent.Count > 200) Sent.TryDequeue(out _);
            if (!ConsolePlugged) return true; // the bridge drops it
            if (line.Length > Protocol.MaxQuestLine) { _events.Enqueue(LinkEvent.Line("BRIDGE,REJECT,TOO_LONG")); return true; }
            if (Apply(new Message(line))) Changed?.Invoke();
            Flush();
            return true;
        }

        bool Apply(Message m)
        {
            lock (_gate)
            {
                switch (m.Head)
                {
                    case "MODE":
                        Mode = m[1];
                        Safe.Reset();             // any new screen: the radar and the alarm stop
                        if (Mode == "PULSE") Pulse.Reset();
                        if (Mode == "QUIZ") Quiz.Reset();
                        if (Mode == "CODE") Code.Reset();
                        if (Mode == "SEQ") { Seq.Reset(); Seq.Buttons = Profile.Contains("BTN:4") ? 4 : 2; }
                        return true;
                    case "PULSE" or "HITS" when Mode != "PULSE": return false;
                    case "SEQ" when Mode != "SEQ": return false;
                    case "QUIZ" or "QOPT" when Mode != "QUIZ": return false;
                    case "CODE" when Mode != "CODE": return false;
                    case "CODE" when m[1] == "START" && m.TryInt(2, out var cl) && m.TryInt(3, out var cc): Code.Start(cl, cc); return true;
                    case "CODE" when (m[1] == "OK" || m[1] == "CLUE") && m.TryInt(2, out var cn) && m.TryInt(4, out var cs): Code.Clue(cn, m[3], cs, m[1] == "OK", Clock()); return true;
                    case "CODE" when m[1] == "BAD": Code.Bad(Clock()); return true;
                    case "CODE" when m[1] == "IN" && m.TryInt(2, out var ci): Code.Plugged(ci); return true;
                    case "CODE" when m[1] == "DROP" && m.TryInt(2, out var cd): Code.Dropped(cd); return true;
                    case "QOPT" when m.TryInt(1, out var qi) && m.TryInt(2, out var qn): Quiz.Option(qi, qn, m[3] == "L", m[4]); return true;
                    case "QUIZ" when m[1] == "ROW" && m.TryInt(2, out var qr): Quiz.Live(qr, Pot, _out); return true;
                    case "QUIZ" when m[1] == "OK" && m.TryInt(2, out var qo): Quiz.Crossed(qo); return true;
                    case "QUIZ" when m[1] == "FALL" && m.TryInt(2, out var qf): Quiz.Fell(qf); return true;
                    case "SEQ" when m[1] == "SHOW": Seq.Show(m[2]); return true;
                    case "SEQ" when m[1] == "HIDE": Seq.Hide(); return true;
                    case "SEQ" when m[1] == "TURN" && m.TryInt(3, out var st) && m.TryInt(4, out var tot): Seq.Turn(m[2] == "VR", st, tot); return true;
                    case "SEQ" when m[1] == "ERR": Seq.Error(); return true;
                    case "SEQ" when m[1] == "DONE": Seq.Done(); return true;
                    case "PULSE" when m[1] == "START" && m.TryInt(2, out var sweep) && m.TryInt(3, out var zs) && m.TryInt(4, out var zl):
                        Pulse.Start(sweep, zs, zl, Clock()); return true;
                    case "PULSE" when m[1] == "SPEED" && m.TryInt(2, out var sweep2): Pulse.Speed(sweep2, Clock()); return true;
                    case "PULSE" when m[1] == "STOP": Pulse.Stop(Clock()); return true;
                    case "HITS" when m.TryInt(1, out var hits) && m.TryInt(2, out var gap): Pulse.SetHits(hits, gap, Clock()); return true;
                    case "SAFE" when Mode != "SAFE": return false;
                    case "SAFE" when m[1] == "HUNT": Safe.Hunt(); return true;
                    case "SAFE" when m[1] == "NEAR" && m.TryInt(2, out var near): Safe.SetNear(near); return true;
                    case "SAFE" when m[1] == "ALARM": Safe.StartAlarm(Clock()); return true;
                    case "SAFE" when m[1] == "START" && m.TryInt(2, out var n):
                        Safe.Start(n, m[3], Knob, SlotKnob, _out); return true;
                    case "SAFE": return Safe.Result(m);
                    case "NAV": Nav = m[1]; return true;
                    case "TMR": TimerMs = m[1] == "STOP" ? (int?)null : m.TryInt(1, out var ms) ? ms : TimerMs; return true;
                    case "BL" when m.TryInt(1, out var r) && m.TryInt(2, out var g) && m.TryInt(3, out var b):
                        Backlight = new[] { (byte)r, (byte)g, (byte)b }; return true;
                    case "STRIP": Strip = m.Raw.Substring(6); return true;
                    case "PEN": LastPenalty = m[1]; return true;
                    case "SND": LastSound = m[1]; return true;
                    default: return false; // exhibit messages: firmware v2's mode logic (P3)
                }
            }
        }

        // ---------- The Defuser and the operator ----------

        public void Press(BombButton button)
        {
            if (!LaptopConnected || !ConsolePlugged) return;
            var c = Protocol.ButtonChar(button);
            _events.Enqueue(LinkEvent.Line($"BTN,{c},1"));
            lock (_gate)
            {
                if (Mode == "SAFE" && button == BombButton.Right) Safe.PressRight(Clock(), _out);
                if (Mode == "PULSE") Pulse.Press(Clock(), _out);
                if (Mode == "SEQ") Seq.Press(button, Knob, Clock(), _out);
                if (Mode == "CODE") Code.Press(button, Clock(), _out);
            }
            Flush();
            _events.Enqueue(LinkEvent.Line($"BTN,{c},0"));
            Changed?.Invoke();
        }

        public void SetKnob(int value) => SetControl(0, value);

        /// <summary>Turns one control: 0 = knob A0 (digit), 1 = knob A1 (slot), 2 = the potentiometer A2 (answer).</summary>
        public void SetControl(int control, int value)
        {
            value = Math.Max(0, Math.Min(1023, value));
            if (control == 1) SlotKnob = value; else if (control == 2) Pot = value; else Knob = value;
            lock (_gate)
            {
                if (LaptopConnected && ConsolePlugged && Mode == "SAFE") Safe.Knob(Knob, SlotKnob, _out);
                if (LaptopConnected && ConsolePlugged && Mode == "QUIZ" && control == 2) Quiz.Pot(Pot, _out);
            }
            Flush();
            Changed?.Invoke();
        }

        void Flush()
        {
            lock (_gate)
            {
                foreach (var l in _out) _events.Enqueue(LinkEvent.Line(l));
                _out.Clear();
            }
        }

        /// <summary>An operator command typed in the bridge console: "OP,SKIP", "OP,TIME,+60", …</summary>
        public void Operator(string opLine)
        {
            if (LaptopConnected) _events.Enqueue(LinkEvent.Line(opLine));
        }

        /// <summary>Simulates the Wi-Fi or the bridge going away (and coming back).</summary>
        public void SetLaptopConnected(bool connected)
        {
            if (connected == LaptopConnected) return;
            LaptopConnected = connected;
            if (!_started) return;
            if (connected) Connect();
            else _events.Enqueue(LinkEvent.Disconnected("fake: laptop unplugged"));
            Changed?.Invoke();
        }

        /// <summary>Simulates pulling the bomb console's USB cable (and plugging it back in: it boots fresh).</summary>
        public void SetConsolePlugged(bool plugged)
        {
            if (plugged == ConsolePlugged) return;
            ConsolePlugged = plugged;
            if (!_started || !LaptopConnected) return;
            if (plugged) Boot();
            else _events.Enqueue(LinkEvent.Line(Protocol.BridgeDown));
            Changed?.Invoke();
        }

        /// <summary>The 16×2 LCD. Placeholder content until firmware v2's mode screens exist (P3); same as the bridge's --virtual.</summary>
        public string[] LcdRows()
        {
            lock (_gate)
            {
                var time = TimerMs is int ms ? $"{ms / 60000:00}:{ms / 1000 % 60:00}" : "--:--";
                if (Mode == "SAFE" && Safe.Showing(Clock())) return Safe.Rows(time, Clock());
                if (Mode == "PULSE" && Pulse.Configured) return Pulse.Rows(Clock());
                if (Mode == "SEQ") return Seq.Rows(Knob, time);
                if (Mode == "QUIZ") return Quiz.Rows(Pot, time);
                if (Mode == "CODE") return Code.Rows(Clock(), time);
                var top = Nav.Length > 0 ? $"{Mode} {Nav}" : Mode;
                var bottom = LastPenalty == null ? $"{time}  K{Knob,4}" : $"{time} -{LastPenalty}s";
                return new[] { Fit(top), Fit(bottom) };
            }
        }

        static string Fit(string s) => s.Length > 16 ? s.Substring(0, 16) : s.PadRight(16);

        public void Dispose()
        {
            _started = false;
            if (Active == this) Active = null;
        }
    }
}
