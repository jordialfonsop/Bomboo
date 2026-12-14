using System;
using Bomboo.Net;
using UnityEngine;

namespace Bomboo.Core
{
    public enum ExhibitState
    {
        /// <summary>Not this exhibit's turn: its wing sleeps (dim, "glass covered").</summary>
        Dormant,
        /// <summary>Current: the LCD shows its NAV icon; its metal shutter waits for the key.</summary>
        Awake,
        /// <summary>The key opened its shutter: the bomb console runs the exhibit's mode.</summary>
        Engaged,
        /// <summary>Solved (or skipped): its display case is open.</summary>
        Done,
    }

    /// <summary>
    /// One exhibit (GAMEPLAY_PLAN §3). The puzzle rules live in a plain logic class; this connects them to the
    /// wing, the visuals and <see cref="BombLink"/>. The GameManager wakes it; the key turned in its keyhole
    /// (<see cref="KeySlot"/>) engages it and opens its shutter. Once it's solved, the key for the next exhibit
    /// appears at <see cref="keySpot"/>.
    /// </summary>
    public abstract class ExhibitBase : MonoBehaviour
    {
        [Tooltip("How close (metres, on the floor) the Explorer's head counts as 'at the exhibit' (the Maat's start platform).")]
        public float wingRadius = 1.2f;
        [Tooltip("Where the key for the next exhibit appears once this one is solved (its case, the safe, the dispenser).")]
        public Transform keySpot;
        [Tooltip("Seconds from solving to the key showing (the case or the safe door opening).")]
        public float keyDelay = 2f;

        /// <summary>The key has opened it (it's being played, or solved).</summary>
        public bool Unlocked => State == ExhibitState.Engaged || State == ExhibitState.Done;

        public enum KeyResult { Opened, WrongLock, AlreadyOpen }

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

        protected virtual void Update() { }

        /// <summary>
        /// The key turned in this exhibit's keyhole: if it's the exhibit in play its shutter opens and the console
        /// gets its mode; one that isn't in play yet is the wrong lock (the caller takes the time off).
        /// </summary>
        public KeyResult UseKey()
        {
            if (State == ExhibitState.Awake) { ForceEnterWing(); return KeyResult.Opened; }
            return State == ExhibitState.Dormant ? KeyResult.WrongLock : KeyResult.AlreadyOpen;
        }

        /// <summary>Engages the exhibit without the key (the operator's "enter", tests, the sandbox).</summary>
        public void ForceEnterWing()
        {
            if (State != ExhibitState.Awake) return;
            SetState(ExhibitState.Engaged);
            OnEnterWing();
        }

        // ---------- For exhibits ----------

        /// <summary>Became current: build the puzzle from <c>Run.Seed</c>, wake the set-piece.</summary>
        protected virtual void OnWake() { }
        /// <summary>The key opened it: send the bomb console the exhibit's mode.</summary>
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
