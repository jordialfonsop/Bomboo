using System;
using System.Collections.Generic;
using System.Text;

namespace Bomboo.Net
{
    /// <summary>
    /// The bomb console's SEQ mode as the firmware runs it (firmware/BombooBomb/ModeSeq.h), for the Editor's fake
    /// bridge and tests. SEQ,SHOW shows the colours to memorise; after SEQ,HIDE every entry is sent as DIR (in
    /// either turn, so the Quest can catch out-of-turn ones), 400 ms apart at most. With 4 buttons each press is a
    /// direction; with 2 the knob picks one (shown in [ ]) and ▶ enters it.
    /// </summary>
    public sealed class SeqConsole
    {
        public enum Phase { Wait, Show, Exec, Error, Done }
        public const int LockoutMs = 400;
        const string Dirs = "ULRD";

        public Phase State { get; private set; }
        public string Colours { get; private set; } = "";
        public bool VrTurn { get; private set; } = true;
        public int Step { get; private set; }
        public int Total { get; private set; }
        public int Buttons { get; set; } = 4;
        long _lastEntry = long.MinValue / 2;

        public void Reset() { State = Phase.Wait; Colours = ""; }
        public void Show(string colours) { Colours = colours.Length > 8 ? colours.Substring(0, 8) : colours; State = Phase.Show; }
        public void Hide() { State = Phase.Exec; VrTurn = true; Step = 0; Total = 0; }

        public void Turn(bool vr, int step, int total)
        {
            if (State != Phase.Exec) Hide();
            VrTurn = vr;
            Step = step;
            Total = total;
        }

        public void Error() => State = Phase.Error;
        public void Done() => State = Phase.Done;

        /// <summary>The direction the knob picks (4 bands, as Dial with 4 bands).</summary>
        public static int KnobDirection(int knob) => Math.Min(3, knob * 4 / 1024);

        public void Press(BombButton button, int knob, long nowMs, List<string> outLines)
        {
            if (State != Phase.Exec || VrTurn) return;   // the Explorer's turn: the buttons do nothing
            int dir;
            if (Buttons >= 4) dir = (int)button;
            else if (button == BombButton.Right) dir = KnobDirection(knob);
            else return;
            if (nowMs - _lastEntry < LockoutMs) return;
            _lastEntry = nowMs;
            outLines.Add($"DIR,{Dirs[dir]}");
        }

        /// <summary>The LCD (glyphs shown as '#', like the bridge's readback); the timer goes in at 11–15.</summary>
        public string[] Rows(int knob, string timer)
        {
            string top, bottom;
            switch (State)
            {
                case Phase.Show:
                    bool shortNames = Colours.Length * 4 - 1 > 16;
                    var sb = new StringBuilder();
                    for (int i = 0; i < Colours.Length; i++)
                    {
                        var name = Colours[i] == 'R' ? "RED" : Colours[i] == 'B' ? "BLU" : Colours[i] == 'G' ? "GRN" : Colours[i] == 'Y' ? "YEL" : "???";
                        sb.Append(shortNames ? name.Substring(0, 2) : name);
                        if (i + 1 < Colours.Length) sb.Append(' ');
                    }
                    top = sb.ToString();
                    bottom = "MEMORISE!";
                    break;
                case Phase.Exec:
                    top = (VrTurn ? "VR'S TURN" : "YOUR TURN").PadRight(11) + (Total > 0 ? $"{Step + 1}/{Total}" : "");
                    if (VrTurn) { bottom = "WAIT..."; break; }
                    var row = " # # # #".PadRight(11).ToCharArray();
                    if (Buttons < 4) { int d = KnobDirection(knob); row[d * 2] = '['; row[d * 2 + 2] = ']'; }
                    bottom = new string(row);
                    break;
                case Phase.Error: top = "WRONG! RESTART"; bottom = ""; break;
                case Phase.Done: top = "SEQUENCE DONE!"; bottom = ""; break;
                default: top = "THE SEQUENCE"; bottom = "GET READY"; break;
            }
            return new[] { Fit(top), Fit(bottom.PadRight(11).Substring(0, 11) + timer) };
        }

        static string Fit(string s) => s.Length > 16 ? s.Substring(0, 16) : s.PadRight(16);
    }
}
