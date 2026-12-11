using System;
using System.Collections.Generic;

namespace Bomboo.Net
{
    /// <summary>
    /// The bomb console's QUIZ mode as the firmware runs it (firmware/BombooBomb/ModeQuiz.h), for the Editor's fake
    /// bridge and tests: QOPT lines fill the options, QUIZ,ROW makes them live; the knob browses them (one band
    /// each) and ▶ sends QUIZ,PICK (400 ms lockout), after which the LCD says which way to go.
    /// </summary>
    public sealed class QuizConsole
    {
        public enum Phase { Wait, Browse, Picked, Crossed, Fell }
        public const int LockoutMs = 400;

        public Phase State { get; private set; }
        public int Count { get; private set; }
        public int Row { get; private set; }
        public int PickedOption { get; private set; } = -1;
        readonly string[] _opts = new string[4];
        readonly bool[] _left = new bool[4];
        long _lastPick = long.MinValue / 2;
        int _pickedAtBand = -1;

        public void Reset() { State = Phase.Wait; Count = 0; }

        public void Option(int i, int n, bool left, string text)
        {
            if (i < 0 || i >= 4 || n < 1) return;
            Count = Math.Min(4, n);
            _opts[i] = text.Length > 12 ? text.Substring(0, 12) : text;
            _left[i] = left;
        }

        public void Live(int row) { Row = row; State = Phase.Browse; }
        public void Crossed(int row) { Row = row; State = Phase.Crossed; }
        public void Fell(int row) { Row = row; State = Phase.Fell; }

        /// <summary>The option under the knob (one equal band per option).</summary>
        public int OptionAt(int knob) => Count == 0 ? 0 : Math.Min(Count - 1, knob * Count / 1024);

        public void Press(BombButton button, int knob, long nowMs, List<string> outLines)
        {
            if (button != BombButton.Right || (State != Phase.Browse && State != Phase.Picked) || Count == 0) return;
            if (nowMs - _lastPick < LockoutMs) return;
            _lastPick = nowMs;
            PickedOption = OptionAt(knob);
            _pickedAtBand = PickedOption;
            State = Phase.Picked;
            outLines.Add($"QUIZ,PICK,{PickedOption}");
        }

        public string[] Rows(int knob, string timer)
        {
            string top, bottom = "";
            int i = OptionAt(knob);
            if (State == Phase.Picked && i != _pickedAtBand) State = Phase.Browse;   // the knob moved on
            switch (State)
            {
                case Phase.Browse:
                case Phase.Picked:
                    top = State == Phase.Picked ? (_left[PickedOption] ? "GO LEFT!" : "GO RIGHT!") : $"> {(_opts[i] ?? "").PadRight(12)} {(_left[i] ? 'L' : 'R')}";
                    bottom = $"OPT{i + 1}/{Count} R{Row + 1}";
                    break;
                case Phase.Crossed: top = $"ROW {Row + 1} CROSSED!"; break;
                case Phase.Fell: top = "FELL! NEW Q SOON"; break;
                default: top = "TRIALS OF MAAT"; bottom = "GET READY"; break;
            }
            return new[] { Fit(top), Fit(bottom.PadRight(11).Substring(0, 11) + timer) };
        }

        static string Fit(string s) => s.Length > 16 ? s.Substring(0, 16) : s.PadRight(16);
    }
}
