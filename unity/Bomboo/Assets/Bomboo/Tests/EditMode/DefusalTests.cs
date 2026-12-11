using System.Collections.Generic;
using System.Linq;
using Bomboo.Core;
using Bomboo.EditorTools;
using Bomboo.Net;
using NUnit.Framework;
using UnityEngine.TestTools;

namespace Bomboo.Tests
{
    public class DefusalLogicTests
    {
        [Test]
        public void Segments_are_distinct_3_digit_codes_and_the_sockets_a_permutation()
        {
            for (int seed = 0; seed < 10000; seed++)
            {
                var d = new DefusalLogic(seed);
                Assert.AreEqual(4, d.Segments.Distinct().Count(), $"seed {seed}");
                foreach (var s in d.Segments) Assert.IsTrue(s.Length == 3 && s.All(char.IsDigit), s);
                CollectionAssert.AreEquivalent(new[] { 0, 1, 2, 3 }, d.Sockets);
            }
        }

        [Test]
        public void Same_seed_same_finale()
        {
            var a = new DefusalLogic(77);
            var b = new DefusalLogic(77);
            CollectionAssert.AreEqual(a.Segments, b.Segments);
            CollectionAssert.AreEqual(a.Sockets, b.Sockets);
        }

        [Test]
        public void Any_order_wrong_segments_and_wrong_sockets()
        {
            var d = new DefusalLogic(5);
            Assert.AreEqual(DefusalLogic.PlugResult.Ignored, d.Plug(0, d.Sockets[0]), "not out yet");
            Assert.AreEqual(DefusalLogic.CodeResult.Ignored, d.Try("12", out _));
            string wrong = Enumerable.Range(0, 1000).Select(i => i.ToString("000")).First(s => !d.Segments.Contains(s));
            Assert.AreEqual(DefusalLogic.CodeResult.Bad, d.Try(wrong, out _));

            Assert.AreEqual(DefusalLogic.CodeResult.Ok, d.Try(d.Segments[2], out int c));
            Assert.AreEqual(2, c);
            Assert.AreEqual(DefusalLogic.CodeResult.Again, d.Try(d.Segments[2], out c));
            Assert.AreEqual(1, d.ReleasedCount);

            Assert.AreEqual(DefusalLogic.PlugResult.Wrong, d.Plug(2, (d.Sockets[2] + 1) % 4));
            Assert.AreEqual(DefusalLogic.PlugResult.In, d.Plug(2, d.Sockets[2]));
            Assert.AreEqual(DefusalLogic.PlugResult.Ignored, d.Plug(2, d.Sockets[2]), "already in");

            foreach (var i in new[] { 0, 3, 1 }) Assert.AreEqual(DefusalLogic.CodeResult.Ok, d.Try(d.Segments[i], out _));
            Assert.AreEqual(DefusalLogic.PlugResult.Ignored, d.Plug(0, d.Sockets[2]), "a taken socket");
            Assert.AreEqual(DefusalLogic.PlugResult.In, d.Plug(0, d.Sockets[0]));
            Assert.AreEqual(DefusalLogic.PlugResult.In, d.Plug(3, d.Sockets[3]));
            Assert.AreEqual(DefusalLogic.PlugResult.Defused, d.Plug(1, d.Sockets[1]));
            Assert.IsTrue(d.Defused);
        }

        [Test]
        public void Romans() => CollectionAssert.AreEqual(new[] { "I", "II", "III", "IV" }, Enumerable.Range(0, 4).Select(DefusalLogic.Roman));
    }

    public class CodeConsoleTests
    {
        [Test]
        public void Entry_delete_clue_and_recall()
        {
            var c = new CodeConsole();
            var lines = new List<string>();
            long now = 0;
            void Digit(int d) => c.Press(BombButton.Right, d * 102 + 50, now, lines);
            CollectionAssert.AreEqual(new[] { "CABLE DEFUSAL   ", "GET READY  14:59" }, c.Rows(0, now, "14:59"));
            c.Start(3, 4);
            Digit(4); Digit(7);
            CollectionAssert.AreEqual(new[] { "SEGMENT 1 OF 4  ", "[2]  47_   14:59" }, c.Rows(250, now, "14:59"));
            c.Press(BombButton.Left, 0, now, lines);
            Assert.AreEqual("4", c.Entered);
            Digit(7); Digit(2);
            CollectionAssert.AreEqual(new[] { "CODE,TRY,472" }, lines);
            Digit(1);                                          // waiting for the Quest
            Assert.AreEqual(1, lines.Count);
            c.Clue(2, "PAW", 3, true, now);
            CollectionAssert.AreEqual(new[] { "# PAW -> III    ", "CABLE2 OUT 14:59" }, c.Rows(0, now, "14:59"));
            now += CodeConsole.ClueMs;
            Assert.AreEqual("SEGMENT 2 OF 4  ", c.Rows(0, now, "14:59")[0]);
            c.Bad(now);
            Assert.AreEqual("WRONG SEGMENT!  ", c.Rows(0, now, "14:59")[0]);
        }
    }

    public class DefusalOverFakeBridgeTests
    {
        FakeBridge _fake;
        BombLink _link;
        long _now = 1000;
        readonly List<Message> _rx = new List<Message>();

        [SetUp]
        public void SetUp()
        {
            LogAssert.ignoreFailingMessages = true;
            _fake = new FakeBridge { Clock = () => _now, Profile = FakeBridge.TodaysBoard };
            _link = new BombLink(_fake);
            _link.Received += m => _rx.Add(m);
            _link.Start();
            _link.Poll();
        }

        [TearDown]
        public void TearDown() => _link.Dispose();

        /// <summary>The Quest side of Exhibit 5, as FinaleExhibit runs it: the Defuser types the segments from the knob.</summary>
        [Test]
        public void The_defuser_enters_all_four_segments_one_wrong()
        {
            var d = new DefusalLogic(1234);
            _link.SetMode(BombMode.Code);
            _link.StartCode(DefusalLogic.SegmentLength, DefusalLogic.Cables);
            int penalties = 0;

            void Enter(string digits)
            {
                foreach (var ch in digits)
                {
                    _now += 300;
                    _fake.SetKnob((ch - '0') * 102 + 50);
                    _fake.Press(BombButton.Right);
                }
                _link.Poll();
                foreach (var m in _rx)
                    if (Protocol.TryParseCodeTry(m, out var tried))
                    {
                        var r = d.Try(tried, out int cable);
                        if (r == DefusalLogic.CodeResult.Bad) { penalties++; _link.CodeBad(); }
                        else if (r != DefusalLogic.CodeResult.Ignored)
                            _link.CodeOk(cable, Exhibits.Icon(Exhibits.Order[cable]), d.Sockets[cable]);
                    }
                _rx.Clear();
                _now += CodeConsole.ClueMs;
            }

            string wrong = Enumerable.Range(0, 1000).Select(i => i.ToString("000")).First(s => !d.Segments.Contains(s));
            Enter(wrong);
            Assert.AreEqual(1, penalties);
            foreach (var i in new[] { 3, 0, 2 })
            {
                Enter(d.Segments[i]);
                Assert.IsTrue(d.Released[i]);
            }
            _now -= CodeConsole.ClueMs;
            Assert.AreEqual($"# {Exhibits.Icon(Exhibits.Order[2]).ToString().ToUpperInvariant()} -> {DefusalLogic.Roman(d.Sockets[2])}",
                _fake.LcdRows()[0].TrimEnd());
            _now += CodeConsole.ClueMs;
            Enter(d.Segments[1]);
            Assert.AreEqual(4, d.ReleasedCount);
            Assert.AreEqual("PLUG IN CABLES  ", _fake.LcdRows()[0]);
            for (int i = 0; i < 4; i++) { d.Plug(i, d.Sockets[i]); _link.CodeIn(i); }
            Assert.IsTrue(d.Defused);
            Assert.AreEqual("IN 4/4", _fake.LcdRows()[1].Substring(0, 6));
        }
    }
}
