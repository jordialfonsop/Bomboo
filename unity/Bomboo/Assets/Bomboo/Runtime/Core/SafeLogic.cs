using System;
using System.Text;

namespace Bomboo.Core
{
    /// <summary>
    /// Exhibit 1, the Safe (GAMEPLAY_PLAN §4.1): a combination of digits 0–9 made from the run's seed, no digit
    /// repeated next to itself. The Defuser dials one digit at a time and locks it in with ▶; the Explorer sees a
    /// lamp that glows green when the dial is on the right digit. Right → the next digit; wrong → −15 s and the
    /// same digit again.
    /// </summary>
    public sealed class SafeLogic
    {
        public enum TryResult { Correct, Wrong, Ignored }

        public const int DefaultLength = 4;

        public int[] Combination { get; }
        /// <summary>How many digits are already correct.</summary>
        public int Entered { get; private set; }
        public int Errors { get; private set; }
        public bool Solved => Entered >= Combination.Length;
        /// <summary>The digit the dial shows now (from DIAL), or -1 before the first.</summary>
        public int Dial { get; private set; } = -1;
        /// <summary>The Explorer's lock lamp: green while the dial is on the digit being entered.</summary>
        public bool LampGreen => !Solved && Dial == Combination[Entered];

        public SafeLogic(int seed, int length = DefaultLength)
        {
            if (length < 1 || length > 8) throw new ArgumentOutOfRangeException(nameof(length));
            var rng = SeededRandom.For(seed, ExhibitId.Safe);
            Combination = new int[length];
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

        /// <summary>
        /// ▶ on the console locked in <paramref name="digit"/> as digit <paramref name="index"/>. A try for a digit
        /// that's already done (a late or repeated message) is ignored.
        /// </summary>
        public TryResult Try(int index, int digit)
        {
            if (Solved || index != Entered || digit < 0 || digit > 9) return TryResult.Ignored;
            if (digit == Combination[index]) { Entered++; return TryResult.Correct; }
            Errors++;
            return TryResult.Wrong;
        }

        /// <summary>The digits entered so far, e.g. "37" (sent to the console after a reconnect).</summary>
        public string EnteredDigits()
        {
            var sb = new StringBuilder();
            for (int i = 0; i < Entered; i++) sb.Append((char)('0' + Combination[i]));
            return sb.ToString();
        }

        /// <summary>For the debug page and the operator: "37·51" with the current digit marked.</summary>
        public override string ToString()
        {
            var sb = new StringBuilder();
            for (int i = 0; i < Combination.Length; i++) sb.Append(i == Entered ? $"[{Combination[i]}]" : Combination[i].ToString());
            return sb.ToString();
        }
    }
}
