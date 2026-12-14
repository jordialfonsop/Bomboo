using System;
using System.Collections.Generic;

namespace Bomboo.Net
{
    /// <summary>
    /// The bomb console's QUIZ mode as the firmware runs it (firmware/BombooBomb/ModeQuiz.h), for the Editor's fake
    /// bridge and tests: QOPT lines fill the options, QUIZ,ROW makes them live; the potentiometer (A2) browses them
    /// (one band each). No button: each move to another option sends QUIZ,PICK, so the VR marker follows the LCD.
    /// </summary>
    public sealed class QuizConsole
    {
        public enum Phase { Wait, Browse, Crossed, Fell }

        public Phase State { get; private set; }
        public int Count { get; private set; }
        public int Row { get; private set; }
        public int PickedOption { get; private set; } = -1;
        readonly string[] _opts = new string[4];
        readonly bool[] _left = new bool[4];

        public void Reset() { State = Phase.Wait; Count = 0; }

        public void Option(int i, int n, bool left, string text)
        {
            if (i < 0 || i >= 4 || n < 1) return;
            Count = Math.Min(4, n);
            _opts[i] = text.Length > 12 ? text.Substring(0, 12) : text;
            _left[i] = left;
        }

        /// <summary>QUIZ,ROW: the row goes live and the option under the potentiometer is sent.</summary>
        public void Live(int row, int pot, List<string> outLines)
        {
            Row = row;
            State = Phase.Browse;
            PickedOption = OptionAt(pot);
            outLines?.Add($"QUIZ,PICK,{PickedOption}");
        }
        public void Crossed(int row) { Row = row; State = Phase.Crossed; }
        public void Fell(int row) { Row = row; State = Phase.Fell; }

        /// <summary>The option under the potentiometer (one equal band per option).</summary>
        public int OptionAt(int pot) => Count == 0 ? 0 : Math.Min(Count - 1, pot * Count / 1024);

        /// <summary>The potentiometer moved: QUIZ,PICK when it's on another option.</summary>
        public void Pot(int pot, List<string> outLines)
        {
            if (State != Phase.Browse || Count == 0) return;
            int o = OptionAt(pot);
            if (o == PickedOption) return;
            PickedOption = o;
            outLines.Add($"QUIZ,PICK,{o}");
        }

        public string[] Rows(int pot, string timer)
        {
            string top, bottom = "";
            int i = OptionAt(pot);
            switch (State)
            {
                case Phase.Browse:
                    top = $"> {(_opts[i] ?? "").PadRight(12)} {(_left[i] ? 'L' : 'R')}";
                    bottom = $"OPT{i + 1}/{Count} R{Row + 1}";
                    break;
                case Phase.Crossed: top = $"ROW {Row + 1} CROSSED!"; break;
                case Phase.Fell: top = "FELL! RESTART"; bottom = "FROM ROW 1"; break;
                default: top = "TRIALS OF MAAT"; bottom = "WAITING VR"; break;
            }
            return new[] { Fit(top), Fit(bottom.PadRight(11).Substring(0, 11) + timer) };
        }

        static string Fit(string s) => s.Length > 16 ? s.Substring(0, 16) : s.PadRight(16);
    }
}
