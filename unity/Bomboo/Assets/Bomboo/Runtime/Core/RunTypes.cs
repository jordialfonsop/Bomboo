using System;
using Bomboo.Net;

namespace Bomboo.Core
{
    /// <summary>The run's states (GAMEPLAY_PLAN §1). PAUSED is not a phase: any phase from INTRO on can be paused.</summary>
    public enum RunPhase { Connecting, Lobby, Intro, Exhibit, Defused, Exploded, Results }

    /// <summary>The five exhibits, in play order (GAMEPLAY_PLAN §4).</summary>
    public enum ExhibitId { Safe, GlassWall, Monolith, MaatBridge, Finale }

    public enum Difficulty { Easy, Normal, Hard }

    /// <summary>Why the run is paused. Several can hold at once; the run resumes when none is left.</summary>
    [Flags]
    public enum PauseReason
    {
        None = 0,
        Operator = 1,
        LaptopLost = 2,
        BombConsoleLost = 4,
        HeadsetOff = 8,
        /// <summary>The Explorer paused from the wrist menu.</summary>
        Explorer = 16,
    }

    public static class Exhibits
    {
        public static readonly ExhibitId[] Order =
            { ExhibitId.Safe, ExhibitId.GlassWall, ExhibitId.Monolith, ExhibitId.MaatBridge, ExhibitId.Finale };

        /// <summary>The LCD icon that leads to each exhibit's wing (GAMEPLAY_PLAN §1).</summary>
        public static NavIcon Icon(ExhibitId id)
        {
            switch (id)
            {
                case ExhibitId.Safe: return NavIcon.Frame;
                case ExhibitId.GlassWall: return NavIcon.Paw;
                case ExhibitId.Monolith: return NavIcon.Fossil;
                case ExhibitId.MaatBridge: return NavIcon.Pyramid;
                default: return NavIcon.Bomb;
            }
        }

        /// <summary>The firmware mode each exhibit runs (GAMEPLAY_PLAN §5).</summary>
        public static BombMode Mode(ExhibitId id)
        {
            switch (id)
            {
                case ExhibitId.Safe: return BombMode.Safe;
                case ExhibitId.GlassWall: return BombMode.Pulse;
                case ExhibitId.Monolith: return BombMode.Seq;
                case ExhibitId.MaatBridge: return BombMode.Quiz;
                default: return BombMode.Code;
            }
        }

        /// <summary>The wing's name as the museum shows it (GDD).</summary>
        public static string Wing(ExhibitId id)
        {
            switch (id)
            {
                case ExhibitId.Safe: return "Renaissance Art";
                case ExhibitId.GlassWall: return "Natural History";
                case ExhibitId.Monolith: return "Prehistory";
                case ExhibitId.MaatBridge: return "Ancient Egypt";
                default: return "Main Hall";
            }
        }
    }

    /// <summary>Difficulty settings (GAMEPLAY_PLAN §2, §8 item 10).</summary>
    public static class RunRules
    {
        public const int PenaltySeconds = 15;
        public const int TimerSyncSeconds = 5;
        public const int HurrySeconds = 60;
        /// <summary>How long the DEFUSED / EXPLODED sequence plays before RESULTS.</summary>
        public const float EndSequenceSeconds = 8f;
        public const float IntroSeconds = 10f;

        public static int RunSeconds(Difficulty d) => d == Difficulty.Easy ? 25 * 60 : d == Difficulty.Hard ? 15 * 60 : 20 * 60;
    }

    /// <summary>
    /// Deterministic random numbers from a seed (xorshift32), so the same seed always builds the same puzzles
    /// on every platform (GAMEPLAY_PLAN §3).
    /// </summary>
    public sealed class SeededRandom
    {
        uint _state;

        public SeededRandom(int seed)
        {
            _state = (uint)seed ^ 0x9E3779B9u;
            if (_state == 0) _state = 0x6D2B79F5u;
            for (int i = 0; i < 4; i++) NextUInt();
        }

        public uint NextUInt()
        {
            uint x = _state;
            x ^= x << 13;
            x ^= x >> 17;
            x ^= x << 5;
            return _state = x;
        }

        /// <summary>0 ≤ result &lt; max.</summary>
        public int Next(int max)
        {
            if (max <= 0) throw new ArgumentOutOfRangeException(nameof(max));
            return (int)(NextUInt() % (uint)max);
        }

        /// <summary>min ≤ result &lt; max.</summary>
        public int Range(int min, int max) => min + Next(max - min);

        public bool Chance(double p) => NextUInt() / 4294967296.0 < p;

        public void Shuffle<T>(T[] items)
        {
            for (int i = items.Length - 1; i > 0; i--)
            {
                int j = Next(i + 1);
                var t = items[i]; items[i] = items[j]; items[j] = t;
            }
        }

        /// <summary>A sub-generator for one part of the game, so adding draws elsewhere doesn't change it.</summary>
        public static SeededRandom For(int seed, ExhibitId exhibit) => new SeededRandom(seed * 31 + (int)exhibit + 1);
    }

    /// <summary>The museum's key as the run drives it (Museum.MuseumKey).</summary>
    public interface IRunKey
    {
        /// <summary>Out in front of the Explorer, after <paramref name="delay"/> seconds (the run's first key).</summary>
        void PresentInFront(float delay);
        /// <summary>Out at <paramref name="spot"/> (an exhibit's key spot) after <paramref name="delay"/> seconds.</summary>
        void Present(UnityEngine.Transform spot, float delay);
        void Hide();
    }
}
