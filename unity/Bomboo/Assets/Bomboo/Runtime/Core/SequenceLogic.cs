using System.Text;

namespace Bomboo.Core
{
    /// <summary>
    /// Exhibit 3, the Alternating Sequence (GAMEPLAY_PLAN §4.3). The Explorer's monolith shows a direction
    /// sequence; the Defuser's LCD shows a colour sequence (lengths 3/4/5 for Easy/Normal/Hard). Both memorise,
    /// the Explorer pokes the eye stone to hide them, then they alternate: colour 1 (the Explorer pokes a stone),
    /// direction 1 (the Defuser), colour 2, … A wrong step or acting out of turn costs −15 s and goes back to
    /// Memorise with the same sequences (Hard: new ones).
    /// </summary>
    public sealed class SequenceLogic
    {
        public enum Phase { Memorise, Execute, Solved }
        public enum StepResult { Ignored, Correct, Wrong, OutOfTurn, Solved }

        public const string ColourLetters = "RBGY";
        public const string DirectionLetters = "ULRD";

        public Phase State { get; private set; } = Phase.Memorise;
        public int Length { get; }
        /// <summary>Indices into <see cref="ColourLetters"/>.</summary>
        public int[] Colours { get; private set; }
        /// <summary>Indices into <see cref="DirectionLetters"/> (the same order as BombButton).</summary>
        public int[] Directions { get; private set; }
        /// <summary>Steps done in the current attempt: even steps are colours (the Explorer), odd ones directions.</summary>
        public int Step { get; private set; }
        public int Total => Length * 2;
        public int Errors { get; private set; }
        public bool ExplorersTurn => State == Phase.Execute && Step % 2 == 0;
        public bool Solved => State == Phase.Solved;

        readonly SeededRandom _rng;
        readonly bool _newOnError;

        public SequenceLogic(int seed, Difficulty difficulty = Difficulty.Normal)
        {
            Length = difficulty == Difficulty.Easy ? 3 : difficulty == Difficulty.Hard ? 5 : 4;
            _newOnError = difficulty == Difficulty.Hard;
            _rng = SeededRandom.For(seed, ExhibitId.Monolith);
            Generate();
        }

        void Generate()
        {
            Colours = new int[Length];
            Directions = new int[Length];
            for (int i = 0; i < Length; i++)
            {
                Colours[i] = _rng.Next(4);      // repeats allowed (GAMEPLAY_PLAN §4.3)
                Directions[i] = _rng.Next(4);
            }
        }

        /// <summary>"RBGY": the colours for SEQ,SHOW.</summary>
        public string ColourCode()
        {
            var sb = new StringBuilder();
            foreach (var c in Colours) sb.Append(ColourLetters[c]);
            return sb.ToString();
        }

        public string DirectionCode()
        {
            var sb = new StringBuilder();
            foreach (var d in Directions) sb.Append(DirectionLetters[d]);
            return sb.ToString();
        }

        /// <summary>The Explorer poked the eye stone: the sequences hide and the turns start.</summary>
        public bool Hide()
        {
            if (State != Phase.Memorise) return false;
            State = Phase.Execute;
            Step = 0;
            return true;
        }

        /// <summary>The Explorer poked colour stone <paramref name="colour"/> (0–3: R, B, G, Y).</summary>
        public StepResult PokeColour(int colour) => Take(true, colour);

        /// <summary>The Defuser entered direction <paramref name="direction"/> (0–3: U, L, R, D).</summary>
        public StepResult EnterDirection(int direction) => Take(false, direction);

        StepResult Take(bool explorer, int value)
        {
            if (State != Phase.Execute) return StepResult.Ignored;   // memorising: inputs don't count
            if (explorer != ExplorersTurn) return StepResult.OutOfTurn;   // not their turn: ignored (no penalty)
            int expected = explorer ? Colours[Step / 2] : Directions[Step / 2];
            if (value != expected) return Fail(StepResult.Wrong);
            Step++;
            if (Step < Total) return StepResult.Correct;
            State = Phase.Solved;
            return StepResult.Solved;
        }

        StepResult Fail(StepResult why)
        {
            Errors++;
            State = Phase.Memorise;
            Step = 0;
            if (_newOnError) Generate();
            return why;
        }
    }
}
