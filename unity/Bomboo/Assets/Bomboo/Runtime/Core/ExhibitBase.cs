using System;
using Bomboo.Net;
using UnityEngine;

namespace Bomboo.Core
{
    public enum ExhibitState
    {
        /// <summary>Not this exhibit's turn: its wing sleeps (dim, "glass covered").</summary>
        Dormant,
        /// <summary>Current: the LCD shows its NAV icon and the wing is awake, but the Explorer isn't there yet.</summary>
        Awake,
        /// <summary>The Explorer is in the wing: the bomb console runs the exhibit's mode.</summary>
        Engaged,
        /// <summary>Solved (or skipped): its display case is open.</summary>
        Done,
    }

    /// <summary>
    /// One exhibit (GAMEPLAY_PLAN §3). The puzzle rules live in a plain logic class; this connects them to the
    /// wing, the visuals and <see cref="BombLink"/>. The GameManager wakes it; entering the wing (the Explorer's
    /// head within <see cref="wingRadius"/> of this transform, on the floor plane) engages it.
    /// </summary>
    public abstract class ExhibitBase : MonoBehaviour
    {
        [Tooltip("How close (metres, on the floor) the Explorer's head must come to count as 'in the wing'.")]
        public float wingRadius = 1.2f;

        public abstract ExhibitId Id { get; }
        public NavIcon Icon => Exhibits.Icon(Id);
        public ExhibitState State { get; private set; } = ExhibitState.Dormant;
        public event Action<ExhibitState> StateChanged;

        protected GameManager Game { get; private set; }
        protected RunLogic Run => Game.Logic;
        protected static BombLink Bomb => BombLink.Current;

        /// <summary>The Explorer's head, for wing entry and the exhibit's own checks.</summary>
        protected static Transform Head => Camera.main ? Camera.main.transform : null;

        internal void Wake(GameManager game)
        {
            Game = game;
            SetState(ExhibitState.Awake);
            OnWake();
        }

        internal void Finish()
        {
            if (State == ExhibitState.Done) return;
            SetState(ExhibitState.Done);
            OnFinished();
        }

        internal void ResetExhibit()
        {
            SetState(ExhibitState.Dormant);
            OnReset();
        }

        void SetState(ExhibitState s)
        {
            if (s == State) return;
            State = s;
            StateChanged?.Invoke(s);
        }

        protected virtual void Update()
        {
            if (State != ExhibitState.Awake || Head == null || (Game != null && Game.Logic.IsPaused)) return;
            var d = Head.position - transform.position;
            d.y = 0;
            if (d.sqrMagnitude <= wingRadius * wingRadius)
            {
                SetState(ExhibitState.Engaged);
                OnEnterWing();
            }
        }

        /// <summary>Lets tests, the sandbox and the debug page engage the exhibit without walking there.</summary>
        public void ForceEnterWing()
        {
            if (State != ExhibitState.Awake) return;
            SetState(ExhibitState.Engaged);
            OnEnterWing();
        }

        // ---------- For exhibits ----------

        /// <summary>Became current: build the puzzle from <c>Run.Seed</c>, wake the set-piece.</summary>
        protected virtual void OnWake() { }
        /// <summary>The Explorer arrived: send the bomb console the exhibit's mode.</summary>
        protected abstract void OnEnterWing();
        /// <summary>The console reset or reconnected while engaged: send the mode and state again.</summary>
        public virtual void ResendState() { if (State == ExhibitState.Engaged) OnEnterWing(); }
        protected virtual void OnFinished() { }
        protected virtual void OnReset() { }

        /// <summary>A line from the console while this exhibit is engaged (DIAL, SAFE,TRY, …).</summary>
        public virtual void OnBombMessage(Message m) { }
        /// <summary>The operator's "poke &lt;target&gt;": acts as if the Explorer poked it. True if there was one.</summary>
        public virtual bool DebugPoke(string target) => false;
        /// <summary>A console button while this exhibit is engaged.</summary>
        public virtual void OnButton(BombButton button, bool down) { }

        /// <summary>A wrong answer: −15 s and feedback on both sides.</summary>
        protected void Penalty(string reason) => Run.Penalty(reason);
        /// <summary>Solved: the display case unlocks and the next exhibit wakes.</summary>
        protected void Complete()
        {
            if (Id != ExhibitId.Finale) FeedbackService.Play(FeedbackEvent.ExhibitSolved, transform.position);   // the finale ends in DEFUSED
            Run.ExhibitSolved(Id);
        }
        /// <summary>A right step: the shared chime and pulse (GAMEPLAY_PLAN §6).</summary>
        protected void Correct(Vector3 at) => FeedbackService.Play(FeedbackEvent.Correct, at);
    }
}
