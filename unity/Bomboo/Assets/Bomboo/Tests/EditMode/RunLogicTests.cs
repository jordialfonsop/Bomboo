using System.Collections.Generic;
using System.Linq;
using Bomboo.Core;
using Bomboo.Net;
using NUnit.Framework;

namespace Bomboo.Tests
{
    public class RunLogicTests
    {
        RunLogic _run;
        List<string> _log;

        [SetUp]
        public void SetUp()
        {
            _run = new RunLogic();
            _log = new List<string>();
            _run.PhaseChanged += p => _log.Add($"phase {p}");
            _run.ExhibitStarted += e => _log.Add($"exhibit {e}");
            _run.Penalized += (s, r) => _log.Add($"penalty {s}");
            _run.PausedChanged += p => _log.Add(p ? "paused" : "resumed");
        }

        void ToLobby() => _run.SetLink(true, true);

        void StartRun(int seed = 42)
        {
            ToLobby();
            _run.StartRun(seed);
        }

        void SkipIntro() => _run.Tick(RunRules.IntroSeconds + 0.01f);

        [Test]
        public void Lobby_needs_both_players()
        {
            Assert.AreEqual(RunPhase.Connecting, _run.Phase);
            _run.DefuserPressed();
            Assert.AreEqual(RunPhase.Connecting, _run.Phase, "no lobby without the link");
            ToLobby();
            Assert.AreEqual(RunPhase.Lobby, _run.Phase);
            _run.DefuserPressed();
            Assert.AreEqual(RunPhase.Lobby, _run.Phase);
            _run.ExplorerPressedStart();
            Assert.AreEqual(RunPhase.Intro, _run.Phase);
            Assert.AreNotEqual(0, _run.Seed);
            Assert.AreEqual(20 * 60 * 1000.0, _run.RemainingMs);
        }

        [Test]
        public void Difficulty_sets_the_countdown()
        {
            ToLobby();
            _run.SetDifficulty(Difficulty.Hard);
            _run.StartRun(1);
            Assert.AreEqual(15 * 60 * 1000.0, _run.RemainingMs);
        }

        [Test]
        public void Full_run_in_order_ends_defused_then_results()
        {
            StartRun();
            SkipIntro();
            foreach (var id in Exhibits.Order)
            {
                Assert.AreEqual(RunPhase.Exhibit, _run.Phase);
                Assert.AreEqual(id, _run.CurrentExhibit);
                _run.ExhibitSolved(id);
            }
            Assert.AreEqual(RunPhase.Defused, _run.Phase);
            CollectionAssert.AreEqual(Exhibits.Order.Select(e => $"exhibit {e}"), _log.Where(l => l.StartsWith("exhibit")));
            Assert.IsTrue(_run.Stats.All(s => s.solved));
            _run.Tick(RunRules.EndSequenceSeconds + 0.1f);
            Assert.AreEqual(RunPhase.Results, _run.Phase);
            _run.BackToLobby();
            Assert.AreEqual(RunPhase.Lobby, _run.Phase);
            Assert.IsFalse(_run.DefuserReady || _run.ExplorerReady);
        }

        [Test]
        public void Solving_the_wrong_exhibit_does_nothing()
        {
            StartRun();
            SkipIntro();
            _run.ExhibitSolved(ExhibitId.Finale);
            Assert.AreEqual(ExhibitId.Safe, _run.CurrentExhibit);
        }

        [Test]
        public void Timeout_explodes()
        {
            StartRun();
            SkipIntro();
            for (int i = 0; i < 20 * 60 + 1 && _run.IsRunning; i++) _run.Tick(1f);
            Assert.AreEqual(RunPhase.Exploded, _run.Phase);
            Assert.AreEqual(0, _run.RemainingMs);
        }

        [Test]
        public void Penalty_costs_15_s_and_counts_an_error()
        {
            StartRun();
            SkipIntro();
            var before = _run.RemainingMs;
            _run.Penalty("wrong digit");
            Assert.AreEqual(before - 15000, _run.RemainingMs, 0.001);
            Assert.AreEqual(1, _run.Stats[0].errors);
            Assert.Contains("penalty 15", _log);
            _run.CountMiss();
            Assert.AreEqual(before - 15000, _run.RemainingMs, 0.001, "misses cost no time");
            Assert.AreEqual(1, _run.Stats[0].misses);
        }

        [Test]
        public void Pause_freezes_time_until_every_reason_clears()
        {
            StartRun();
            SkipIntro();
            var t = _run.RemainingMs;
            _run.SetLink(true, false);
            _run.SetHeadsetOn(false);
            Assert.IsTrue(_run.IsPaused);
            Assert.AreEqual(PauseReason.BombConsoleLost | PauseReason.HeadsetOff, _run.Pause);
            _run.Tick(5f);
            Assert.AreEqual(t, _run.RemainingMs, "paused time doesn't run");
            _run.SetLink(true, true);
            Assert.IsTrue(_run.IsPaused, "the headset is still off");
            _run.SetHeadsetOn(true);
            Assert.IsFalse(_run.IsPaused);
            _run.Tick(1f);
            Assert.AreEqual(t - 1000, _run.RemainingMs, 0.01);
            Assert.AreEqual(1, _log.Count(l => l == "paused"));
            Assert.AreEqual(1, _log.Count(l => l == "resumed"));
            Assert.AreEqual(RunPhase.Exhibit, _run.Phase, "a pause never leaves the exhibit");
        }

        [Test]
        public void Laptop_back_before_the_console_stays_paused()
        {
            StartRun();
            SkipIntro();
            _run.SetLink(false, false);
            Assert.AreEqual(PauseReason.LaptopLost, _run.Pause);
            _run.SetLink(true, false);
            Assert.AreEqual(PauseReason.BombConsoleLost, _run.Pause);
            _run.SetLink(true, true);
            CollectionAssert.AreEqual(new[] { "paused", "resumed" }, _log.Where(l => l == "paused" || l == "resumed"),
                "one pause and one resume, nothing in between");
        }

        [Test]
        public void Explorer_pause_only_while_running_and_cleared_by_restart()
        {
            ToLobby();
            _run.ExplorerPause(true);
            Assert.IsFalse(_run.IsPaused, "nothing to pause in the lobby");
            _run.StartRun(3);
            SkipIntro();
            _run.ExplorerPause(true);
            Assert.AreEqual(PauseReason.Explorer, _run.Pause);
            _run.Operator(new OperatorCommand(OperatorKind.Resume));
            Assert.IsTrue(_run.IsPaused, "the operator's resume doesn't override the Explorer's pause");
            _run.Operator(new OperatorCommand(OperatorKind.Restart));
            Assert.AreEqual(PauseReason.None, _run.Pause);
        }

        [Test]
        public void Laptop_lost_in_the_lobby_goes_back_to_connecting()
        {
            ToLobby();
            _run.SetLink(false, false);
            Assert.AreEqual(RunPhase.Connecting, _run.Phase);
            Assert.IsFalse(_run.IsPaused, "nothing to pause before the run starts");
        }

        [Test]
        public void Jumping_to_a_puzzle_starts_a_fresh_run_there()
        {
            StartRun();
            SkipIntro();
            _run.Operator(new OperatorCommand(OperatorKind.Time, -300));
            _run.Operator(new OperatorCommand(OperatorKind.Pause));
            _log.Clear();

            _run.JumpTo(3);
            Assert.AreEqual((RunPhase.Exhibit, ExhibitId.MaatBridge, 3), (_run.Phase, _run.CurrentExhibit, _run.ExhibitIndex));
            Assert.AreEqual(RunRules.RunSeconds(_run.Difficulty) * 1000.0, _run.RemainingMs, 0.001, "full time");
            Assert.IsFalse(_run.IsPaused);
            Assert.AreEqual(4, _run.Stats.Count);
            Assert.IsTrue(_run.Stats.Take(3).All(s => s.skipped), "the earlier exhibits count as skipped");
            Assert.IsFalse(_run.Stats[3].skipped);
            CollectionAssert.Contains(_log, "exhibit MaatBridge");
            CollectionAssert.Contains(_log, "resumed");

            _run.Operator(new OperatorCommand(OperatorKind.Skip));
            Assert.AreEqual(ExhibitId.Finale, _run.CurrentExhibit, "the run goes on from there");
        }

        [Test]
        public void Difficulty_changes_only_between_runs()
        {
            ToLobby();
            _run.SetDifficulty(Difficulty.Hard);
            Assert.AreEqual(Difficulty.Hard, _run.Difficulty);
            _run.StartRun(1);
            _run.SetDifficulty(Difficulty.Easy);
            Assert.AreEqual(Difficulty.Hard, _run.Difficulty);
        }

        [Test]
        public void Operator_commands()
        {
            StartRun();
            _run.Operator(new OperatorCommand(OperatorKind.Skip));
            Assert.AreEqual((RunPhase.Exhibit, ExhibitId.Safe), (_run.Phase, _run.CurrentExhibit), "skip ends the intro");
            _run.Operator(new OperatorCommand(OperatorKind.Skip));
            Assert.AreEqual(ExhibitId.GlassWall, _run.CurrentExhibit);
            Assert.IsTrue(_run.Stats[0].skipped);

            var t = _run.RemainingMs;
            _run.Operator(new OperatorCommand(OperatorKind.Time, 60));
            Assert.AreEqual(t + 60000, _run.RemainingMs, 0.001);

            _run.Operator(new OperatorCommand(OperatorKind.Pause));
            Assert.AreEqual(PauseReason.Operator, _run.Pause);
            _run.Operator(new OperatorCommand(OperatorKind.Resume));
            Assert.IsFalse(_run.IsPaused);

            _run.Operator(new OperatorCommand(OperatorKind.Restart));
            Assert.AreEqual(RunPhase.Lobby, _run.Phase);
        }

        [Test]
        public void Removing_all_the_time_explodes()
        {
            StartRun();
            SkipIntro();
            _run.Operator(new OperatorCommand(OperatorKind.Time, -3600));
            Assert.AreEqual(RunPhase.Exploded, _run.Phase);
        }

        [Test]
        public void Checkpoint_round_trip()
        {
            StartRun(seed: 777);
            SkipIntro();
            _run.ExhibitSolved(ExhibitId.Safe);
            _run.Penalty("x");
            _run.Tick(30f);
            var snap = _run.Save();
            var json = UnityEngine.JsonUtility.ToJson(snap);
            var back = UnityEngine.JsonUtility.FromJson<RunSnapshot>(json);
            Assert.IsTrue(RunLogic.CanResume(back));

            var resumed = new RunLogic();
            resumed.SetLink(true, true);
            resumed.Resume(back);
            Assert.AreEqual((RunPhase.Exhibit, ExhibitId.GlassWall, 777), (resumed.Phase, resumed.CurrentExhibit, resumed.Seed));
            Assert.AreEqual(_run.RemainingMs, resumed.RemainingMs, 0.001);
            Assert.AreEqual(1, resumed.Stats[1].errors);
            Assert.IsTrue(resumed.Stats[0].solved);
        }

        [Test]
        public void Nothing_to_resume_before_the_first_exhibit()
        {
            StartRun();
            Assert.IsFalse(RunLogic.CanResume(_run.Save()));
            Assert.IsFalse(RunLogic.CanResume(null));
        }
    }

    public class SeededRandomTests
    {
        [Test]
        public void Same_seed_same_numbers()
        {
            var a = new SeededRandom(1234);
            var b = new SeededRandom(1234);
            for (int i = 0; i < 100; i++) Assert.AreEqual(a.Next(1000), b.Next(1000));
        }

        [Test]
        public void Different_seeds_differ_and_ranges_hold()
        {
            var a = new SeededRandom(1);
            var b = new SeededRandom(2);
            int same = 0;
            for (int i = 0; i < 100; i++) if (a.Next(1000) == b.Next(1000)) same++;
            Assert.Less(same, 10);
            var r = new SeededRandom(5);
            var seen = new HashSet<int>();
            for (int i = 0; i < 1000; i++) { int v = r.Range(3, 7); Assert.That(v, Is.InRange(3, 6)); seen.Add(v); }
            Assert.AreEqual(4, seen.Count);
        }

        [Test]
        public void Per_exhibit_generators_are_independent()
        {
            Assert.AreEqual(SeededRandom.For(9, ExhibitId.Safe).Next(1 << 30), SeededRandom.For(9, ExhibitId.Safe).Next(1 << 30));
            Assert.AreNotEqual(SeededRandom.For(9, ExhibitId.Safe).Next(1 << 30), SeededRandom.For(9, ExhibitId.Monolith).Next(1 << 30));
        }
    }
}
