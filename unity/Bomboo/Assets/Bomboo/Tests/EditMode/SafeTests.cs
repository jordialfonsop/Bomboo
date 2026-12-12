using System.Collections.Generic;
using System.Linq;
using Bomboo.Core;
using Bomboo.EditorTools;
using Bomboo.Net;
using NUnit.Framework;
using UnityEngine.TestTools;

namespace Bomboo.Tests
{
    public class SafeLogicTests
    {
        [Test]
        public void Combinations_are_deterministic_valid_and_varied()
        {
            var seen = new HashSet<string>();
            for (int seed = 1; seed <= 10000; seed++)
            {
                var a = new SafeLogic(seed);
                CollectionAssert.AreEqual(a.Combination, new SafeLogic(seed).Combination, "same seed, same combination");
                Assert.AreEqual(4, a.Combination.Length);
                for (int i = 0; i < 4; i++)
                {
                    Assert.That(a.Combination[i], Is.InRange(0, 9));
                    if (i > 0) Assert.AreNotEqual(a.Combination[i - 1], a.Combination[i], $"seed {seed}: repeated digit");
                }
                seen.Add(string.Join("", a.Combination));
            }
            Assert.Greater(seen.Count, 5000, "most seeds give different combinations");
        }

        [Test]
        public void Every_combination_can_be_solved_and_wrong_digits_count()
        {
            for (int seed = 1; seed <= 10000; seed++)
            {
                var s = new SafeLogic(seed);
                int wrong = (s.Combination[0] + 1) % 10;
                Assert.AreEqual(SafeLogic.TryResult.Wrong, s.Try(0, wrong));
                foreach (var i in new[] { 2, 0, 3, 1 })   // any order
                {
                    s.SetSlot(i);
                    s.SetDial(s.Combination[i]);
                    Assert.IsTrue(s.LampGreen);
                    Assert.AreEqual(SafeLogic.TryResult.Correct, s.Try(i, s.Combination[i]));
                    Assert.IsFalse(s.LampGreen, "an open slot doesn't light the lamp");
                }
                Assert.IsTrue(s.Solved);
                Assert.AreEqual(1, s.Errors);
                Assert.IsFalse(s.LampGreen);
            }
        }

        [Test]
        public void Late_or_repeated_tries_are_ignored()
        {
            var s = new SafeLogic(42);
            Assert.AreEqual(SafeLogic.TryResult.Correct, s.Try(0, s.Combination[0]));
            Assert.AreEqual(SafeLogic.TryResult.Ignored, s.Try(0, s.Combination[0]), "a resend of the same try");
            Assert.AreEqual(SafeLogic.TryResult.Ignored, s.Try(4, 0), "no such slot");
            Assert.AreEqual(SafeLogic.TryResult.Correct, s.Try(3, s.Combination[3]), "slots open in any order");
            Assert.AreEqual(2, s.Entered);
            Assert.AreEqual($"{s.Combination[0]}__{s.Combination[3]}", s.EnteredDigits());
        }
    }

    public class SafeConsoleTests
    {
        [Test]
        public void Knob_bands_have_hysteresis()
        {
            Assert.AreEqual(0, SafeConsole.DigitFor(0, -1));
            Assert.AreEqual(9, SafeConsole.DigitFor(1023, -1));
            Assert.AreEqual(5, SafeConsole.DigitFor(530, -1));
            Assert.AreEqual(4, SafeConsole.DigitFor(512 + 5, 4), "just past the edge: stays");
            Assert.AreEqual(5, SafeConsole.DigitFor(512 + 20, 4), "well past the edge: changes");
        }

        [Test]
        public void Screen_matches_the_plan_mockup()
        {
            var c = new SafeConsole();
            var lines = new List<string>();
            c.Start(4, "3_7_", 1023, 600, lines);
            CollectionAssert.AreEqual(new[] { "DIAL,9", "SLOT,2" }, lines);
            CollectionAssert.AreEqual(new[] { "SAFE   SLOT 3/4 ", "[9]  3_7_  14:59" }, c.Rows("14:59"));
            lines.Clear();
            c.PressRight(0, lines);
            Assert.IsEmpty(lines, "slot 3 is open already");
            c.Knob(1023, 900, lines);
            c.PressRight(0, lines);
            CollectionAssert.AreEqual(new[] { "SLOT,3", "SAFE,TRY,3,9" }, lines);
        }
    }

    public class SafeOverFakeBridgeTests
    {
        FakeBridge _fake;
        BombLink _link;
        readonly List<Message> _rx = new List<Message>();

        [SetUp]
        public void SetUp()
        {
            LogAssert.ignoreFailingMessages = true;
            _fake = new FakeBridge();
            _link = new BombLink(_fake);
            _rx.Clear();
            _link.Received += m => _rx.Add(m);
            _link.Start();
            _link.Poll();
        }

        [TearDown]
        public void TearDown() => _link.Dispose();

        /// <summary>The Quest side of Exhibit 1, as SafeExhibit runs it, against the console emulation.</summary>
        [Test]
        public void A_whole_safe_is_opened_through_the_link()
        {
            var safe = new SafeLogic(1234);
            _link.SetMode(BombMode.Safe);
            _link.StartSafe(4);
            int penalties = 0;

            void Handle()
            {
                _link.Poll();
                foreach (var m in _rx.ToList())
                {
                    if (Protocol.TryParseDial(m, out var d)) safe.SetDial(d);
                    else if (Protocol.TryParseSlot(m, out var sl)) safe.SetSlot(sl);
                    else if (Protocol.TryParseSafeTry(m, out var i, out var digit))
                    {
                        var r = safe.Try(i, digit);
                        if (r != SafeLogic.TryResult.Ignored) _link.SafeResult(i, r == SafeLogic.TryResult.Correct);
                        if (r == SafeLogic.TryResult.Wrong) penalties++;
                    }
                }
                _rx.Clear();
            }

            Handle();
            Assert.That(safe.Dial, Is.InRange(0, 9), "the console reports the knob's digit on START");

            // One wrong try first, then the right digits.
            int wrong = (safe.Combination[0] + 5) % 10;
            _fake.SetKnob(wrong * 102 + 50);
            Handle();
            _fake.Press(BombButton.Right);
            Handle();
            Assert.AreEqual(1, penalties);

            foreach (var i in new[] { 3, 1, 0, 2 })
            {
                _fake.SetControl(1, i * 256 + 128);           // knob A1: the slot
                _fake.SetControl(0, safe.Combination[i] * 102 + 50);   // knob A0: the digit
                Handle();
                Assert.AreEqual(i, safe.Slot);
                Assert.IsTrue(safe.LampGreen, $"slot {i}: the lamp shows the right digit");
                System.Threading.Thread.Sleep(SafeConsole.TryCooldownMs + 20);
                _fake.Press(BombButton.Right);
                Handle();
            }
            Assert.IsTrue(safe.Solved);
            Assert.IsTrue(_fake.Safe.Done);
            Assert.AreEqual("SAFE   OPEN!    ", _fake.LcdRows()[0]);
        }
    }
}
