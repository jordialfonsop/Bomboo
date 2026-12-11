using System.Collections.Generic;
using Bomboo.Core;
using Bomboo.EditorTools;
using Bomboo.Net;
using NUnit.Framework;
using UnityEngine.TestTools;

namespace Bomboo.Tests
{
    public class GlassWallLogicTests
    {
        [Test]
        public void Zones_are_deterministic_and_away_from_the_ends()
        {
            var seen = new HashSet<int>();
            for (int seed = 1; seed <= 10000; seed++)
            {
                var w = new GlassWallLogic(seed);
                Assert.AreEqual(w.ZoneStart, new GlassWallLogic(seed).ZoneStart);
                Assert.That(w.ZoneStart, Is.InRange(3, GlassWallLogic.Track - GlassWallLogic.ZoneLength - 3));
                seen.Add(w.ZoneStart);
            }
            Assert.Greater(seen.Count, 5, "the zone moves between runs");
        }

        [Test]
        public void Every_wall_can_be_opened_and_the_sweep_speeds_up()
        {
            for (int seed = 1; seed <= 10000; seed++)
            {
                var w = new GlassWallLogic(seed);
                Assert.IsFalse(w.PulseHit(), "nothing before the Explorer arrives");
                w.Start();
                int last = int.MaxValue;
                for (int i = 0; i < GlassWallLogic.HitsNeeded; i++)
                {
                    Assert.Less(w.SweepMs, last);
                    last = w.SweepMs;
                    Assert.IsTrue(w.PulseHit());
                    w.SphereTaken();
                    Assert.AreEqual(i < 2 ? GlassWallLogic.ButtonResult.Counted : GlassWallLogic.ButtonResult.Solved, w.ButtonHit());
                }
                Assert.IsTrue(w.Solved);
            }
        }

        [Test]
        public void At_most_two_spheres_wait()
        {
            var w = new GlassWallLogic(7);
            w.Start();
            Assert.IsTrue(w.PulseHit());
            Assert.IsTrue(w.PulseHit());
            Assert.IsFalse(w.PulseHit(), "a third hit counts, but no sphere");
            Assert.AreEqual((2, 3), (w.Waiting, w.PulseHits));
            w.SphereTaken();
            Assert.IsTrue(w.PulseHit());
        }

        [Test]
        public void The_gap_narrows_closes_and_reopens_with_the_hits_reset()
        {
            var w = new GlassWallLogic(7);
            w.Start();
            w.ButtonHit();
            w.ButtonHit();
            Assert.AreEqual(GlassWallLogic.FullGap, w.GapWidth);
            Assert.AreEqual(GlassWallLogic.Event.None, w.Tick(110f));
            Assert.AreEqual(GlassWallLogic.FullGap / 2, w.GapWidth, 1e-4, "half way through the last 20 s");
            Assert.AreEqual(10, w.GapSeconds);
            Assert.AreEqual(GlassWallLogic.Event.GapClosed, w.Tick(10f));
            Assert.AreEqual(0f, w.GapWidth);
            Assert.AreEqual(GlassWallLogic.ButtonResult.Ignored, w.ButtonHit(), "no hits through a closed gap");
            Assert.AreEqual(GlassWallLogic.Event.None, w.Tick(4f));
            Assert.AreEqual(GlassWallLogic.Event.GapReopened, w.Tick(1f));
            Assert.AreEqual((0, 120), (w.Hits, w.GapSeconds));
        }

        [Test]
        public void Difficulty_changes_the_sweep()
        {
            Assert.Greater(new GlassWallLogic(1, Difficulty.Easy).SweepMs, new GlassWallLogic(1).SweepMs);
            Assert.Less(new GlassWallLogic(1, Difficulty.Hard).SweepMs, new GlassWallLogic(1).SweepMs);
        }
    }

    public class PulseConsoleTests
    {
        [Test]
        public void The_light_ping_pongs_along_the_bar()
        {
            var c = new PulseConsole();
            c.Start(1500, 6, 3, 0);
            Assert.AreEqual(0, c.Position(0));
            Assert.AreEqual(15, c.Position(1500));
            Assert.AreEqual(0, c.Position(3000));
            Assert.AreEqual(5, c.Position(3500));
        }

        [Test]
        public void Presses_are_judged_with_a_lockout()
        {
            var c = new PulseConsole();
            var lines = new List<string>();
            c.Start(1500, 6, 3, 0);
            c.Press(700, lines);     // cell 7: in the zone
            c.Press(800, lines);     // locked out
            c.Press(1200, lines);    // cell 12: outside
            CollectionAssert.AreEqual(new[] { "PULSE,HIT", "PULSE,MISS" }, lines);
        }

        [Test]
        public void Screen_matches_the_plan()
        {
            var c = new PulseConsole();
            c.Start(1500, 6, 3, 0);
            c.SetHits(1, 102, 0);
            CollectionAssert.AreEqual(new[] { "#-----[ ]-------", "HITS 1/3 GAP1:42" }, c.Rows(0));
            Assert.AreEqual("------[#]-------", c.Rows(700)[0]);
            c.Stop(800);
            c.SetHits(1, 0, 800);
            CollectionAssert.AreEqual(new[] { "GAP CLOSED. WAIT", "HITS 1/3 GAP0:00" }, c.Rows(900));
        }
    }

    public class GlassWallOverFakeBridgeTests
    {
        FakeBridge _fake;
        BombLink _link;
        long _now;
        readonly List<Message> _rx = new List<Message>();

        [SetUp]
        public void SetUp()
        {
            LogAssert.ignoreFailingMessages = true;
            _fake = new FakeBridge { Clock = () => _now };
            _link = new BombLink(_fake);
            _rx.Clear();
            _link.Received += m => _rx.Add(m);
            _link.Start();
            _link.Poll();
        }

        [TearDown]
        public void TearDown() => _link.Dispose();

        /// <summary>The Quest side of Exhibit 2, as GlassWallExhibit runs it, against the console emulation.</summary>
        [Test]
        public void Timed_presses_spawn_spheres_and_three_button_hits_open_the_wall()
        {
            var wall = new GlassWallLogic(99);
            wall.Start();
            _link.SetMode(BombMode.Pulse);
            _link.StartPulse(wall.SweepMs, wall.ZoneStart, GlassWallLogic.ZoneLength);
            _link.ShowHits(0, wall.GapSeconds);
            int spawned = 0;

            void Handle()
            {
                _link.Poll();
                foreach (var m in _rx)
                    if (Protocol.TryParsePulse(m, out var hit))
                    {
                        if (!hit) wall.PulseMiss();
                        else if (wall.PulseHit()) spawned++;
                    }
                _rx.Clear();
            }

            // Wait for the light to reach the middle of the zone, then press.
            long WhenInZone()
            {
                for (long t = _now + PulseConsole.LockoutMs; ; t += 10)
                    if (_fake.Pulse.Position(t) == wall.ZoneStart + 1) return t;
            }

            _now = 100;   // outside the zone (cell 1)
            _fake.Press(BombButton.Left);
            Handle();
            Assert.AreEqual((1, 0), (wall.Misses, spawned));

            for (int i = 0; i < GlassWallLogic.HitsNeeded; i++)
            {
                _now = WhenInZone();
                _fake.Press(BombButton.Right);
                Handle();
                Assert.AreEqual(i + 1, spawned, "a timed press puts a sphere on the dispenser");
                wall.SphereTaken();
                var r = wall.ButtonHit();   // the Explorer's throw lands
                if (r == GlassWallLogic.ButtonResult.Counted) _link.PulseSpeed(wall.SweepMs);
                else _link.StopPulse();
                _link.ShowHits(wall.Hits, wall.GapSeconds);
            }
            Assert.IsTrue(wall.Solved);
            Assert.AreEqual("GLASS IS OPEN!  ", _fake.LcdRows()[0]);
        }
    }
}
