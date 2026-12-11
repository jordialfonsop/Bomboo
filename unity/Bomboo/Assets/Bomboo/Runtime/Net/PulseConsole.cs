using System;
using System.Collections.Generic;

namespace Bomboo.Net
{
    /// <summary>
    /// The bomb console's PULSE mode as the firmware runs it (firmware/BombooBomb/ModePulse.h), for the Editor's
    /// fake bridge and tests: a light ping-pongs along a 16-cell bar on LCD row 0; any button judges the cell it's
    /// on (PULSE,HIT inside the zone, PULSE,MISS outside), then presses are ignored for 400 ms. Row 1 shows
    /// "HITS 1/3 GAP1:42" with the gap counted down locally from HITS.
    /// </summary>
    public sealed class PulseConsole
    {
        public const int Track = 16;
        public const int LockoutMs = 400;
        public const char Light = '#';   // the LCD's full block (0xFF), as the bridge's readback shows it

        public bool Configured { get; private set; }
        public bool Running { get; private set; }
        public int SweepMs { get; private set; } = 1600;
        public int ZoneStart { get; private set; }
        public int ZoneLength { get; private set; } = 3;
        public int Hits { get; private set; }
        double _phase;        // 0–2: out and back
        long _phaseAt;
        int _gapS;
        long _gapAt;
        long _lastPress = long.MinValue / 2;

        public void Reset() { Configured = Running = false; Hits = 0; _gapS = 0; }

        public void Start(int sweepMs, int zoneStart, int zoneLength, long nowMs)
        {
            SweepMs = Math.Max(200, Math.Min(10000, sweepMs));
            ZoneStart = Math.Max(0, Math.Min(Track - 1, zoneStart));
            ZoneLength = Math.Max(1, Math.Min(Track - ZoneStart, zoneLength));
            Configured = Running = true;
            _phase = 0;
            _phaseAt = nowMs;
        }

        public void Speed(int sweepMs, long nowMs)
        {
            Advance(nowMs);
            SweepMs = Math.Max(200, Math.Min(10000, sweepMs));
        }

        public void Stop(long nowMs) { Advance(nowMs); Running = false; }

        public void SetHits(int hits, int gapSeconds, long nowMs) { Hits = hits; _gapS = gapSeconds; _gapAt = nowMs; }

        public int GapLeft(long nowMs) => Math.Max(0, _gapS - (int)((nowMs - _gapAt) / 1000));

        void Advance(long nowMs)
        {
            if (Running) _phase = (_phase + (nowMs - _phaseAt) / (double)SweepMs) % 2.0;
            _phaseAt = nowMs;
        }

        /// <summary>The cell the light is on now.</summary>
        public int Position(long nowMs)
        {
            Advance(nowMs);
            double p = _phase < 1 ? _phase : 2 - _phase;
            return (int)(p * (Track - 1) + 0.5);   // as the firmware rounds
        }

        public bool InZone(int cell) => cell >= ZoneStart && cell < ZoneStart + ZoneLength;

        /// <summary>Any button pressed: judge it. Adds PULSE,HIT / PULSE,MISS, or nothing during the lockout.</summary>
        public void Press(long nowMs, List<string> outLines)
        {
            if (!Running || nowMs - _lastPress < LockoutMs) return;
            _lastPress = nowMs;
            outLines.Add(InZone(Position(nowMs)) ? "PULSE,HIT" : "PULSE,MISS");
        }

        /// <summary>The LCD: the bar ("--[ ]-#--…") and "HITS 1/3 GAP1:42".</summary>
        public string[] Rows(long nowMs)
        {
            string top;
            if (Running)
            {
                var bar = new char[Track];
                for (int c = 0; c < Track; c++)
                    bar[c] = !InZone(c) ? '-' : ZoneLength == 1 ? '|' : c == ZoneStart ? '[' : c == ZoneStart + ZoneLength - 1 ? ']' : ' ';
                bar[Position(nowMs)] = Light;
                top = new string(bar);
            }
            else top = Hits >= 3 ? "GLASS IS OPEN!" : "GAP CLOSED. WAIT";
            int gap = GapLeft(nowMs);
            var bottom = $"HITS {Hits}/3 GAP{gap / 60}:{gap % 60:00}";
            return new[] { top.PadRight(16).Substring(0, 16), bottom.PadRight(16).Substring(0, 16) };
        }
    }
}
