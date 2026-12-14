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
        public void The_sockets_are_a_permutation_and_follow_the_seed()
        {
            for (int seed = 0; seed < 10000; seed++)
                CollectionAssert.AreEquivalent(new[] { 0, 1, 2, 3 }, new DefusalLogic(seed).Sockets);
            CollectionAssert.AreEqual(new DefusalLogic(77).Sockets, new DefusalLogic(77).Sockets);
        }

        [Test]
        public void Cables_come_out_in_any_order_and_wrong_sockets_count()
        {
            var d = new DefusalLogic(5);
            Assert.AreEqual(DefusalLogic.PlugResult.Ignored, d.Plug(0, d.Sockets[0]), "not out yet");
            Assert.IsTrue(d.Release(2));
            Assert.IsFalse(d.Release(2), "out already");
            Assert.IsFalse(d.Release(4), "no such cable");
            Assert.AreEqual(1, d.ReleasedCount);

            Assert.AreEqual(DefusalLogic.PlugResult.Wrong, d.Plug(2, (d.Sockets[2] + 1) % 4));
            Assert.AreEqual(DefusalLogic.PlugResult.In, d.Plug(2, d.Sockets[2]));
            Assert.AreEqual(DefusalLogic.PlugResult.Ignored, d.Plug(2, d.Sockets[2]), "already in");

            foreach (var i in new[] { 0, 3, 1 }) Assert.IsTrue(d.Release(i));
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
        public void A_grabbed_cables_hint_shows_and_buttons_recall_the_hints()
        {
            var c = new CodeConsole();
            var lines = new List<string>();
            long now = 0;
            CollectionAssert.AreEqual(new[] { "CABLE DEFUSAL   ", "GET READY  14:59" }, c.Rows(now, "14:59"));
            c.Start(0, 4);
            CollectionAssert.AreEqual(new[] { "CABLE DEFUSAL   ", "GRAB CABLE 14:59" }, c.Rows(now, "14:59"));
            c.Press(BombButton.Right, now, lines);
            Assert.IsEmpty(lines, "no code entry: nothing to send");
            c.Clue(2, "TEETH BUT I|NEVER BITE", 3, true, now);
            CollectionAssert.AreEqual(new[] { "TEETH BUT I     ", "NEVER BITE 14:59" }, c.Rows(now, "14:59"));
            now += CodeConsole.ClueMs * 3;   // still held: the hint stays
            CollectionAssert.AreEqual(new[] { "TEETH BUT I     ", "NEVER BITE 14:59" }, c.Rows(now, "14:59"));
            c.Dropped(2);                     // let go: it goes
            CollectionAssert.AreEqual(new[] { "CABLE DEFUSAL   ", "IN 0/4     14:59" }, c.Rows(now, "14:59"));
            c.Press(BombButton.Left, now, lines);
            CollectionAssert.AreEqual(new[] { "TEETH BUT I     ", "NEVER BITE 14:59" }, c.Rows(now, "14:59"));
            c.Plugged(2);
            Assert.AreEqual("IN 1/4     14:59", c.Rows(now, "14:59")[1]);
        }
    }

    public class DefusalOverFakeBridgeTests
    {
        FakeBridge _fake;
        BombLink _link;
        long _now = 1000;

        [SetUp]
        public void SetUp()
        {
            LogAssert.ignoreFailingMessages = true;
            _fake = new FakeBridge { Clock = () => _now, Profile = FakeBridge.TodaysBoard };
            _link = new BombLink(_fake);
            _link.Start();
            _link.Poll();
        }

        [TearDown]
        public void TearDown() => _link.Dispose();

        /// <summary>The Quest side of Exhibit 5, as FinaleExhibit runs it: each grab shows that cable's hint on the console.</summary>
        [Test]
        public void Each_grabbed_cable_shows_where_it_goes()
        {
            var d = new DefusalLogic(1234);
            _link.SetMode(BombMode.Code);
            _link.StartCode(0, DefusalLogic.Cables);
            foreach (var i in new[] { 3, 0, 2, 1 })
            {
                Assert.IsTrue(d.Release(i));
                var hint = SocketRiddles.Pick(1234).hint[d.Sockets[i]];
                _link.CodeOk(i, hint, d.Sockets[i]);                   // the Explorer grabbed it
                Assert.AreEqual(hint.Split('|')[0], _fake.LcdRows()[0].TrimEnd());
                Assert.AreNotEqual(DefusalLogic.PlugResult.Ignored, d.Plug(i, d.Sockets[i]));
                _link.CodeIn(i);
                _now += CodeConsole.ClueMs;
            }
            Assert.IsTrue(d.Defused);
            Assert.AreEqual("IN 4/4", _fake.LcdRows()[1].Substring(0, 6));
        }
    }
}
