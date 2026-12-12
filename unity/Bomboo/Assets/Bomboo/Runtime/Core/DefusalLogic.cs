using System;

namespace Bomboo.Core
{
    /// <summary>
    /// Exhibit 5, the Four-Key Cable Defusal (GAMEPLAY_PLAN §4.5). Each display case (opened by exhibits 1–4) holds
    /// a cable with its wing's emblem; the cable comes out when the case opens. When the Explorer grabs a cable the
    /// console shows its hint (emblem → socket I–IV), and the Explorer plugs it into the socket the Defuser names.
    /// A wrong socket costs −15 s. All 4 plugged: defused. The sockets come from the run's seed.
    /// </summary>
    public sealed class DefusalLogic
    {
        public const int Cables = 4;
        public enum PlugResult { In, Wrong, Ignored, Defused }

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
            for (int i = 0; i < Cables; i++) Sockets[i] = i;
            rng.Shuffle(Sockets);
        }

        /// <summary>Cable <paramref name="cable"/>'s case opened: the cable comes out. False if it was out already.</summary>
        public bool Release(int cable)
        {
            if (cable < 0 || cable >= Cables || Released[cable]) return false;
            Released[cable] = true;
            ReleasedCount++;
            return true;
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
