using System.Linq;
using System.Text;
using Bomboo.Core;
using Bomboo.Net;
using UnityEngine;

namespace Bomboo.Museum
{
    /// <summary>
    /// The Main Hall's greybox displays: the bomb's countdown, and a status board for the Explorer and the
    /// operator (connection, bomb-console warnings, run state, pause reasons, the room layout). Stands in for
    /// the wrist menu's connection panel until it's built.
    /// </summary>
    public sealed class MainHallDisplay : MonoBehaviour
    {
        public TextMesh bombTimer;
        public TextMesh board;
        public Renderer bombLight;

        static readonly int BaseColor = Shader.PropertyToID("_BaseColor");
        MaterialPropertyBlock _block;
        float _nextLog;

        void Update()
        {
            var game = GameManager.Instance;
            var run = game ? game.Logic : null;
            var link = BombLink.Current;

            if (bombTimer && run != null)
            {
                bool live = run.IsRunning || run.Phase == RunPhase.Defused || run.Phase == RunPhase.Exploded;
                int s = Mathf.CeilToInt((float)(run.RemainingMs / 1000.0));
                bool blinkOff = run.Hurry && !run.IsPaused && Time.time % 1f > 0.6f;
                bombTimer.text = !live ? "--:--" : blinkOff ? "" : $"{s / 60:00}:{s % 60:00}";
                bombTimer.color = run.Phase == RunPhase.Defused ? Color.green : run.Hurry || run.Phase == RunPhase.Exploded ? Color.red : new Color(1f, 0.6f, 0.1f);
            }
            if (bombLight && run != null)
            {
                _block ??= new MaterialPropertyBlock();
                var c = run.Phase == RunPhase.Defused ? Color.green : run.IsRunning ? (run.Hurry ? Color.red : new Color(1f, 0.35f, 0.05f)) : new Color(0.3f, 0.1f, 0.05f);
                bombLight.GetPropertyBlock(_block);
                _block.SetColor(BaseColor, c);
                bombLight.SetPropertyBlock(_block);
            }
            if (board) board.text = Describe(game, run, link);

            if (Time.time >= _nextLog)
            {
                _nextLog = Time.time + 10f;
                Debug.Log("[Bomboo] Status: " + Describe(game, run, link).Replace("\n", " | "));
            }
        }

        static string Describe(GameManager game, RunLogic run, BombLink link)
        {
            var sb = new StringBuilder();
            if (link == null) sb.AppendLine("Link: off");
            else
            {
                var rtt = double.IsNaN(link.RoundTripMs) ? "" : $" ({link.RoundTripMs:F0} ms)";
                sb.AppendLine(link.State == LinkState.NoLaptop ? $"Laptop: searching… {link.TransportStatus}" :
                              link.State == LinkState.NoBombConsole ? $"Laptop OK{rtt} · Bomb console X (plug it in)" :
                              $"Laptop OK{rtt} · Bomb console OK {link.BoardPort}");
                if (link.State == LinkState.Ready) foreach (var w in link.Warnings.Take(3)) sb.AppendLine("! " + w);
            }
            if (run != null)
            {
                string phase = run.Phase switch
                {
                    RunPhase.Connecting => "Waiting for the laptop and the bomb console",
                    RunPhase.Lobby => $"LOBBY ({run.Difficulty}): Defuser presses a button {(run.DefuserReady ? "OK" : "…")}, Explorer pokes START {(run.ExplorerReady ? "OK" : "…")}",
                    RunPhase.Intro => "The bomb is armed…",
                    RunPhase.Exhibit => $"Exhibit {run.ExhibitIndex + 1}/5: {run.CurrentExhibit} — find the {Exhibits.Wing(run.CurrentExhibit)} wing",
                    RunPhase.Defused => "DEFUSED!",
                    RunPhase.Exploded => "BOOM",
                    _ => $"Results: {game.LastResult}, {run.TotalErrors} errors. RIGHT button on the console to play again",
                };
                sb.AppendLine(phase);
                if (run.IsPaused) sb.AppendLine($"PAUSED: {run.Pause}");
                if (game.PendingResume != null && run.Phase == RunPhase.Lobby) sb.AppendLine("A saved run can be resumed: poke RESUME");
            }
            sb.Append(MuseumLayout.Status);
            return sb.ToString();
        }
    }
}
