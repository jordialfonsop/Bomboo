using System;
using System.Collections.Generic;

namespace Bomboo.Net
{
    /// <summary>
    /// The bomb console's SAFE mode as the firmware runs it (firmware/BombooBomb/ModeSafe.h), for the Editor's
    /// fake bridge and tests: knob A0 picks a digit (10 bands with hysteresis) and sends DIAL when it changes;
    /// knob A1 picks the slot and sends SLOT; ▶ sends SAFE,TRY,slot,digit (ignored for 400 ms after a try, and
    /// for an open slot); SAFE,OK / SAFE,BAD come back from the Quest. Slots open in any order.
    /// </summary>
    public sealed class SafeConsole
    {
        public const int TryCooldownMs = 400;
        const int Hysteresis = 12;

        public int Digits { get; private set; }
        /// <summary>Per slot: its digit once open, else '_'.</summary>
        public string Entered { get; private set; } = "";
        public int Digit { get; private set; } = -1;
        public int Slot { get; private set; }
        public bool Done => Digits > 0 && Entered.IndexOf('_') < 0;
        int _triedSlot = -1, _triedDigit = -1;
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

        int SlotFor(int knob) => Digits <= 0 ? 0 : Math.Min(Digits - 1, knob * Digits / 1024);

        /// <summary>SAFE,START,n[,entered]: returns the DIAL and SLOT lines for the two knobs.</summary>
        public void Start(int digits, string entered, int digitKnob, int slotKnob, List<string> outLines)
        {
            Digits = Math.Max(1, Math.Min(8, digits));
            var e = new char[Digits];
            for (int i = 0; i < Digits; i++) e[i] = entered != null && i < entered.Length && char.IsDigit(entered[i]) ? entered[i] : '_';
            Entered = new string(e);
            _triedSlot = _triedDigit = -1;
            Digit = DigitFor(digitKnob, -1);
            Slot = SlotFor(slotKnob);
            outLines.Add($"DIAL,{Digit}");
            outLines.Add($"SLOT,{Slot}");
        }

        public void Knob(int digitKnob, int slotKnob, List<string> outLines)
        {
            if (Digits == 0) return;
            int d = DigitFor(digitKnob, Digit);
            if (d != Digit) { Digit = d; outLines.Add($"DIAL,{d}"); }
            int s = SlotFor(slotKnob);
            if (s != Slot) { Slot = s; outLines.Add($"SLOT,{s}"); }
        }

        public void PressRight(long nowMs, List<string> outLines)
        {
            if (Digits == 0 || Done || Entered[Slot] != '_' || nowMs - _lastTryMs < TryCooldownMs) return;
            _lastTryMs = nowMs;
            _triedSlot = Slot;
            _triedDigit = Digit;
            outLines.Add($"SAFE,TRY,{Slot},{Digit}");
        }

        /// <summary>SAFE,OK,slot / SAFE,BAD,slot from the Quest. True if what's shown changed.</summary>
        public bool Result(Message m)
        {
            if (!m.TryInt(2, out var i) || i < 0 || i >= Digits || Entered[i] != '_') return false;
            if (m[1] == "OK")
            {
                var e = Entered.ToCharArray();
                e[i] = (char)('0' + (i == _triedSlot && _triedDigit >= 0 ? _triedDigit : Digit));
                Entered = new string(e);
            }
            if (i == _triedSlot) _triedSlot = _triedDigit = -1;
            return m[1] == "OK" || m[1] == "BAD";
        }

        /// <summary>The LCD (GAMEPLAY_PLAN §4.1): "SAFE   SLOT 2/4" / "[7]  3_1_  " + the timer at 11–15.</summary>
        public string[] Rows(string timer)
        {
            var top = Done ? "SAFE   OPEN!" : $"SAFE   SLOT {Slot + 1}/{Digits}";
            var bottom = $"[{(Digit < 0 ? " " : Digit.ToString())}]  {Entered}".PadRight(11).Substring(0, 11) + timer;
            return new[] { top.PadRight(16).Substring(0, 16), bottom.PadRight(16).Substring(0, 16) };
        }
    }
}
