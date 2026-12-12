using System;
using System.Collections.Generic;

namespace Bomboo.Bridge.Relay
{
    /// <summary>
    /// A copy of unity/…/Runtime/Net/CodeConsole.cs for the virtual board (keep the two in step; the conformance
    /// script checks both against the firmware). Buttons are 'U', 'L', 'R', 'D'.
    /// The bomb console's CODE mode as the firmware runs it (firmware/BombooBomb/ModeCode.h), for the Editor's fake
    /// bridge and tests: the knob picks a digit, ▶ adds it, ◀ deletes one; the last digit sends CODE,TRY. CODE,OK
    /// shows a clue for 5 s; ◀ with nothing entered (any button once all cables are out) shows the clues again.
    /// </summary>
    public sealed class CodeConsole
    {
        public const int ClueMs = 5000, BadMs = 1500, WaitMs = 2000, Cables = 4;
        static readonly string[] Roman = { "I", "II", "III", "IV" };

        public int Length { get; private set; }
        public int Count { get; private set; }
        public int Out { get; private set; }
        public int In { get; private set; }
        public string Entered { get; private set; } = "";
        readonly string?[] _emblem = new string?[Cables];
        readonly int[] _socket = { -1, -1, -1, -1 };
        int _shown = -1;
        bool _recalled, _waiting;
        long _shownAt, _badAt = long.MinValue / 2, _sentAt;

        public void Reset()
        {
            Length = Count = Out = In = 0;
            Entered = "";
            _shown = -1;
            _waiting = false;
            _badAt = long.MinValue / 2;
            for (int i = 0; i < Cables; i++) { _socket[i] = -1; _emblem[i] = null; }
        }

        public void Start(int length, int count)
        {
            Reset();
            Length = Math.Max(1, Math.Min(6, length));
            Count = Math.Max(1, Math.Min(Cables, count));
        }

        public void Clue(int cable, string emblem, int socket, bool show, long nowMs)
        {
            if (cable < 1 || cable > Cables || socket < 1 || socket > 4) return;
            int i = cable - 1;
            if (_socket[i] < 0) Out++;
            _emblem[i] = emblem;
            _socket[i] = socket - 1;
            if (!show) return;
            _shown = i; _recalled = false; _shownAt = nowMs; Entered = ""; _waiting = false; _badAt = long.MinValue / 2;
        }

        public void Bad(long nowMs) { _badAt = nowMs; _shown = -1; Entered = ""; _waiting = false; }
        public void Plugged(int cable) { if (cable >= 1 && cable <= Cables && In < Cables) { In++; _shown = -1; } }

        void Recall(long nowMs)
        {
            if (Out == 0) return;
            for (int k = 1; k <= Cables; k++)
            {
                int i = ((_shown + k) % Cables + Cables) % Cables;
                if (_socket[i] >= 0) { _shown = i; _recalled = true; _shownAt = nowMs; return; }
            }
        }

        /// <summary>The digit under the knob (10 bands, as the Safe; no hysteresis here).</summary>
        public static int DigitAt(int knob) => Math.Min(9, knob * 10 / 1024);

        public void Press(char button, int knob, long nowMs, List<string> outLines)
        {
            if (Length == 0) return;
            if (_waiting && nowMs - _sentAt < WaitMs) return;
            _waiting = false;
            if (Out >= Count || (button == 'L' && Entered.Length == 0)) { Recall(nowMs); return; }
            _shown = -1;
            if (button == 'L') { Entered = Entered.Substring(0, Entered.Length - 1); return; }
            if (button != 'R') return;
            Entered += (char)('0' + DigitAt(knob));
            if (Entered.Length < Length) return;
            outLines.Add($"CODE,TRY,{Entered}");
            _waiting = true;
            _sentAt = nowMs;
        }

        /// <summary>The two rows; a glyph (the emblem) shows as '#', as the conformance script reads it.</summary>
        public string[] Rows(int knob, long nowMs, string timer)
        {
            if (Length == 0) return new[] { Fit("CABLE DEFUSAL"), Fit("GET READY".PadRight(11) + timer) };
            if (_shown >= 0 && nowMs - _shownAt < ClueMs)
                return new[] { Fit($"# {_emblem[_shown]} -> {Roman[_socket[_shown]]}"),
                               Fit((_recalled ? $"CLUE {_shown + 1}/{Cables}" : $"CABLE{_shown + 1} OUT").PadRight(11) + timer) };
            if (nowMs - _badAt < BadMs) return new[] { Fit("WRONG SEGMENT!"), Fit(new string(' ', 11) + timer) };
            if (Out >= Count) return new[] { Fit("PLUG IN CABLES"), Fit($"IN {In}/{Count}".PadRight(11) + timer) };
            var slots = Entered.PadRight(Length, '_');
            return new[] { Fit($"SEGMENT {Out + 1} OF {Count}"), Fit($"[{DigitAt(knob)}]  {slots}".PadRight(11) + timer) };
        }

        static string Fit(string s) => s.Length > 16 ? s.Substring(0, 16) : s.PadRight(16);
    }
}
