using System;
using System.Collections.Generic;

namespace Bomboo.Net
{
    /// <summary>
    /// The bomb console's SAFE mode as the firmware runs it (firmware/BombooBomb/ModeSafe.h), for the Editor's
    /// fake bridge and tests: the knob picks a digit (10 bands with hysteresis) and sends DIAL when it changes;
    /// ▶ sends SAFE,TRY (ignored for 400 ms after a try); SAFE,OK / SAFE,BAD come back from the Quest.
    /// </summary>
    public sealed class SafeConsole
    {
        public const int TryCooldownMs = 400;
        const int Hysteresis = 12;

        public int Digits { get; private set; }
        public string Entered { get; private set; } = "";
        public int Digit { get; private set; } = -1;
        public bool Done => Digits > 0 && Entered.Length >= Digits;
        int _tried = -1;
        long _lastTryMs = long.MinValue / 2;

        /// <summary>The knob's digit for a 0–1023 reading, keeping <paramref name="current"/> near band edges.</summary>
        public static int DigitFor(int knob, int current)
        {
            const float width = 1024f / 10;
            int d = Math.Min(9, (int)(knob / width));
            if (current < 0 || d == current) return d;
            float lo = current * width - Hysteresis, hi = (current + 1) * width + Hysteresis;
            return knob > lo && knob < hi ? current : d;
        }

        /// <summary>SAFE,START,n[,entered]: returns the DIAL line for the digit under the knob.</summary>
        public void Start(int digits, string entered, int knob, List<string> outLines)
        {
            Digits = digits;
            Entered = entered ?? "";
            _tried = -1;
            Digit = DigitFor(knob, -1);
            outLines.Add($"DIAL,{Digit}");
        }

        public void Knob(int knob, List<string> outLines)
        {
            if (Digits == 0) return;
            int d = DigitFor(knob, Digit);
            if (d == Digit) return;
            Digit = d;
            outLines.Add($"DIAL,{d}");
        }

        public void PressRight(long nowMs, List<string> outLines)
        {
            if (Digits == 0 || Done || nowMs - _lastTryMs < TryCooldownMs) return;
            _lastTryMs = nowMs;
            _tried = Digit;
            outLines.Add($"SAFE,TRY,{Entered.Length},{Digit}");
        }

        /// <summary>SAFE,OK,i / SAFE,BAD,i from the Quest. True if what's shown changed.</summary>
        public bool Result(Message m)
        {
            if (!m.TryInt(2, out var i) || i != Entered.Length) return false;
            if (m[1] == "OK") { Entered += (char)('0' + (_tried >= 0 ? _tried : Digit)); _tried = -1; return true; }
            return m[1] == "BAD";
        }

        /// <summary>The LCD (GAMEPLAY_PLAN §4.1): "SAFE   DIGIT 2/4" / "[7]  37__  " + the timer at 11–15.</summary>
        public string[] Rows(string timer)
        {
            var top = Done ? "SAFE   OPEN!" : $"SAFE   DIGIT {Entered.Length + 1}/{Digits}";
            var code = Entered.PadRight(Digits, '_');
            var bottom = $"[{(Digit < 0 ? " " : Digit.ToString())}]  {code}".PadRight(11).Substring(0, 11) + timer;
            return new[] { top.PadRight(16).Substring(0, 16), bottom.PadRight(16).Substring(0, 16) };
        }
    }
}
