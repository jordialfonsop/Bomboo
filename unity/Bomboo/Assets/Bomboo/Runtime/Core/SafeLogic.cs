using System;
using System.Text;

namespace Bomboo.Core
{
    /// <summary>
    /// Exhibit 1, the Safe (GAMEPLAY_PLAN §4.1): a combination of digits 0–9 made from the run's seed, no digit
    /// repeated next to itself. The Defuser has two knobs: knob A0 sets the digit, knob A1 picks the slot; ▶ locks
    /// the digit into that slot. Slots can be opened in any order. The Explorer sees a lamp that glows green when
    /// the dial is on the right digit for the selected slot. Right → the slot opens; wrong → −15 s.
    /// </summary>
    public sealed class SafeLogic
    {
        public enum TryResult { Correct, Wrong, Ignored }

        public const int DefaultLength = 4;

        public int[] Combination { get; }
        /// <summary>Per slot: already opened.</summary>
        public bool[] Open { get; }
        /// <summary>How many slots are open.</summary>
        public int Entered { get; private set; }
        public int Errors { get; private set; }
        public bool Solved => Entered >= Combination.Length;
        /// <summary>The digit the dial shows now (from DIAL), or -1 before the first.</summary>
        public int Dial { get; private set; } = -1;
        /// <summary>The slot knob A1 is on (from SLOT).</summary>
        public int Slot { get; private set; }
        /// <summary>The Explorer's lock lamp: green while the dial is on the right digit for the selected, closed slot.</summary>
        public bool LampGreen => !Solved && !Open[Slot] && Dial == Combination[Slot];

        public SafeLogic(int seed, int length = DefaultLength)
        {
            if (length < 1 || length > 8) throw new ArgumentOutOfRangeException(nameof(length));
            var rng = SeededRandom.For(seed, ExhibitId.Safe);
            Combination = new int[length];
            Open = new bool[length];
            for (int i = 0; i < length; i++)
            {
                int d;
                do d = rng.Next(10); while (i > 0 && d == Combination[i - 1]);
                Combination[i] = d;
            }
        }

        public void SetDial(int digit)
        {
            if (digit >= 0 && digit <= 9) Dial = digit;
        }

        public void SetSlot(int slot)
        {
            if (slot >= 0 && slot < Combination.Length) Slot = slot;
        }

        /// <summary>
        /// ▶ on the console locked in <paramref name="digit"/> in slot <paramref name="slot"/>. A try for a slot that's
        /// already open (a late or repeated message) is ignored.
        /// </summary>
        public TryResult Try(int slot, int digit)
        {
            if (Solved || slot < 0 || slot >= Combination.Length || Open[slot] || digit < 0 || digit > 9) return TryResult.Ignored;
            if (digit == Combination[slot]) { Open[slot] = true; Entered++; return TryResult.Correct; }
            Errors++;
            return TryResult.Wrong;
        }

        /// <summary>Per slot its digit once open, else '_', e.g. "3__8" (sent to the console after a reconnect).</summary>
        public string EnteredDigits()
        {
            var sb = new StringBuilder();
            for (int i = 0; i < Combination.Length; i++) sb.Append(Open[i] ? (char)('0' + Combination[i]) : '_');
            return Entered == 0 ? "" : sb.ToString();
        }

        /// <summary>For the debug page and the operator: "3[7]08" with the selected slot marked.</summary>
        public override string ToString()
        {
            var sb = new StringBuilder();
            for (int i = 0; i < Combination.Length; i++) sb.Append(i == Slot ? $"[{Combination[i]}]" : Combination[i].ToString());
            return sb.ToString();
        }
    }
}
