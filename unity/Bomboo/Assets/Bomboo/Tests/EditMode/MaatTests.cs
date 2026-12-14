using System.Collections.Generic;
using System.Linq;
using Bomboo.Core;
using Bomboo.EditorTools;
using Bomboo.Net;
using NUnit.Framework;
using UnityEngine.TestTools;

namespace Bomboo.Tests
{
    public class MaatLogicTests
    {
        static readonly IReadOnlyList<MaatQuestion> Bank = QuestionBank.Defaults;

        [Test]
        public void TimeUpSendsTheTrialBackToRowOne()
        {
            var maat = new MaatLogic(7, Bank);
            Assert.AreEqual(MaatLogic.StepResult.Crossed, maat.Step(0, maat.Live.SolidLeft));
            maat.TimeUp();
            Assert.AreEqual(0, maat.Current);
            Assert.AreEqual(1, maat.Falls);
            Assert.AreEqual("QUIZ,TIME,120", Protocol.QuizTime(120));
            Assert.AreEqual("QUIZ,TOUT,2", Protocol.QuizTimeUp(2));
        }

        [Test]
        public void The_default_bank_is_big_enough_and_every_question_fits_the_lcd()
        {
            Assert.GreaterOrEqual(Bank.Count, QuestionBank.Minimum);
            foreach (var q in Bank) Assert.IsNull(q.Problem(), q.text);
            Assert.AreEqual(Bank.Count, Bank.Select(q => q.text).Distinct().Count(), "no duplicate questions");
        }

        [Test]
        public void Problems_are_reported()
        {
            Assert.IsNotNull(new MaatQuestion("Q?", 0, "ONLY").Problem());
            Assert.IsNotNull(new MaatQuestion("Q?", 2, "A", "B").Problem());
            Assert.IsNotNull(new MaatQuestion("Q?", 0, "THIRTEEN CHRS", "B").Problem());
            Assert.IsNotNull(new MaatQuestion("Q?", 0, "lower", "B").Problem());
            Assert.IsNotNull(new MaatQuestion("Q?", 0, "A,B", "C").Problem());   // a comma would split the QOPT line
            Assert.IsNull(new MaatQuestion("Q?", 1, "T. REX", "IT'S A-OK").Problem());
        }

        [Test]
        public void Every_row_has_options_on_both_sides_and_the_solid_tile_is_the_right_options_side()
        {
            for (int seed = 0; seed < 10000; seed++)
            {
                var maat = new MaatLogic(seed, Bank);
                var seen = new HashSet<string>();
                for (int r = 0; r < MaatLogic.Rows; r++)
                {
                    var row = maat.Live;
                    Assert.IsTrue(seen.Add(row.Question.text), $"seed {seed}: a question repeated");
                    Assert.AreEqual(2, row.Question.options.Length, "two options, one per tile");
                    CollectionAssert.AreEqual(new[] { true, false }, row.Left, "option 0 is the left tile's");
                    Assert.IsNull(row.Question.Problem());
                    Assert.IsTrue(row.Left.Contains(true) && row.Left.Contains(false), $"seed {seed}: one side only");
                    Assert.AreEqual(row.Left[row.Question.correct], row.SolidLeft);
                    Assert.AreEqual(MaatLogic.StepResult.Crossed, maat.Step(r, row.SolidLeft));
                }
                Assert.IsTrue(maat.AllCrossed);
                Assert.AreEqual(0, maat.Falls);
            }
        }

        [Test]
        public void A_fall_starts_again_from_row_1_with_all_new_questions()
        {
            for (int seed = 1; seed <= 20; seed++)
            {
                var maat = new MaatLogic(seed, Bank);
                var first = new HashSet<string>();
                for (int r = 0; r < 3; r++) { first.Add(maat.Live.Question.text); Assert.AreEqual(MaatLogic.StepResult.Crossed, maat.Step(r, maat.Live.SolidLeft)); }
                Assert.AreEqual(MaatLogic.StepResult.Fell, maat.Step(3, !maat.Live.SolidLeft));
                Assert.AreEqual(0, maat.Current, "back to row 1");
                Assert.AreEqual(1, maat.Falls);
                for (int r = 0; r < MaatLogic.Rows; r++)
                {
                    Assert.IsFalse(first.Contains(maat.Live.Question.text), $"seed {seed}: a question came back after the fall");
                    Assert.AreEqual(MaatLogic.StepResult.Crossed, maat.Step(r, maat.Live.SolidLeft));
                }
                Assert.IsTrue(maat.AllCrossed);
            }
        }

        [Test]
        public void Crossed_rows_hold_and_a_long_stride_is_judged_as_the_live_row()
        {
            var maat = new MaatLogic(7, Bank);
            bool solid0 = maat.Live.SolidLeft;
            Assert.AreEqual(MaatLogic.StepResult.Crossed, maat.Step(0, solid0));
            Assert.AreEqual(MaatLogic.StepResult.None, maat.Step(0, !solid0));  // back on a crossed row: holds
            bool solid1 = maat.Live.SolidLeft;
            Assert.AreEqual(MaatLogic.StepResult.Fell, maat.Step(2, !solid1));  // skipped row 1's tiles: row 1 judges
            Assert.AreEqual(0, maat.Current, "a fall starts again from row 1");
        }

        [Test]
        public void Picking_records_the_option_until_the_next_step()
        {
            var maat = new MaatLogic(3, Bank);
            Assert.IsFalse(maat.Pick(9));
            Assert.IsTrue(maat.Pick(1));
            Assert.AreEqual(1, maat.Picked);
            maat.Step(0, maat.Live.SolidLeft);
            Assert.AreEqual(-1, maat.Picked);
        }

        [Test]
        public void The_same_seed_asks_the_same_questions()
        {
            var a = new MaatLogic(42, Bank);
            var b = new MaatLogic(42, Bank);
            Assert.AreEqual(a.Live.Question.text, b.Live.Question.text);
            CollectionAssert.AreEqual(a.Live.Question.options, b.Live.Question.options);
            CollectionAssert.AreEqual(a.Live.Left, b.Live.Left);
        }

        [Test]
        public void A_small_bank_starts_over_instead_of_failing()
        {
            var small = Bank.Take(3).ToList();
            var maat = new MaatLogic(1, small);
            for (int i = 0; i < 6; i++) maat.Step(0, !maat.Live.SolidLeft);
            Assert.AreEqual(6, maat.Falls);
            Assert.IsNotNull(maat.Live.Question);
        }
    }

    public class QuizConsoleTests
    {
        [Test]
        public void The_potentiometer_browses_and_every_new_option_is_sent()
        {
            var c = new QuizConsole();
            var outLines = new List<string>();
            CollectionAssert.AreEqual(new[] { "TRIALS OF MAAT  ", "WAITING VR 14:59" }, c.Rows(0, "14:59"));
            c.Option(0, 3, false, "NILE");
            c.Option(1, 3, true, "AMAZON");
            c.Option(2, 3, false, "DANUBE");
            c.Pot(500, outLines);                                // not live yet
            Assert.IsEmpty(outLines);
            c.Live(3, 0, outLines);
            CollectionAssert.AreEqual(new[] { "> NILE         R", "OPT1/3 R4  14:59" }, c.Rows(0, "14:59"));
            c.Pot(500, outLines);
            Assert.AreEqual("> AMAZON       L", c.Rows(500, "14:59")[0]);
            c.Pot(520, outLines);                                // the same option: nothing new
            c.Pot(900, outLines);
            Assert.AreEqual("> DANUBE       R", c.Rows(900, "14:59")[0]);
            CollectionAssert.AreEqual(new[] { "QUIZ,PICK,0", "QUIZ,PICK,1", "QUIZ,PICK,2" }, outLines);
            c.Crossed(3);
            Assert.AreEqual("ROW 4 CROSSED!  ", c.Rows(0, "14:59")[0]);
            c.Fell(4);
            CollectionAssert.AreEqual(new[] { "FELL! RESTART   ", "FROM ROW 1 14:59" }, c.Rows(0, "14:59"));
        }
    }

    public class MaatOverFakeBridgeTests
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

        /// <summary>The Quest side of Exhibit 4, as MaatExhibit runs it: the Defuser picks the right option each row.</summary>
        [Test]
        public void The_defuser_reads_each_rows_options_and_picks_the_right_one()
        {
            var maat = new MaatLogic(99, QuestionBank.Defaults);
            _link.SetMode(BombMode.Quiz);
            void ShowRow() => _link.ShowQuizRow(maat.Current, maat.Live.Question.options, maat.Live.Left);
            ShowRow();
            bool fellOnce = false;
            while (!maat.AllCrossed)
            {
                var row = maat.Live;
                int n = row.Question.options.Length;
                int pot = (row.Question.correct * 1024 + 512) / n;
                _fake.SetControl(2, pot);                          // the potentiometer on A2; no button
                StringAssert.StartsWith("> " + row.Question.options[row.Question.correct], _fake.LcdRows()[0]);
                StringAssert.EndsWith(row.SolidLeft ? "L" : "R", _fake.LcdRows()[0], "the LCD shows the answer's tile");
                _link.Poll();
                int picked = -1;
                foreach (var m in _rx) if (Protocol.TryParseQuizPick(m, out var p)) picked = p;
                _rx.Clear();
                if (picked >= 0) Assert.IsTrue(maat.Pick(picked));

                int r = maat.Current;
                if (!fellOnce && r == 2)
                {
                    fellOnce = true;                                  // the Explorer mis-hears and steps wrong
                    Assert.AreEqual(MaatLogic.StepResult.Fell, maat.Step(r, !row.SolidLeft));
                    _link.QuizFell(r);
                    Assert.AreEqual("FELL! RESTART   ", _fake.LcdRows()[0]);
                }
                else
                {
                    Assert.AreEqual(MaatLogic.StepResult.Crossed, maat.Step(r, row.SolidLeft));
                    _link.QuizCrossed(r);
                    Assert.AreEqual($"ROW {r + 1} CROSSED!  ", _fake.LcdRows()[0]);
                }
                if (!maat.AllCrossed) ShowRow();
            }
            Assert.AreEqual(1, maat.Falls);
        }
    }
}
