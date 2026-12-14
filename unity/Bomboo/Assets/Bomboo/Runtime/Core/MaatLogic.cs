using System;
using System.Collections.Generic;

namespace Bomboo.Core
{
    /// <summary>
    /// Exhibit 4, the Trials of Maat (GAMEPLAY_PLAN §4.4): 5 rows of paired tiles over a chasm. Each row has a
    /// question (the Explorer reads it aloud; the Defuser tilts between its two options on the LCD, one per tile).
    /// The tile on the right option's side holds; the other drops the Explorer, who starts again from row 1 with
    /// five new questions (so a fall can't be learnt by heart). No time penalty. Questions don't repeat in a run
    /// until the whole bank has been asked.
    /// </summary>
    public sealed class MaatLogic
    {
        public const int Rows = 5;
        public enum StepResult { None, Crossed, Fell }

        public sealed class Row
        {
            public MaatQuestion Question;
            /// <summary>Per option: true if it points to the left tile.</summary>
            public bool[] Left;
            public bool SolidLeft => Left[Question.correct];
        }

        /// <summary>The live row (0–4), or 5 once every row is crossed.</summary>
        public int Current { get; private set; }
        public Row Live => Current < Rows ? _rows[Current] : null;
        /// <summary>The side that holds on row <paramref name="row"/> (for a crossed row: the side the Explorer crossed on).</summary>
        public bool SolidLeftOf(int row) => _rows[row].SolidLeft;
        public bool AllCrossed => Current >= Rows;
        public int Falls { get; private set; }
        public int Asked { get; private set; }
        /// <summary>The option the Defuser submitted for the live row, or -1.</summary>
        public int Picked { get; private set; } = -1;

        readonly IReadOnlyList<MaatQuestion> _bank;
        readonly SeededRandom _rng;
        readonly Row[] _rows = new Row[Rows];
        int[] _deck;
        int _next;

        public MaatLogic(int seed, IReadOnlyList<MaatQuestion> bank)
        {
            if (bank == null || bank.Count < 2) throw new ArgumentException("The question bank needs questions.", nameof(bank));
            _bank = bank;
            _rng = SeededRandom.For(seed, ExhibitId.MaatBridge);
            Shuffle();
            for (int r = 0; r < Rows; r++) _rows[r] = MakeRow();
        }

        void Shuffle()
        {
            _deck = new int[_bank.Count];
            for (int i = 0; i < _deck.Length; i++) _deck[i] = i;
            _rng.Shuffle(_deck);
            _next = 0;
        }

        Row MakeRow()
        {
            if (_next >= _deck.Length) Shuffle();     // a very unlucky run: the bank starts over
            var q = _bank[_deck[_next++]];
            Asked++;
            // Two options, one per tile: the right answer and one wrong one from the bank's question. Option 0 is
            // the left tile's, option 1 the right tile's, so tilting the sensor one way or the other picks a side.
            int wrong = (q.correct + 1 + _rng.Next(q.options.Length - 1)) % q.options.Length;
            bool rightOnLeft = _rng.Chance(0.5);
            var two = rightOnLeft
                ? new MaatQuestion(q.text, 0, q.options[q.correct], q.options[wrong])
                : new MaatQuestion(q.text, 1, q.options[wrong], q.options[q.correct]);
            return new Row { Question = two, Left = new[] { true, false } };
        }

        /// <summary>▶ on option <paramref name="option"/> (QUIZ,PICK). Returns false if there's no such option.</summary>
        public bool Pick(int option)
        {
            if (Live == null || option < 0 || option >= Live.Question.options.Length) return false;
            Picked = option;
            return true;
        }

        /// <summary>
        /// The Explorer stands on a tile of row <paramref name="row"/>. Crossed rows hold either way; a step on any
        /// later row is judged as the live row (feet aren't tracked, so a long stride can skip a row's tiles).
        /// </summary>
        public StepResult Step(int row, bool left)
        {
            if (AllCrossed || row < Current) return StepResult.None;
            Picked = -1;
            if (left == Live.SolidLeft)
            {
                Current++;
                return StepResult.Crossed;
            }
            Falls++;
            Current = 0;
            for (int r = 0; r < Rows; r++) _rows[r] = MakeRow();
            return StepResult.Fell;
        }

        /// <summary>The trial's time ran out: back to row 1 with new questions (counts as a fall).</summary>
        public void TimeUp()
        {
            if (AllCrossed) return;
            Picked = -1;
            Falls++;
            Current = 0;
            for (int r = 0; r < Rows; r++) _rows[r] = MakeRow();
        }
    }
}
