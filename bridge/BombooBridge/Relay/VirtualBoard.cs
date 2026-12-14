using System.Collections.Concurrent;
using System.Text;

namespace Bomboo.Bridge.Relay;

/// <summary>
/// A fake Arduino for working without the board (<c>--virtual</c>, STRUCTURE_PLAN §3.1).
/// It speaks the link part of the protocol like the firmware: HELLO, PING/PONG, "#seq," with ACK
/// (a repeated seq is ACKed again but not applied twice), "LCD?", and ERR for anything unknown.
/// It draws the same 16×2 screens as firmware v2 (<c>firmware/BombooBomb/Screen.h</c>) from what the Quest sends
/// (MODE, NAV, TMR, PEN, END, BL, STRIP, SND); <c>firmware/conformance.txt</c> checks both give the same answers.
/// The exhibits' own screens and knob logic arrive with P4; until then the buttons send raw <c>BTN</c> edges.
/// </summary>
public sealed class VirtualBoard : IBoardConnection
{
    /// <summary>The full GDD profile (GAMEPLAY_PLAN §5), plus VIRTUAL so the Quest can show it's not the real board.</summary>
    public const string HelloLine = "HELLO,BOMBOO,2,LCD:RGB,POT:1,BTN:4,STRIP:30,BUZ,VIRTUAL";

    private readonly BlockingCollection<string> _toPc = new();
    private readonly object _gate = new();
    private int _lastSeq = -1;
    private volatile bool _plugged = true;

    public string Name => "virtual";
    public string Hello => HelloLine;
    public bool IsOpen => _plugged;

    public static readonly string[] Modes = ["LOBBY", "NAV", "SAFE", "PULSE", "SEQ", "QUIZ", "CODE", "END", "PAUSE"];
    public static readonly string[] Icons = ["FRAME", "PAW", "FOSSIL", "PYRAMID", "BOMB"];
    private static readonly Dictionary<string, string> ExhibitTitles = new()
    {
        ["SAFE"] = "THE SAFE", ["PULSE"] = "THE GLASS WALL", ["SEQ"] = "THE SEQUENCE", ["QUIZ"] = "TRIALS OF MAAT", ["CODE"] = "CABLE DEFUSAL",
    };

    /// <summary>"CONNECTING" from boot until the Quest's first MODE, then the last MODE.</summary>
    public string Mode { get; private set; } = "CONNECTING";
    public string Nav { get; private set; } = "";
    public string Strip { get; private set; } = "OFF";
    /// <summary>Knob A0: the Safe's digit, the Sequence's direction (0–1023).</summary>
    public int Knob { get; private set; } = 512;
    /// <summary>Knob A1: the Safe's slot (0–1023).</summary>
    public int SlotKnob { get; private set; } = 512;
    /// <summary>The potentiometer on A2: the Trials of Maat's answer (0–1023).</summary>
    public int Pot { get; private set; } = 1023;
    public bool LobbyPressed { get; private set; }

    // SAFE mode (Exhibit 1), as firmware/BombooBomb/ModeSafe.h: knob A0's digit, knob A1's slot, the slots opened.
    public int SafeDigits { get; private set; }
    /// <summary>Per slot: its digit once opened, else '_'.</summary>
    public string SafeEntered { get; private set; } = "";
    public int SafeDigit { get; private set; } = -1;
    public int SafeSlot { get; private set; }
    private int _safeTriedSlot = -1, _safeTriedDigit = -1;
    private long _lastTry = long.MinValue / 2;
    public bool SafeDone => SafeDigits > 0 && SafeEntered.IndexOf('_') < 0;
    /// <summary>SAFE,HUNT until SAFE,START: the radar (SAFE,NEAR) runs, as firmware/BombooBomb/Buzzer.h.</summary>
    public bool SafeHunting { get; private set; }
    /// <summary>The radar's level, 0 (off) to 9 (closest).</summary>
    public int SafeNear { get; private set; }
    private long _safeAlarmUntil = long.MinValue;
    public bool SafeAlarm => Clock() < _safeAlarmUntil;
    private int SlotAt() => SafeDigits <= 0 ? 0 : Math.Min(SafeDigits - 1, SlotKnob * SafeDigits / 1024);

    // CODE mode (Exhibit 5), as firmware/BombooBomb/ModeCode.h.
    public CodeConsole Code { get; } = new();

    // QUIZ mode (Exhibit 4), as firmware/BombooBomb/ModeQuiz.h: the potentiometer browses the options; each move
    // to another option sends QUIZ,PICK (no button).
    public string QuizPhase { get; private set; } = "WAIT";   // WAIT, BROWSE, CROSSED, FELL
    public int QuizCount { get; private set; }
    public int QuizRow { get; private set; }
    DateTime? _quizUntil;   // QUIZ,TIME: the trial's deadline

    /// <summary>"T1:59" while the Maat trial's countdown runs, else "".</summary>
    string QuizClock()
    {
        if (_quizUntil is not { } until) return "";
        int s = Math.Max(0, (int)Math.Ceiling((until - DateTime.UtcNow).TotalSeconds));
        return $"T{s / 60}:{s % 60:00}";
    }
    private readonly string[] _quizOpts = new string[4];
    private readonly bool[] _quizLeft = new bool[4];
    private int _quizPicked = -1;
    // As the firmware: the order runs the other way round the tilt's range (tilted left = the left tile's answer).
    private int QuizOptionAt() => QuizCount == 0 ? 0 : QuizCount - 1 - Math.Min(QuizCount - 1, Pot * QuizCount / 1024);

    // SEQ mode (Exhibit 3), as firmware/BombooBomb/ModeSeq.h. The virtual board has 4 buttons: each is a direction.
    public string SeqPhase { get; private set; } = "WAIT";   // WAIT, SHOW, EXEC, ERR, DONE
    public string SeqColours { get; private set; } = "";
    public bool SeqVrTurn { get; private set; } = true;
    public int SeqStep { get; private set; }
    public int SeqTotal { get; private set; }
    private long _seqLastEntry = long.MinValue / 2, _seqShownAt;

    // PULSE mode (Exhibit 2), as firmware/BombooBomb/ModePulse.h: a light ping-pongs along a 16-cell bar.
    public const int PulseTrack = 16;
    public bool PulseConfigured { get; private set; }
    public bool PulseRunning { get; private set; }
    public int PulseSweepMs { get; private set; } = 1600;
    public int PulseZoneStart { get; private set; }
    public int PulseZoneLength { get; private set; } = 3;
    public int PulseHits { get; private set; }
    private double _pulsePhase;
    private long _pulseAt, _pulseLastPress = long.MinValue / 2, _flashUntil = long.MinValue;
    private bool _flashHit;
    private int _gapS;
    private long _gapAt;

    private void PulseAdvance()
    {
        long now = Clock();
        if (PulseRunning) _pulsePhase = (_pulsePhase + (now - _pulseAt) / (double)PulseSweepMs) % 2.0;
        _pulseAt = now;
    }

    /// <summary>The cell the pulse light is on now.</summary>
    public int PulsePosition()
    {
        PulseAdvance();
        double p = _pulsePhase < 1 ? _pulsePhase : 2 - _pulsePhase;
        return (int)(p * (PulseTrack - 1) + 0.5);   // as the firmware rounds
    }

    /// <summary>Memorising: each colour 0.8 s (0.2 s dark between), then 1 s dark, and again.</summary>
    private (int, int, int) SeqShowColour()
    {
        int n = SeqColours.Length;
        long t = (Clock() - _seqShownAt) % (n * 1000L + 1000);
        int i = (int)(t / 1000);
        if (i >= n || t % 1000 >= 800) return (0, 0, 0);
        return SeqColours[i] switch { 'R' => (255, 0, 0), 'B' => (0, 60, 255), 'G' => (0, 255, 0), 'Y' => (255, 180, 0), _ => (0, 0, 0) };
    }

    private static int ParseInt(string s) => int.TryParse(s, out var v) ? v : 0;   // like atoi
    private bool InZone(int c) => c >= PulseZoneStart && c < PulseZoneStart + PulseZoneLength;
    private int GapLeft() => Math.Max(0, _gapS - (int)((Clock() - _gapAt) / 1000));

    /// <summary>The knob's digit: 10 bands, ±12 counts of hysteresis around the current one.</summary>
    public static int DigitFor(int knob, int current)
    {
        const double width = 1024.0 / 10;
        int d = Math.Min(9, (int)(knob / width));
        if (current < 0 || d == current) return d;
        double lo = current * width - 12, hi = (current + 1) * width + 12;
        return knob > lo && knob < hi ? current : d;
    }
    public bool Defused { get; private set; }

    // The local countdown, as the firmware's Timer: synced by TMR, frozen by TMR,STOP / PAUSE / END.
    private long _timerMs;
    private bool _timerValid, _timerRunning;
    private long _timerAt;
    private (int R, int G, int B)? _blOverride;
    private long _penaltyUntil = long.MinValue;
    private int _penaltySeconds;

    /// <summary>The clock in ms (tests replace it).</summary>
    public Func<long> Clock { get; set; } = () => Environment.TickCount64;

    /// <summary>Milliseconds left on the local countdown, or null with no time.</summary>
    public int? TimerMs { get { lock (_gate) return _timerValid ? (int)TimerNow() : null; } }
    public string? LastPenalty { get; private set; }

    /// <summary>Messages applied (a resent duplicate is not counted twice).</summary>
    public int Applied { get; private set; }
    public int Duplicates { get; private set; }

    /// <summary>The display changed (not for timer syncs, which come often).</summary>
    public event Action? DisplayChanged;

    /// <summary>Test hook: return true to lose a line from the PC before the board sees it.</summary>
    public Func<string, bool>? LoseIncoming { get; set; }
    /// <summary>Test hook: return true to lose an ACK on its way back.</summary>
    public Func<int, bool>? LoseAck { get; set; }

    /// <summary>Simulates pulling the USB cable: the board stops answering and the relay reports it DOWN.</summary>
    public void Unplug() => _plugged = false;

    /// <summary>Plugs it back in: the board boots fresh (state reset), as a real Uno would.</summary>
    public void Plug()
    {
        lock (_gate)
        {
            while (_toPc.TryTake(out _)) { }
            _lastSeq = -1;
            Mode = "CONNECTING"; Nav = ""; Strip = "OFF"; LastPenalty = null; LobbyPressed = false;
            _timerValid = _timerRunning = false; _blOverride = null; _penaltyUntil = long.MinValue;
        }
        _plugged = true;
    }

    public void WriteLine(string line)
    {
        if (!_plugged || LoseIncoming?.Invoke(line) == true) return;
        if (line.Length > 63) { Say("ERR,TOO_LONG"); return; }   // the firmware's 64-byte line buffer
        bool changed = false;
        lock (_gate)
        {
            if (line.StartsWith('#'))
            {
                var comma = line.IndexOf(',');
                if (comma < 0) { Say($"ERR,BAD_SEQ,{line}"); return; }
                int.TryParse(line.AsSpan(1, comma - 1), out var seq);
                if (LoseAck?.Invoke(seq) != true) Say($"ACK,{seq}");
                if (seq == _lastSeq) { Duplicates++; return; }
                _lastSeq = seq;
                Applied++;
                changed = Apply(line[(comma + 1)..]);
            }
            else if (line == "PING") Say("PONG");
            else if (line == "HELLO?") Say(HelloLine);
            else if (line == "CAL?") { for (int c = 0; c < 3; c++) Say(CalLine(c)); }
            else if ((line.StartsWith("CAL,MIN,") || line.StartsWith("CAL,MAX,")) && Array.IndexOf(CalNames, line[8..]) is var ci and >= 0)
            {
                _calEnds[ci, line[5] == 'A' ? 1 : 0] = ControlValue(ci);
                _calFixed[ci] = true;
                Say(CalLine(ci));
            }
            else if (line.StartsWith("CAL,RESET"))
            {
                for (int c = 0; c < 3; c++)
                    if (line.Length == 9 || line[10..] == CalNames[c]) { _calEnds[c, 0] = 0; _calEnds[c, 1] = 1023; _calFixed[c] = false; Say(CalLine(c)); }
            }
            else if (line == "LCD?") { var rows = LcdRows(); Say($"LCD,0,{rows[0]}"); Say($"LCD,1,{rows[1]}"); }
            else if (line.StartsWith("MUTE,", StringComparison.Ordinal)) Say($"MUTED,{(line.EndsWith('1') ? 1 : 0)}");   // no buzzer to mute
            else if (line.Length > 0) Say($"ERR,UNKNOWN,{line}");
        }
        if (changed) DisplayChanged?.Invoke();
    }

    /// <summary>Applies a Quest message, as the firmware's handleQuest. True if what's shown changed.</summary>
    private bool Apply(string message)
    {
        var f = message.Split(',');
        switch (f[0])
        {
            case "MODE" when f.Length > 1:
                if (Array.IndexOf(Modes, f[1]) < 0) { Say($"ERR,UNKNOWN,{f[1]}"); return false; }
                Mode = f[1];
                _blOverride = null;
                _penaltyUntil = long.MinValue; // a new screen ends a penalty flash
                if (Mode == "LOBBY") { LobbyPressed = false; _timerValid = _timerRunning = false; Nav = ""; }
                if (Mode == "PAUSE") StopTimer();
                SafeDigits = 0; SafeEntered = ""; _safeTriedSlot = _safeTriedDigit = -1;   // any new screen: the radar and alarm stop
                SafeHunting = false; SafeNear = 0; _safeAlarmUntil = long.MinValue;
                if (Mode == "SEQ") { SeqPhase = "WAIT"; SeqColours = ""; }
                if (Mode == "QUIZ") { QuizPhase = "WAIT"; QuizCount = 0; _quizUntil = null; }
                if (Mode == "CODE") Code.Reset();
                if (Mode == "PULSE") { PulseConfigured = PulseRunning = false; PulseHits = 0; _gapS = 0; _flashUntil = long.MinValue; }
                return true;
            case "NAV" when f.Length > 1:
                if (Array.IndexOf(Icons, f[1]) < 0) { Say($"ERR,UNKNOWN,{f[1]}"); return false; }
                Nav = f[1];
                return true;
            case "TMR" when f.Length > 1:
                if (f[1] == "STOP") StopTimer();
                else if (long.TryParse(f[1], out var ms)) SyncTimer(ms);
                return false;
            case "PEN" when f.Length > 1:
                LastPenalty = f[1];
                int.TryParse(f[1], out _penaltySeconds);
                _penaltyUntil = Clock() + 1000;
                return true;
            case "END" when f.Length > 1:
                Defused = f[1] == "DEFUSED";
                SyncTimer(f.Length > 2 && long.TryParse(f[2], out var left) ? left : 0);
                StopTimer();
                Mode = "END";
                _blOverride = null;
                _penaltyUntil = long.MinValue;
                return true;
            case "BL" when f.Length > 3:
                int.TryParse(f[1], out var r); int.TryParse(f[2], out var g); int.TryParse(f[3], out var b);
                _blOverride = (r, g, b);
                return true;
            case "STRIP" when f.Length > 1: Strip = string.Join(',', f.Skip(1)); return true;
            case "STRIP" or "SND": return false;
            case "SAFE" when Mode != "SAFE": return false;   // only in SAFE mode, like the firmware
            case "PULSE" or "HITS" when Mode != "PULSE": return false;
            case "SEQ" when Mode != "SEQ": return false;
            case "CODE" when Mode != "CODE": return false;
            case "CODE" when f.Length > 3 && f[1] == "START": Code.Start(ParseInt(f[2]), ParseInt(f[3])); return true;
            case "CODE" when f.Length > 4 && (f[1] == "OK" || f[1] == "CLUE"): Code.Clue(ParseInt(f[2]), f[3], ParseInt(f[4]), f[1] == "OK", Clock()); return true;
            case "CODE" when f.Length > 1 && f[1] == "BAD": Code.Bad(Clock()); return true;
            case "CODE" when f.Length > 2 && f[1] == "IN": Code.Plugged(ParseInt(f[2])); return true;
            case "CODE" when f.Length > 2 && f[1] == "DROP": Code.Dropped(ParseInt(f[2])); return true;
            case "QUIZ" or "QOPT" when Mode != "QUIZ": return false;
            case "QOPT" when f.Length > 4:
                int qi = ParseInt(f[1]), qn = ParseInt(f[2]);
                if (qi < 0 || qi >= 4 || qn < 1) return false;
                QuizCount = Math.Min(4, qn);
                _quizOpts[qi] = f[4].Length > 12 ? f[4][..12] : f[4];
                _quizLeft[qi] = f[3] == "L";
                return true;
            case "QUIZ" when f.Length > 2 && f[1] == "ROW":
                QuizRow = ParseInt(f[2]);
                QuizPhase = "BROWSE";
                _quizPicked = QuizOptionAt();
                Say($"QUIZ,PICK,{_quizPicked}");
                return true;
            case "QUIZ" when f.Length > 2 && f[1] == "OK": QuizRow = ParseInt(f[2]); QuizPhase = "CROSSED"; return true;
            case "QUIZ" when f.Length > 2 && f[1] == "FALL": QuizRow = ParseInt(f[2]); QuizPhase = "FELL"; _quizUntil = null; return true;
            case "QUIZ" when f.Length > 2 && f[1] == "TIME":
                int secs = ParseInt(f[2]);
                _quizUntil = secs > 0 ? DateTime.UtcNow.AddSeconds(secs) : null;
                return true;
            case "QUIZ" when f.Length > 2 && f[1] == "TOUT": QuizRow = ParseInt(f[2]); QuizPhase = "TIMEUP"; _quizUntil = null; return true;
            case "QUIZ" or "QOPT": return false;
            case "SEQ" when f.Length > 2 && f[1] == "SHOW":
                SeqColours = f[2].Length > 8 ? f[2][..8] : f[2];
                SeqPhase = "SHOW";
                _seqShownAt = Clock();
                return true;
            case "SEQ" when f.Length > 1 && f[1] == "HIDE": SeqPhase = "EXEC"; SeqVrTurn = true; SeqStep = 0; SeqTotal = 0; return true;
            case "SEQ" when f.Length > 4 && f[1] == "TURN":
                SeqPhase = "EXEC";
                SeqVrTurn = f[2] == "VR";
                SeqStep = ParseInt(f[3]);
                SeqTotal = ParseInt(f[4]);
                return true;
            case "SEQ" when f.Length > 1 && f[1] == "ERR": SeqPhase = "ERR"; return true;
            case "SEQ" when f.Length > 1 && f[1] == "DONE": SeqPhase = "DONE"; return true;
            case "SEQ": return false;
            case "PULSE" when f.Length > 4 && f[1] == "START":
                PulseSweepMs = Math.Clamp(ParseInt(f[2]), 200, 10000);
                PulseZoneStart = Math.Clamp(ParseInt(f[3]), 0, PulseTrack - 1);
                PulseZoneLength = Math.Clamp(ParseInt(f[4]), 1, PulseTrack - PulseZoneStart);
                PulseConfigured = PulseRunning = true;
                _pulsePhase = 0;
                _pulseAt = Clock();
                return true;
            case "PULSE" when f.Length > 2 && f[1] == "SPEED":
                PulseAdvance();
                PulseSweepMs = Math.Clamp(ParseInt(f[2]), 200, 10000);
                return true;
            case "PULSE" when f.Length > 1 && f[1] == "STOP":
                PulseAdvance();
                PulseRunning = false;
                return true;
            case "HITS" when f.Length > 2:
                PulseHits = ParseInt(f[1]);
                _gapS = ParseInt(f[2]);
                _gapAt = Clock();
                return true;
            case "HITS": return false;
            case "SAFE" when f.Length > 1 && f[1] == "HUNT": SafeDigits = 0; SafeHunting = true; SafeNear = 0; return true;
            case "SAFE" when f.Length > 2 && f[1] == "NEAR":
                if (SafeHunting) SafeNear = Math.Clamp(ParseInt(f[2]), 0, 9);
                return true;
            case "SAFE" when f.Length > 1 && f[1] == "ALARM": _safeAlarmUntil = Clock() + 2500; return true;
            case "SAFE" when f.Length > 2 && f[1] == "START":
                SafeHunting = false; SafeNear = 0;
                int.TryParse(f[2], out var n);
                SafeDigits = Math.Clamp(n, 1, 8);
                var given = f.Length > 3 ? f[3] : "";
                var slots = new char[SafeDigits];
                for (int i = 0; i < SafeDigits; i++) slots[i] = i < given.Length && char.IsAsciiDigit(given[i]) ? given[i] : '_';
                SafeEntered = new string(slots);
                _safeTriedSlot = _safeTriedDigit = -1;
                SafeDigit = DigitFor(Knob, -1);
                SafeSlot = SlotAt();
                Say($"DIAL,{SafeDigit}");
                Say($"SLOT,{SafeSlot}");
                return true;
            case "SAFE" when f.Length > 2 && (f[1] == "OK" || f[1] == "BAD"):
                if (SafeDigits == 0 || !int.TryParse(f[2], out var idx) || idx < 0 || idx >= SafeDigits || SafeEntered[idx] != '_') return false;
                if (f[1] == "OK")
                {
                    var e = SafeEntered.ToCharArray();
                    e[idx] = (char)('0' + (idx == _safeTriedSlot && _safeTriedDigit >= 0 ? _safeTriedDigit : SafeDigit));
                    SafeEntered = new string(e);
                }
                if (idx == _safeTriedSlot) _safeTriedSlot = _safeTriedDigit = -1;
                return true;
            case "SAFE" or "PULSE" or "SEQ" or "QUIZ" or "CODE": return false; // the other exhibits: P4
            default: Say($"ERR,UNKNOWN,{f[0]}"); return false;
        }
    }

    private long TimerNow()
    {
        if (!_timerRunning) return _timerMs;
        return Math.Max(0, _timerMs - (Clock() - _timerAt));
    }

    private void SyncTimer(long ms) { _timerMs = Math.Max(0, ms); _timerAt = Clock(); _timerValid = _timerRunning = true; }

    private void StopTimer() { _timerMs = TimerNow(); _timerRunning = false; }

    private void Say(string line)
    {
        if (_plugged) _toPc.Add(line);
    }

    public bool TryReadLine(TimeSpan timeout, out string line)
    {
        if (timeout < TimeSpan.Zero) timeout = TimeSpan.Zero;
        return _toPc.TryTake(out line!, timeout);
    }

    // ---------- Defuser inputs (console keys) ----------

    /// <summary>A button press and release: U, L, R or D.</summary>
    public void Press(char button)
    {
        button = char.ToUpperInvariant(button);
        if ("ULRD".IndexOf(button) < 0) throw new ArgumentException("Button must be U, L, R or D.", nameof(button));
        Say($"BTN,{button},1");
        Say($"BTN,{button},0");
        lock (_gate)
        {
            if (Mode == "LOBBY") LobbyPressed = true;
            if (Mode == "CODE")
            {
                var lines = new List<string>();
                Code.Press(button, Clock(), lines);
                foreach (var l in lines) Say(l);
            }
            if (Mode == "SEQ" && SeqPhase == "EXEC" && !SeqVrTurn && Clock() - _seqLastEntry >= 400)   // the Explorer's turn: ignored
            {
                _seqLastEntry = Clock();
                Say($"DIR,{button}");
            }
            if (Mode == "PULSE" && PulseRunning && Clock() - _pulseLastPress >= 400)
            {
                _pulseLastPress = Clock();
                _flashHit = InZone(PulsePosition());
                _flashUntil = Clock() + 250;
                Say(_flashHit ? "PULSE,HIT" : "PULSE,MISS");
            }
            if (Mode == "SAFE" && button == 'R' && SafeDigits > 0 && !SafeDone && SafeEntered[SafeSlot] == '_' && Clock() - _lastTry >= 400)
            {
                _lastTry = Clock();
                _safeTriedSlot = SafeSlot;
                _safeTriedDigit = SafeDigit;
                Say($"SAFE,TRY,{SafeSlot},{SafeDigit}");
            }
        }
    }

    /// <summary>
    /// Turns a control by <paramref name="delta"/> (0–1023 range): 0 = knob A0 (digit, direction), 1 = knob A1
    /// (the Safe's slot), 2 = the potentiometer on A2 (Maat's answer); -1 = the one the current exhibit turns
    /// most (the potentiometer in the Trials of Maat, knob A0 otherwise).
    /// </summary>
    public void Turn(int delta, int control = -1)
    {
        lock (_gate)
        {
            if (control < 0) control = Mode == "QUIZ" ? 2 : 0;
            if (control == 1) SlotKnob = Math.Clamp(SlotKnob + delta, 0, 1023);
            else if (control == 2) Pot = Math.Clamp(Pot + delta, 0, 1023);
            else Knob = Math.Clamp(Knob + delta, 0, 1023);
            if (Mode == "SAFE" && SafeDigits > 0)
            {
                int d = DigitFor(Knob, SafeDigit);
                if (d != SafeDigit) { SafeDigit = d; Say($"DIAL,{d}"); }
                int sl = SlotAt();
                if (sl != SafeSlot) { SafeSlot = sl; Say($"SLOT,{sl}"); }
            }
            if (Mode == "QUIZ" && QuizPhase == "BROWSE" && QuizCount > 0)
            {
                int o = QuizOptionAt();
                if (o != _quizPicked) { _quizPicked = o; Say($"QUIZ,PICK,{o}"); }
            }
        }
        DisplayChanged?.Invoke();
    }

    /// <summary>Sets a control to an absolute value (0–1023); see <see cref="Turn"/>.</summary>
    // Calibration, as the firmware reports it (CAL?): the on-screen console's controls already span 0-1023, so the
    // ends only change what the report says; the virtual board's play keeps using the raw values.
    private static readonly string[] CalNames = ["DIGIT", "SLOT", "TILT"];
    private readonly int[,] _calEnds = { { 0, 1023 }, { 0, 1023 }, { 0, 1023 } };
    private readonly bool[] _calFixed = new bool[3];
    private int ControlValue(int c) => c == 1 ? SlotKnob : c == 2 ? Pot : Knob;
    private string CalLine(int c)
    {
        int raw = ControlValue(c), lo = _calEnds[c, 0], hi = _calEnds[c, 1];
        int pos = Math.Abs(hi - lo) < 100 ? raw : Math.Clamp((int)Math.Round((raw - lo) * 1023.0 / (hi - lo)), 0, 1023);
        return $"CAL,{CalNames[c]},{raw},{lo},{hi},{pos},{(_calFixed[c] ? 1 : 0)}";
    }

    public void SetControl(int control, int value)
    {
        int now = control == 1 ? SlotKnob : control == 2 ? Pot : Knob;
        Turn(Math.Clamp(value, 0, 1023) - now, control);
    }

    // ---------- What the Defuser sees ----------

    /// <summary>The 16×2 LCD, drawn like firmware v2's Screen::render (its custom glyphs show as '#').</summary>
    public string[] LcdRows()
    {
        lock (_gate)
        {
            var rows = new[] { new char[16], new char[16] };
            foreach (var r in rows) Array.Fill(r, ' ');
            void Text(int col, int row, string s) { foreach (var c in s) { if (col >= 16) break; rows[row][col++] = c; } }
            void Row(int row, string s) { Array.Fill(rows[row], ' '); Text(0, row, s); }
            void Icon() { if (Nav.Length > 0) for (int i = 0; i < 8; i++) rows[i / 4][i % 4] = '#'; }
            void Time()
            {
                var t = "--:--";
                if (_timerValid)
                {
                    long s = Math.Min(5999, (TimerNow() + 999) / 1000);
                    t = $"{s / 60:00}:{s % 60:00}";
                    if (s <= 60 && _timerRunning && Clock() % 1000 >= 600) t = "     ";
                }
                Text(11, 1, t);
            }

            switch (Mode)
            {
                case "CONNECTING": Row(0, "BOMBOO v2"); Row(1, "WAITING FOR VR"); break;
                case "LOBBY": Row(0, "BOMBOO    READY?"); Row(1, LobbyPressed ? "READY! WAIT VR.." : "PRESS > TO START"); break;
                case "NAV": Icon(); Text(5, 0, "NEXT WING:"); Time(); break;
                case "PAUSE": Row(0, "     PAUSED"); Time(); break;
                case "END": Row(0, Defused ? "*** DEFUSED ***" : "* * B O O M * *"); Text(0, 1, "> = AGAIN"); Time(); break;
                case "CODE":
                    var code = Code.Rows(Clock(), "");
                    Row(0, code[0]);
                    Text(0, 1, code[1][..11]);
                    Time();
                    break;
                case "QUIZ":
                    int qo = QuizOptionAt();
                    switch (QuizPhase)
                    {
                        case "BROWSE":
                            Row(0, $"> {(_quizOpts[qo] ?? "").PadRight(12)} {(_quizLeft[qo] ? 'L' : 'R')}");
                            Text(0, 1, QuizClock() is { Length: > 0 } qc ? $"R{QuizRow + 1} {qc}" : $"OPT{qo + 1}/{QuizCount} R{QuizRow + 1}");
                            break;
                        case "CROSSED": Row(0, $"ROW {QuizRow + 1} CROSSED!"); Text(0, 1, QuizClock()); break;
                        case "TIMEUP": Row(0, "TIME UP! RESTART"); Text(0, 1, "FROM ROW 1"); break;
                        case "FELL": Row(0, "FELL! RESTART"); Text(0, 1, "FROM ROW 1"); break;
                        default: Row(0, "TRIALS OF MAAT"); Text(0, 1, "WAITING VR"); break;
                    }
                    Time();
                    break;
                case "SEQ":
                    switch (SeqPhase)
                    {
                        case "SHOW":
                            bool shortNames = SeqColours.Length * 4 - 1 > 16;
                            Row(0, string.Join(' ', SeqColours.Select(c => {
                                var n = c switch { 'R' => "RED", 'B' => "BLU", 'G' => "GRN", 'Y' => "YEL", _ => "???" };
                                return shortNames ? n[..2] : n; })));
                            Text(0, 1, "MEMORISE!");
                            break;
                        case "EXEC":
                            Row(0, (SeqVrTurn ? "VR'S TURN" : "YOUR TURN").PadRight(11) + (SeqTotal > 0 ? $"{SeqStep + 1}/{SeqTotal}" : ""));
                            Text(0, 1, SeqVrTurn ? "WAIT..." : " # # # #");   // the arrow glyphs; any button enters a direction here
                            break;
                        case "ERR": Row(0, "WRONG! RESTART"); break;
                        case "DONE": Row(0, "SEQUENCE DONE!"); break;
                        default: Row(0, "THE SEQUENCE"); Text(0, 1, "GET READY"); break;
                    }
                    Time();
                    break;
                case "PULSE" when PulseConfigured:
                    if (PulseRunning)
                    {
                        var bar = new char[PulseTrack];
                        for (int c = 0; c < PulseTrack; c++)
                            bar[c] = !InZone(c) ? '-' : PulseZoneLength == 1 ? '|' : c == PulseZoneStart ? '[' : c == PulseZoneStart + PulseZoneLength - 1 ? ']' : ' ';
                        bar[PulsePosition()] = '#';   // the LCD's full block
                        Row(0, new string(bar));
                    }
                    else Row(0, PulseHits >= 3 ? "GLASS IS OPEN!" : "GAP CLOSED. WAIT");
                    int gap = GapLeft();
                    Row(1, $"HITS {PulseHits}/3 GAP{gap / 60}:{gap % 60:00}");
                    break;                                // no run timer: it stays on the bomb in VR here
                case "SAFE" when SafeAlarm:
                    Row(0, "DON'T TOUCH IT!");
                    Text(0, 1, "SAFE ALARM");
                    Time();
                    break;
                case "SAFE" when SafeHunting:
                    Row(0, "RADAR  far>near");
                    Text(0, 1, "[" + new string('#', SafeNear).PadRight(9, '.') + "]");
                    Time();
                    break;
                case "SAFE" when SafeDigits > 0:
                    Row(0, SafeDone ? "SAFE   OPEN!" : $"SAFE   SLOT {SafeSlot + 1}/{SafeDigits}");
                    Text(0, 1, $"[{(SafeDigit < 0 ? " " : SafeDigit.ToString())}]  " + SafeEntered);
                    Time();
                    break;
                default:
                    if (ExhibitTitles.TryGetValue(Mode, out var title)) { Text(0, 0, title); Text(0, 1, "<BAD >OK"); }
                    Time();
                    break;
            }
            if (Clock() < _penaltyUntil) { Text(0, 1, "          "); Text(0, 1, $"-{_penaltySeconds}s"); }
            return [new string(rows[0]), new string(rows[1])];
        }
    }

    /// <summary>The backlight colour, as the firmware picks it (without its blinking).</summary>
    public (int R, int G, int B) Backlight
    {
        get
        {
            lock (_gate)
            {
                if (Mode == "PULSE" && Clock() < _flashUntil) return _flashHit ? (0, 255, 0) : (255, 0, 0);
                if (Mode == "SAFE" && SafeAlarm) return (255, 0, 0);
                if (Mode == "SEQ" && _blOverride is null)
                    switch (SeqPhase)
                    {
                        case "EXEC": return SeqVrTurn ? (0, 60, 255) : (255, 120, 0);
                        case "ERR": return (255, 0, 0);
                        case "DONE": return (0, 255, 0);
                        case "SHOW": return SeqShowColour();
                    }
                if (_blOverride is { } o) return o;
                return Mode switch
                {
                    "CONNECTING" => (0, 40, 60),
                    "LOBBY" => (0, 120, 160),
                    "PAUSE" => (90, 45, 0),
                    "END" => Defused ? (0, 255, 0) : (255, 0, 0),
                    _ => (255, 120, 0),
                };
            }
        }
    }

    public string Render()
    {
        var rows = LcdRows();
        var sb = new StringBuilder();
        sb.AppendLine($"  ┌────────────────┐  backlight {Backlight.R},{Backlight.G},{Backlight.B}");
        sb.AppendLine($"  │{rows[0]}│  strip {Strip}");
        sb.AppendLine($"  │{rows[1]}│  knobs A0 {Knob}, A1 {SlotKnob}, pot A2 {Pot}");
        sb.Append("  └────────────────┘");
        return sb.ToString();
    }

    public void Dispose() { /* stays usable: Unplug/Plug simulate the cable */ }
}
