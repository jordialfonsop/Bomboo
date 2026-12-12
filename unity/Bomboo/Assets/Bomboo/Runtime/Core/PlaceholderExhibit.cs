using Bomboo.Net;
using UnityEngine;

namespace Bomboo.Core
{
    /// <summary>
    /// Stand-in for an exhibit until its real one is built (P3 "done when"): entering the wing sends the
    /// exhibit's mode; ▶ (RIGHT) on the bomb console solves it, ◀ (LEFT) is a wrong answer (−15 s).
    /// </summary>
    public sealed class PlaceholderExhibit : ExhibitBase
    {
        [SerializeField] ExhibitId exhibit;
        [SerializeField] TMPro.TMP_Text label;

        public override ExhibitId Id => exhibit;

        public void Configure(ExhibitId id, TMPro.TMP_Text text)
        {
            exhibit = id;
            label = text;
            Show("");
        }

        void Show(string extra)
        {
            if (label) label.text = $"{Exhibits.Wing(Id)}\n{Id}{(extra.Length > 0 ? "\n" + extra : "")}";
        }

        protected override void OnWake() => Show("awake: come here");
        protected override void OnEnterWing()
        {
            Bomb?.SetMode(Exhibits.Mode(Id));
            Show("RIGHT button on the bomb console solves\nLEFT = wrong answer (-15 s)");
        }
        protected override void OnFinished() => Show("solved");
        protected override void OnReset() => Show("");

        public override void OnButton(BombButton button, bool down)
        {
            if (!down) return;
            if (button == BombButton.Right) Complete();
            else if (button == BombButton.Left) Penalty("placeholder: wrong answer");
        }
    }
}
