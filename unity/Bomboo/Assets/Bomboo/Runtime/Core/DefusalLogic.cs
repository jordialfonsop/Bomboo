using System;

namespace Bomboo.Core
{
    /// <summary>
    /// Exhibit 5, the Four-Key Cable Defusal (GAMEPLAY_PLAN §4.5). Each display case (opened by exhibits 1–4) shows
    /// a 3-digit segment with its wing's emblem. The Defuser enters segments on the console in any order; a valid
    /// one ejects that case's cable and gives its port clue (emblem → socket I–IV). The Explorer plugs each cable
    /// into the socket the Defuser names. A wrong segment or a wrong socket costs −15 s. All 4 plugged: defused.
    /// Segments and sockets come from the run's seed, so the cases can show their segment as soon as they open.
    /// </summary>
    public sealed class DefusalLogic
    {
        public const int Cables = 4, SegmentLength = 3;
        public enum CodeResult { Ok, Again, Bad, Ignored }
        public enum PlugResult { In, Wrong, Ignored, Defused }

        /// <summary>Cable i's segment (case i, exhibit i's emblem), e.g. "472".</summary>
        public readonly string[] Segments = new string[Cables];
        /// <summary>Cable i's socket, 0–3 (shown as I–IV).</summary>
        public readonly int[] Sockets = new int[Cables];
        public readonly bool[] Released = new bool[Cables];
        public readonly bool[] Plugged = new bool[Cables];

        public int ReleasedCount { get; private set; }
        public int PluggedCount { get; private set; }
        public bool Defused => PluggedCount == Cables;

        public DefusalLogic(int seed)
        {
            var rng = SeededRandom.For(seed, ExhibitId.Finale);
            for (int i = 0; i < Cables; i++)
            {
                string s;
                do
                {
                    var c = new char[SegmentLength];
                    for (int d = 0; d < SegmentLength; d++) c[d] = (char)('0' + rng.Next(10));
                    s = new string(c);
                } while (Array.IndexOf(Segments, s, 0, i) >= 0);
                Segments[i] = s;
            }
            for (int i = 0; i < Cables; i++) Sockets[i] = i;
            rng.Shuffle(Sockets);
        }

        /// <summary>The Defuser submitted <paramref name="digits"/> (CODE,TRY). <paramref name="cable"/> is the cable it opens.</summary>
        public CodeResult Try(string digits, out int cable)
        {
            cable = digits == null || digits.Length != SegmentLength ? -1 : Array.IndexOf(Segments, digits);
            if (digits == null || digits.Length != SegmentLength) return CodeResult.Ignored;
            if (cable < 0) return CodeResult.Bad;
            if (Released[cable]) return CodeResult.Again;   // entered before: the clue again, no penalty
            Released[cable] = true;
            ReleasedCount++;
            return CodeResult.Ok;
        }

        /// <summary>The Explorer pushed cable <paramref name="cable"/> into socket <paramref name="socket"/>.</summary>
        public PlugResult Plug(int cable, int socket)
        {
            if (cable < 0 || cable >= Cables || socket < 0 || socket >= Cables || !Released[cable] || Plugged[cable]) return PlugResult.Ignored;
            if (Array.IndexOf(Plugged, true) >= 0 && SocketTaken(socket)) return PlugResult.Ignored;
            if (Sockets[cable] != socket) return PlugResult.Wrong;
            Plugged[cable] = true;
            PluggedCount++;
            return Defused ? PlugResult.Defused : PlugResult.In;
        }

        bool SocketTaken(int socket)
        {
            for (int i = 0; i < Cables; i++) if (Plugged[i] && Sockets[i] == socket) return true;
            return false;
        }

        public static string Roman(int socket) => socket switch { 0 => "I", 1 => "II", 2 => "III", _ => "IV" };
    }
}
