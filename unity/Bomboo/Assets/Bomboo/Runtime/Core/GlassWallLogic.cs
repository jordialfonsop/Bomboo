using System;

namespace Bomboo.Core
{
    /// <summary>
    /// Exhibit 2, the Glass Wall (GAMEPLAY_PLAN §4.2). The Defuser times a light sweeping along the console's bar
    /// (judged on the Arduino: PULSE,HIT / PULSE,MISS); each hit puts a sphere on the dispenser (2 at most). The
    /// Explorer throws them like a basketball into a nest sliding along the top of a glass case (faster with
    /// the difficulty): 3 balls in the nest open the case. The nest is open for 2 minutes from the key opening
    /// the wing and its mouth narrows over the last 20 s; when it closes, the balls caught so far are lost and it
    /// reopens 5 s later with the hits back to 0. Misses cost no time.
    /// </summary>
    public sealed class GlassWallLogic
    {
        public enum Phase { NotStarted, Open, Closed, Solved }
        public enum Event { None, GapClosed, GapReopened }
        public enum ButtonResult { Ignored, Counted, Solved }

        public const int HitsNeeded = 3;
        public const int MaxWaiting = 2;
        public const float WindowSeconds = 120f;
        public const float NarrowSeconds = 20f;
        public const float ResetSeconds = 5f;
        public const float FullGap = 0.25f;

        /// <summary>The console's bar: 16 LCD cells (a board with the strip scales these positions).</summary>
        public const int Track = 16;
        public const int ZoneLength = 3;
        /// <summary>One end-to-end pass of the light on the LCD bar, after 0, 1 and 2 button hits (GAMEPLAY_PLAN §4.2:
        /// the strip's 0.9 / 0.7 / 0.55 s, slowed for the LCD's blurry pixels).</summary>
        static readonly int[] LcdSweepMs = { 1600, 1300, 1050 };

        public Phase State { get; private set; } = Phase.NotStarted;
        public int Hits { get; private set; }
        public int Waiting { get; private set; }
        public int PulseHits { get; private set; }
        public int Misses { get; private set; }
        public float WindowLeft { get; private set; } = WindowSeconds;
        public int ZoneStart { get; }
        /// <summary>Seconds for the nest on top of the glass case to slide from one end to the other and back.</summary>
        public float NestPeriod { get; }
        readonly float _speed;
        float _resetLeft;

        public GlassWallLogic(int seed, Difficulty difficulty = Difficulty.Normal)
        {
            // Away from the ends, where the light lingers as it turns.
            ZoneStart = SeededRandom.For(seed, ExhibitId.GlassWall).Range(3, Track - ZoneLength - 3 + 1);
            _speed = difficulty == Difficulty.Easy ? 1.25f : difficulty == Difficulty.Hard ? 0.8f : 1f;
            NestPeriod = difficulty == Difficulty.Easy ? 6f : difficulty == Difficulty.Hard ? 2.8f : 4f;
        }

        public bool Solved => State == Phase.Solved;
        public int SweepMs => (int)(LcdSweepMs[Math.Min(Hits, LcdSweepMs.Length - 1)] * _speed);
        /// <summary>Whole seconds of the gap left, for the console's "GAP1:42".</summary>
        public int GapSeconds => State == Phase.Open ? (int)Math.Ceiling(WindowLeft) : 0;

        /// <summary>The gap's width in metres: full, narrowing over the last 20 s, shut while closed, gone once solved.</summary>
        public float GapWidth
        {
            get
            {
                switch (State)
                {
                    case Phase.Closed: return 0f;
                    case Phase.Open: return WindowLeft >= NarrowSeconds ? FullGap : FullGap * WindowLeft / NarrowSeconds;
                    default: return FullGap;
                }
            }
        }

        /// <summary>The Explorer entered the wing: the gap opens and its 2 minutes start.</summary>
        public void Start()
        {
            if (State != Phase.NotStarted) return;
            State = Phase.Open;
            WindowLeft = WindowSeconds;
        }

        /// <summary>Advances the gap's clock (not while the run is paused).</summary>
        public Event Tick(float dt)
        {
            if (State == Phase.Open)
            {
                WindowLeft = Math.Max(0f, WindowLeft - dt);
                if (WindowLeft > 0f) return Event.None;
                State = Phase.Closed;
                _resetLeft = ResetSeconds;
                return Event.GapClosed;
            }
            if (State == Phase.Closed)
            {
                _resetLeft -= dt;
                if (_resetLeft > 0f) return Event.None;
                State = Phase.Open;
                Hits = 0;
                WindowLeft = WindowSeconds;
                return Event.GapReopened;
            }
            return Event.None;
        }

        /// <summary>PULSE,HIT: true if a sphere should appear (fewer than 2 are waiting and the wall's still up).</summary>
        public bool PulseHit()
        {
            if (State == Phase.Solved || State == Phase.NotStarted) return false;
            PulseHits++;
            if (Waiting >= MaxWaiting) return false;
            Waiting++;
            return true;
        }

        public void PulseMiss() => Misses++;

        /// <summary>The Explorer took a sphere from the dispenser (or it was cleared).</summary>
        public void SphereTaken() { if (Waiting > 0) Waiting--; }

        /// <summary>A thrown sphere hit the red button. Only counts while the gap is open.</summary>
        public ButtonResult ButtonHit()
        {
            if (State != Phase.Open) return ButtonResult.Ignored;
            Hits++;
            if (Hits < HitsNeeded) return ButtonResult.Counted;
            State = Phase.Solved;
            return ButtonResult.Solved;
        }
    }
}
