using System.Collections.Generic;

namespace Bomboo.Net
{
    /// <summary>
    /// What the bomb console has, from its HELLO (e.g. "HELLO,BOMBOO,2,LCD:RGB,POT:1,BTN:4,STRIP:30,BUZ"), and how
    /// that compares with what the GDD needs (STRUCTURE_PLAN §3.4). Missing parts never block play: each exhibit
    /// has a fallback, and the operator sees a warning.
    /// </summary>
    public sealed class BoardCapabilities
    {
        /// <summary>The firmware the game is written for.</summary>
        public const string GameFirmware = "2";
        public const int GddButtons = 4;

        public string Firmware { get; private set; } = "";
        public bool HasLcd { get; private set; }
        public bool LcdRgb { get; private set; }
        public bool HasKnob { get; private set; }
        public int Buttons { get; private set; }
        public int StripLeds { get; private set; }
        public bool HasBuzzer { get; private set; }
        /// <summary>The bridge's --virtual board, or the Editor's fake bridge.</summary>
        public bool IsVirtual { get; private set; }
        public string Hello { get; private set; } = "";

        public bool HasStrip => StripLeds > 0;
        /// <summary>Fewer than 4 buttons: directions come from the knob, and ▶ confirms.</summary>
        public bool DirectionsFromKnob => Buttons < GddButtons;

        public static bool TryParse(string hello, out BoardCapabilities caps)
        {
            caps = null;
            var m = new Message(hello);
            if (!m.Is("HELLO", "BOMBOO") || m.Count < 3) return false;
            caps = new BoardCapabilities { Firmware = m[2], Hello = hello };
            for (int i = 3; i < m.Count; i++)
            {
                var f = m[i];
                int colon = f.IndexOf(':');
                var name = colon < 0 ? f : f.Substring(0, colon);
                var value = colon < 0 ? "" : f.Substring(colon + 1);
                int.TryParse(value, out var n);
                switch (name)
                {
                    case "LCD": caps.HasLcd = true; caps.LcdRgb = value == "RGB"; break;
                    case "POT": caps.HasKnob = n > 0; break;
                    case "BTN": caps.Buttons = n; break;
                    case "STRIP": caps.StripLeds = n; break;
                    case "BUZ": caps.HasBuzzer = true; break;
                    case "VIRTUAL": caps.IsVirtual = true; break;
                }
            }
            return true;
        }

        /// <summary>Problems to show the operator in the connection panel. Empty when the board matches the GDD.</summary>
        public List<string> Warnings()
        {
            var w = new List<string>();
            if (Firmware != GameFirmware) w.Add($"Firmware '{Firmware}' isn't the game firmware (v{GameFirmware}): upload firmware/BombooBomb.");
            if (!HasLcd) w.Add("No LCD reported: the Defuser can't see anything. Check the LCD cable.");
            if (!HasKnob) w.Add("No knob reported. Check the potentiometer cable.");
            if (Buttons < 2) w.Add($"Only {Buttons} button(s): the exhibits need at least 2 (◀ ▶).");
            else if (Buttons < GddButtons) w.Add($"{Buttons} buttons instead of {GddButtons}: directions are picked with the knob and ▶ confirms. Fitting 2 more Grove buttons removes this.");
            if (!HasStrip) w.Add("No LED strip: the timing bar runs on the LCD instead (slower sweep). A Grove WS2813 strip removes this.");
            if (IsVirtual) w.Add("Virtual bomb console (bridge --virtual or the Editor's fake bridge), not the real board.");
            return w;
        }

        public override string ToString() => Hello;
    }
}
