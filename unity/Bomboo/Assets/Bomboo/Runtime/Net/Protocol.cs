using System;
using System.Collections.Generic;
using System.Text;

namespace Bomboo.Net
{
    /// <summary>The firmware's mode handlers (GAMEPLAY_PLAN §5, MODE).</summary>
    public enum BombMode { Lobby, Nav, Safe, Pulse, Seq, Quiz, Code, End, Pause }

    /// <summary>The navigation icons the LCD can show (GAMEPLAY_PLAN §5, NAV).</summary>
    public enum NavIcon { Frame, Paw, Fossil, Pyramid, Bomb }

    /// <summary>The bomb console's buttons, as a D-pad (GAMEPLAY_PLAN §3).</summary>
    public enum BombButton { Up, Left, Right, Down }

    public enum OperatorKind { Skip, Time, Pause, Resume, Restart, Enter, Poke, Goto, Difficulty, Solve }

    /// <summary>A command typed in the bridge console (OP,…). The Quest decides what to do with it.</summary>
    public readonly struct OperatorCommand
    {
        public readonly OperatorKind Kind;
        /// <summary>For <see cref="OperatorKind.Time"/>: seconds to add (negative removes). For <see cref="OperatorKind.Goto"/>: the exhibit, 1–5.</summary>
        public readonly int Seconds;
        /// <summary>For <see cref="OperatorKind.Poke"/>: what the Explorer pokes ("eye", "R", …), for testing from the laptop. For <see cref="OperatorKind.Difficulty"/>: EASY, NORMAL or HARD. For <see cref="OperatorKind.Goto"/>: "KEY" to start at the wing's key (locked) instead of open.</summary>
        public readonly string Target;
        public OperatorCommand(OperatorKind kind, int seconds = 0, string target = null) { Kind = kind; Seconds = seconds; Target = target; }
        public override string ToString() => Kind switch
        {
            OperatorKind.Time => $"Time {Seconds:+0;-0}",
            OperatorKind.Poke => $"Poke {Target}",
            OperatorKind.Goto => $"Goto {Seconds}",
            OperatorKind.Difficulty => $"Difficulty {Target}",
            _ => Kind.ToString(),
        };
    }

    /// <summary>One protocol line split into its comma-separated fields.</summary>
    public readonly struct Message
    {
        public readonly string Raw;
        public readonly string[] Fields;

        public Message(string raw)
        {
            Raw = raw;
            Fields = raw.Split(',');
        }

        public string Head => Fields[0];
        public int Count => Fields.Length;
        public string this[int i] => i < Fields.Length ? Fields[i] : "";
        public bool Is(string head) => Fields[0] == head;
        public bool Is(string head, string second) => Fields[0] == head && Fields.Length > 1 && Fields[1] == second;

        public bool TryInt(int i, out int value)
        {
            value = 0;
            return i < Fields.Length && int.TryParse(Fields[i], System.Globalization.NumberStyles.AllowLeadingSign,
                System.Globalization.CultureInfo.InvariantCulture, out value);
        }

        public override string ToString() => Raw;
    }

    /// <summary>
    /// Protocol v2 text lines (GAMEPLAY_PLAN §5): comma-separated fields, '\n'-terminated, &lt; 64 bytes on the
    /// board. Exhibits never build lines themselves: they go through <see cref="BombLink"/>.
    /// </summary>
    public static class Protocol
    {
        /// <summary>Longest Quest line: the bridge adds "#999," and the board takes 63 characters.</summary>
        public const int MaxQuestLine = 58;

        /// <summary>
        /// Longest STATE,… or INFO,… report for the laptop's operator app. The bridge keeps these (they never reach
        /// the board), so they may be longer than a board line.
        /// </summary>
        public const int MaxReportLine = 255;

        /// <summary>The longest line <paramref name="line"/> may be: reports for the bridge, or lines for the board.</summary>
        public static int MaxLength(string line) =>
            line.StartsWith("STATE,", StringComparison.Ordinal) || line.StartsWith("INFO,", StringComparison.Ordinal) ? MaxReportLine : MaxQuestLine;

        public const string BridgeUp = "BRIDGE,ARDUINO,UP";
        public const string BridgeDown = "BRIDGE,ARDUINO,DOWN";

        /// <summary>Joins fields into a line. Fields can't contain commas or line breaks.</summary>
        public static string Line(params object[] fields)
        {
            var sb = new StringBuilder();
            for (int i = 0; i < fields.Length; i++)
            {
                var f = Convert.ToString(fields[i], System.Globalization.CultureInfo.InvariantCulture) ?? "";
                if (f.IndexOf(',') >= 0 || f.IndexOf('\n') >= 0 || f.IndexOf('\r') >= 0)
                    throw new ArgumentException($"Protocol field can't contain ',' or a line break: '{f}'");
                if (i > 0) sb.Append(',');
                sb.Append(f);
            }
            if (sb.Length > MaxQuestLine)
                throw new ArgumentException($"Protocol line is {sb.Length} characters (max {MaxQuestLine}): {sb}");
            return sb.ToString();
        }

        public static string Mode(BombMode mode) => Line("MODE", mode.ToString().ToUpperInvariant());
        public static string Nav(NavIcon icon) => Line("NAV", icon.ToString().ToUpperInvariant());
        public static string Timer(int msLeft) => Line("TMR", Math.Max(0, msLeft));
        public static string TimerStop() => "TMR,STOP";
        public static string Penalty(int seconds) => Line("PEN", seconds);
        public static string Backlight(byte r, byte g, byte b) => Line("BL", r, g, b);
        public static string Strip(string pattern) => Line("STRIP", pattern);
        public static string Sound(string id) => Line("SND", id);

        // ---------- Exhibit 1: the Safe (GAMEPLAY_PLAN §4.1) ----------

        /// <summary>"SAFE,START,4" or, after a reconnect, "SAFE,START,4,37" with the digits already entered.</summary>
        public static string SafeStart(int digits, string entered = "") =>
            string.IsNullOrEmpty(entered) ? Line("SAFE", "START", digits) : Line("SAFE", "START", digits, entered);
        public static string SafeOk(int index) => Line("SAFE", "OK", index);
        /// <summary>"SAFE,HUNT": the Explorer looks for the painting hiding the safe; the buzzer's radar starts.</summary>
        public static string SafeHunt() => "SAFE,HUNT";
        /// <summary>"SAFE,NEAR,6": the radar's level, 0 (off) to 9 (right in front of the painting).</summary>
        public static string SafeNear(int level) => Line("SAFE", "NEAR", Math.Max(0, Math.Min(9, level)));
        /// <summary>"SAFE,ALARM": the Explorer touched the safe (2.5 s of alarm, red, the LEDs flashing).</summary>
        public static string SafeAlarm() => "SAFE,ALARM";
        public static string SafeBad(int index) => Line("SAFE", "BAD", index);

        /// <summary>"DIAL,7": the digit under knob A0 changed.</summary>
        public static bool TryParseDial(Message m, out int digit) => m.Is("DIAL") & m.TryInt(1, out digit) && digit >= 0 && digit <= 9;

        /// <summary>"SLOT,2": knob A1 moved to slot 2 (0-based).</summary>
        public static bool TryParseSlot(Message m, out int slot) => m.Is("SLOT") & m.TryInt(1, out slot) && slot >= 0 && slot <= 7;

        /// <summary>"SAFE,TRY,1,7": ▶ locked in 7 in slot 1.</summary>
        public static bool TryParseSafeTry(Message m, out int index, out int digit)
        {
            digit = 0;
            return m.Is("SAFE", "TRY") & m.TryInt(2, out index) && m.TryInt(3, out digit);
        }

        // ---------- Exhibit 2: the Glass Wall (GAMEPLAY_PLAN §4.2) ----------

        /// <summary>"PULSE,START,1600,6,3": the light sweeps the 16-cell bar once per 1.6 s; the zone is cells 6–8.</summary>
        public static string PulseStart(int sweepMs, int zoneStart, int zoneLength) => Line("PULSE", "START", sweepMs, zoneStart, zoneLength);
        public static string PulseSpeed(int sweepMs) => Line("PULSE", "SPEED", sweepMs);
        public static string PulseStop() => "PULSE,STOP";
        /// <summary>"HITS,1,102": row 1 of the console, "HITS 1/3 GAP1:42" (the board counts the gap down).</summary>
        public static string Hits(int hits, int gapSeconds) => Line("HITS", hits, Math.Max(0, gapSeconds));

        /// <summary>"PULSE,HIT" (true) or "PULSE,MISS" (false): a press judged on the board.</summary>
        public static bool TryParsePulse(Message m, out bool hit)
        {
            hit = m.Is("PULSE", "HIT");
            return hit || m.Is("PULSE", "MISS");
        }

        // ---------- Exhibit 3: the Alternating Sequence (GAMEPLAY_PLAN §4.3) ----------

        /// <summary>"SEQ,SHOW,RBGY": memorise these colours (the LCD shows them, the backlight cycles them).</summary>
        public static string SeqShow(string colours) => Line("SEQ", "SHOW", colours);
        public static string SeqHide() => "SEQ,HIDE";
        /// <summary>"SEQ,TURN,ARD,3,8": whose turn (VR = the Explorer, ARD = the Defuser), steps done, steps in all.</summary>
        public static string SeqTurn(bool explorer, int step, int total) => Line("SEQ", "TURN", explorer ? "VR" : "ARD", step, total);
        public static string SeqError() => "SEQ,ERR";
        public static string SeqDone() => "SEQ,DONE";

        /// <summary>"DIR,L": the Defuser entered a direction.</summary>
        public static bool TryParseDirection(Message m, out BombButton direction)
        {
            direction = default;
            return m.Is("DIR") && m[1].Length == 1 && TryButton(m[1][0], out direction);
        }

        // ---------- Exhibit 4: the Trials of Maat (GAMEPLAY_PLAN §4.4) ----------

        /// <summary>"QOPT,0,3,L,NILE": option 0 of 3 points to the left tile. Sent for each option, then QUIZ,ROW.</summary>
        public static string QuizOption(int index, int count, bool left, string text) => Line("QOPT", index, count, left ? "L" : "R", text);
        /// <summary>"QUIZ,ROW,2": row 2's options are in; the Defuser can browse them.</summary>
        public static string QuizRow(int row) => Line("QUIZ", "ROW", row);
        public static string QuizOk(int row) => Line("QUIZ", "OK", row);
        public static string QuizFall(int row) => Line("QUIZ", "FALL", row);
        /// <summary>The Maat trial's countdown: seconds left (0: none).</summary>
        public static string QuizTime(int seconds) => Line("QUIZ", "TIME", seconds);
        /// <summary>The Maat trial's countdown ran out on this row.</summary>
        public static string QuizTimeUp(int row) => Line("QUIZ", "TOUT", row);

        /// <summary>"QUIZ,PICK,1": ▶ on option 1.</summary>
        public static bool TryParseQuizPick(Message m, out int option) => m.Is("QUIZ", "PICK") & m.TryInt(2, out option);

        // ---------- Exhibit 5: the Cable Defusal (GAMEPLAY_PLAN §4.5) ----------

        /// <summary>"CODE,START,3,4": segments of 3 digits, 4 of them. Followed by CODE,CLUE for cables already out.</summary>
        public static string CodeStart(int length, int count) => Line("CODE", "START", length, count);
        /// <summary>"CODE,OK,2,PAW,3": the segment opened cable 2 (1–4); its clue, the paw → socket III, shows for 5 s.</summary>
        /// <summary>A riddle for the LCD ("TOP|BOTTOM"): upper case, no commas, at most 16 + 1 + 10 characters.</summary>
        static string Clean(string hint) { var h = (hint ?? "").ToUpperInvariant().Replace(",", " "); return h.Length > 27 ? h.Substring(0, 27) : h; }
        public static string CodeOk(int cable, string hint, int socket) => Line("CODE", "OK", cable + 1, Clean(hint), socket + 1);
        /// <summary>A clue the console keeps for recall without showing it (resent after a reconnect).</summary>
        public static string CodeClue(int cable, string hint, int socket) => Line("CODE", "CLUE", cable + 1, Clean(hint), socket + 1);
        public static string CodeBad() => Line("CODE", "BAD");
        /// <summary>"CODE,IN,2": cable 2 is plugged into the right socket.</summary>
        public static string CodeIn(int cable) => Line("CODE", "IN", cable + 1);
        /// <summary>The Explorer let go of a cable (or it popped out of a wrong socket): its hint leaves the LCD.</summary>
        public static string CodeDrop(int cable) => Line("CODE", "DROP", cable + 1);

        public static char ButtonChar(BombButton b) => "ULRD"[(int)b];

        public static bool TryButton(char c, out BombButton button)
        {
            int i = "ULRD".IndexOf(c);
            button = (BombButton)Math.Max(i, 0);
            return i >= 0;
        }

        /// <summary>"BTN,U,1" → Up, pressed.</summary>
        public static bool TryParseButton(Message m, out BombButton button, out bool down)
        {
            button = default;
            down = false;
            if (!m.Is("BTN") || m.Count < 3 || m[1].Length != 1 || !TryButton(m[1][0], out button)) return false;
            down = m[2] == "1";
            return m[2] == "1" || m[2] == "0";
        }

        /// <summary>"OP,SKIP", "OP,TIME,+60", "OP,GOTO,3", "OP,DIFF,EASY", "OP,SOLVE", …</summary>
        public static bool TryParseOperator(Message m, out OperatorCommand command)
        {
            command = default;
            if (!m.Is("OP") || m.Count < 2) return false;
            switch (m[1])
            {
                case "SKIP": command = new OperatorCommand(OperatorKind.Skip); return true;
                case "PAUSE": command = new OperatorCommand(OperatorKind.Pause); return true;
                case "RESUME": command = new OperatorCommand(OperatorKind.Resume); return true;
                case "RESTART": command = new OperatorCommand(OperatorKind.Restart); return true;
                case "ENTER": command = new OperatorCommand(OperatorKind.Enter); return true;
                case "POKE" when m[2].Length > 0: command = new OperatorCommand(OperatorKind.Poke, 0, m[2]); return true;
                case "TIME" when m.TryInt(2, out var s) && s != 0: command = new OperatorCommand(OperatorKind.Time, s); return true;
                case "GOTO" when m.TryInt(2, out var n) && n >= 1 && n <= 5: command = new OperatorCommand(OperatorKind.Goto, n, m.Count > 3 && m[3] == "KEY" ? "KEY" : null); return true;
                case "DIFF" when m[2] == "EASY" || m[2] == "NORMAL" || m[2] == "HARD": command = new OperatorCommand(OperatorKind.Difficulty, 0, m[2]); return true;
                case "SOLVE": command = new OperatorCommand(OperatorKind.Solve); return true;
                default: return false;
            }
        }
    }

    /// <summary>
    /// Bytes → lines, like the bridge's LineFramer: '\n' ends a line, '\r' is dropped, empty lines are skipped,
    /// and lines over 63 characters are thrown away.
    /// </summary>
    public sealed class LineSplitter
    {
        public const int MaxLine = 63;
        readonly StringBuilder _current = new StringBuilder();
        bool _overflow;

        public void Push(byte[] data, int count, List<string> lines)
        {
            for (int i = 0; i < count; i++)
            {
                char c = (char)data[i];
                if (c == '\n')
                {
                    if (!_overflow && _current.Length > 0) lines.Add(_current.ToString());
                    _current.Clear();
                    _overflow = false;
                }
                else if (c == '\r' || _overflow) { }
                else if (_current.Length >= MaxLine) { _overflow = true; _current.Clear(); }
                else _current.Append(c);
            }
        }
    }
}
