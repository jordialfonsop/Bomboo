using System;
using System.Collections.Generic;

namespace Bomboo.Net
{
    /// <summary>
    /// The bomb console's CODE mode as the firmware runs it (firmware/BombooBomb/ModeCode.h), for the Editor's fake
    /// bridge and tests: no code entry. When the Explorer grabs a cable the Quest sends CODE,OK and its hint
    /// (emblem → socket) shows for 5 s and is kept; any button shows the kept hints again, one per press.
    /// Kept in step with bridge/BombooBridge/Relay/CodeConsole.cs (the conformance script checks both).
    /// </summary>
    public sealed class CodeConsole
    {
        public const int ClueMs = 5000, Cables = 4;
        static readonly string[] Roman = { "I", "II", "III", "IV" };

        public bool Started { get; private set; }
        public int Count { get; private set; }
        public int Known { get; private set; }
        public int In { get; private set; }
        readonly string[] _emblem = new string[Cables];
        readonly int[] _socket = { -1, -1, -1, -1 };
        int _shown = -1;
        bool _recalled;
        long _shownAt;

        public void Reset()
        {
            Started = false;
            Count = Known = In = 0;
            _shown = -1;
            for (int i = 0; i < Cables; i++) { _socket[i] = -1; _emblem[i] = null; }
        }

        public void Start(int length, int count)
        {
            Reset();
            Started = true;
            Count = Math.Max(1, Math.Min(Cables, count));
        }

        /// <summary>CODE,OK (show) / CODE,CLUE (keep only): cable 1–4 → socket 1–4.</summary>
        public void Clue(int cable, string emblem, int socket, bool show, long nowMs)
        {
            if (cable < 1 || cable > Cables || socket < 1 || socket > 4) return;
            int i = cable - 1;
            if (_socket[i] < 0) Known++;
            _emblem[i] = emblem;
            _socket[i] = socket - 1;
            if (!show) return;
            _shown = i; _recalled = false; _shownAt = nowMs;
        }

        public void Bad(long nowMs) { }   // no code entry any more: accepted and ignored
        public void Plugged(int cable) { if (cable >= 1 && cable <= Cables && In < Cables) { In++; _shown = -1; } }

        void Recall(long nowMs)
        {
            if (Known == 0) return;
            for (int k = 1; k <= Cables; k++)
            {
                int i = ((_shown + k) % Cables + Cables) % Cables;
                if (_socket[i] >= 0) { _shown = i; _recalled = true; _shownAt = nowMs; return; }
            }
        }

        public void Press(BombButton button, long nowMs, List<string> outLines)
        {
            if (Started) Recall(nowMs);
        }

        /// <summary>The two rows; a glyph (the emblem) shows as '#', as the conformance script reads it.</summary>
        public string[] Rows(long nowMs, string timer)
        {
            if (!Started) return new[] { Fit("CABLE DEFUSAL"), Fit("GET READY".PadRight(11) + timer) };
            if (_shown >= 0 && nowMs - _shownAt < ClueMs)
                return new[] { Fit($"# {_emblem[_shown]} -> {Roman[_socket[_shown]]}"),
                               Fit((_recalled ? $"HINT {_shown + 1}/{Cables}" : $"CABLE {_shown + 1}").PadRight(11) + timer) };
            return new[] { Fit("CABLE DEFUSAL"), Fit((In == 0 && Known == 0 ? "GRAB CABLE" : $"IN {In}/{Count}").PadRight(11) + timer) };
        }

        static string Fit(string s) => s.Length > 16 ? s.Substring(0, 16) : s.PadRight(16);
    }
}
