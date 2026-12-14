using System.Collections.Generic;
using Bomboo.Core;
using Bomboo.EditorTools;
using Bomboo.Net;
using NUnit.Framework;
using UnityEngine.TestTools;

namespace Bomboo.Tests
{
    public class SequenceLogicTests
    {
        static SequenceLogic.StepResult Play(SequenceLogic s)
        {
            var r = SequenceLogic.StepResult.Ignored;
            for (int i = 0; i < s.Length; i++)
            {
                Assert.IsTrue(s.ExplorersTurn);
                r = s.PokeColour(s.Colours[i]);
                Assert.IsFalse(s.ExplorersTurn || s.Solved && i < s.Length - 1);
                r = s.EnterDirection(s.Directions[i]);
            }
            return r;
        }

        [Test]
        public void Sequences_are_deterministic_and_every_one_can_be_solved()
        {
            var seen = new HashSet<string>();
            foreach (Difficulty d in new[] { Difficulty.Easy, Difficulty.Normal, Difficulty.Hard })
                for (int seed = 1; seed <= 10000; seed++)
                {
                    var s = new SequenceLogic(seed, d);
                    Assert.AreEqual(d == Difficulty.Easy ? 3 : d == Difficulty.Hard ? 5 : 4, s.Length);
                    var again = new SequenceLogic(seed, d);
                    Assert.AreEqual(s.ColourCode() + s.DirectionCode(), again.ColourCode() + again.DirectionCode());
                    if (d == Difficulty.Normal) seen.Add(s.ColourCode() + s.DirectionCode());
                    Assert.IsTrue(s.Hide());
                    Assert.AreEqual(SequenceLogic.StepResult.Solved, Play(s));
                    Assert.IsTrue(s.Solved);
                }
            Assert.Greater(seen.Count, 9000, "most seeds differ");
        }

        [Test]
        public void Inputs_while_memorising_do_nothing()
        {
            var s = new SequenceLogic(5);
            Assert.AreEqual(SequenceLogic.StepResult.Ignored, s.PokeColour(0));
            Assert.AreEqual(SequenceLogic.StepResult.Ignored, s.EnterDirection(0));
            Assert.AreEqual(0, s.Errors);
        }

        [Test]
        public void Out_of_turn_input_is_ignored_and_a_wrong_step_goes_back_to_memorise()
        {
            var s = new SequenceLogic(5);
            var code = s.ColourCode() + s.DirectionCode();
            s.Hide();
            Assert.AreEqual(SequenceLogic.StepResult.OutOfTurn, s.EnterDirection(s.Directions[0]), "the Defuser went first");
            Assert.AreEqual((SequenceLogic.Phase.Execute, 0, 0), (s.State, s.Step, s.Errors), "ignored: still the Explorer's turn");
            s.PokeColour(s.Colours[0]);
            Assert.AreEqual(SequenceLogic.StepResult.OutOfTurn, s.PokeColour(s.Colours[1]), "the Explorer went twice");
            Assert.AreEqual((SequenceLogic.Phase.Execute, 1, 0), (s.State, s.Step, s.Errors));
            Assert.AreEqual(SequenceLogic.StepResult.Wrong, s.EnterDirection((s.Directions[0] + 1) % 4));
            Assert.AreEqual((1, 0, SequenceLogic.Phase.Memorise, code), (s.Errors, s.Step, s.State, s.ColourCode() + s.DirectionCode()));
        }

        [Test]
        public void Hard_makes_new_sequences_after_an_error()
        {
            int changed = 0;
            for (int seed = 1; seed <= 100; seed++)
            {
                var s = new SequenceLogic(seed, Difficulty.Hard);
                var code = s.ColourCode() + s.DirectionCode();
                s.Hide();
                s.PokeColour((s.Colours[0] + 1) % 4);       // the Explorer pokes the wrong gem
                if (s.ColourCode() + s.DirectionCode() != code) changed++;
            }
            Assert.Greater(changed, 95);
        }
    }

    public class SeqConsoleTests
    {
        [Test]
        public void Screens_match_the_firmware()
        {
            var c = new SeqConsole { Buttons = 2 };
            CollectionAssert.AreEqual(new[] { "THE SEQUENCE    ", "GET READY  14:59" }, c.Rows(0, "14:59"));
            c.Show("RBGY");
            CollectionAssert.AreEqual(new[] { "RED BLU GRN YEL ", "MEMORISE!  14:59" }, c.Rows(0, "14:59"));
            c.Show("RBGYR");
            Assert.AreEqual("RE BL GR YE RE  ", c.Rows(0, "14:59")[0]);
            c.Hide();
            c.Turn(false, 3, 8);
            CollectionAssert.AreEqual(new[] { "YOUR TURN  4/8  ", " #[#]# #   14:59" }, c.Rows(300, "14:59"));
        }

        [Test]
        public void Two_buttons_pick_with_the_knob_and_enter_with_right()
        {
            var c = new SeqConsole { Buttons = 2 };
            var lines = new List<string>();
            c.Show("RB");
            c.Press(BombButton.Right, 900, 0, lines);       // memorising: nothing
            c.Hide();
            c.Press(BombButton.Right, 900, 0, lines);       // the VR player's turn: ignored
            c.Turn(false, 0, 8);
            c.Press(BombButton.Left, 900, 0, lines);        // ◀ does nothing with 2 buttons
            c.Press(BombButton.Right, 900, 0, lines);       // knob at 900: ▼
            c.Press(BombButton.Right, 100, 100, lines);     // locked out
            c.Press(BombButton.Right, 600, 500, lines);     // knob at 600: ▶
            CollectionAssert.AreEqual(new[] { "DIR,D", "DIR,R" }, lines);
        }
    }

    public class SequenceOverFakeBridgeTests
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

        /// <summary>The Quest side of Exhibit 3, as SequenceExhibit runs it, with today's 2-button console.</summary>
        [Test]
        public void A_whole_sequence_with_the_knob_and_one_out_of_turn_entry()
        {
            var seq = new SequenceLogic(321);
            _link.SetMode(BombMode.Seq);
            _link.ShowSequence(seq.ColourCode());
            Assert.AreEqual("MEMORISE!", _fake.LcdRows()[1].Substring(0, 9));
            int penalties = 0;

            void Turn() => _link.SequenceTurn(seq.ExplorersTurn, seq.Step, seq.Total);
            void Defuser(int dir)
            {
                _now += SeqConsole.LockoutMs;
                _fake.SetKnob(dir * 256 + 128);
                _fake.Press(BombButton.Right);
                _link.Poll();
                foreach (var m in _rx)
                    if (Protocol.TryParseDirection(m, out var d))
                    {
                        var r = seq.EnterDirection((int)d);
                        if (r == SequenceLogic.StepResult.Wrong) { penalties++; _link.SequenceError(); }
                        else if (r == SequenceLogic.StepResult.Solved) _link.SequenceDone();
                        else Turn();
                    }
                _rx.Clear();
            }

            seq.Hide();
            _link.HideSequence();
            Turn();
            Defuser(seq.Directions[0]);                      // out of turn: the console ignores it
            Assert.AreEqual(0, penalties);
            StringAssert.StartsWith("VR", _fake.LcdRows()[0]);
            for (int i = 0; i < seq.Length; i++)
            {
                Assert.AreEqual("VR'S TURN", _fake.LcdRows()[0].Substring(0, 9));
                seq.PokeColour(seq.Colours[i]);
                Turn();
                Assert.AreEqual("YOUR TURN", _fake.LcdRows()[0].Substring(0, 9));
                Defuser(seq.Directions[i]);
            }
            Assert.IsTrue(seq.Solved);
            Assert.AreEqual(0, penalties);
            Assert.AreEqual("SEQUENCE DONE!  ", _fake.LcdRows()[0]);
        }
    }
}
