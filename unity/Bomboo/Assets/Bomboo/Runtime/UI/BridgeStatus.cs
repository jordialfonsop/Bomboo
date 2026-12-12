using Bomboo.Core;
using Bomboo.Museum;
using Bomboo.Net;
using UnityEngine;

namespace Bomboo.UI
{
    /// <summary>
    /// Tells the laptop bridge where the game is, for the operator's app (Bomboo Control). The bridge keeps these
    /// lines and never passes them to the bomb console.
    /// <list type="bullet">
    /// <item><c>STATE,&lt;phase&gt;,&lt;exhibit 0–5&gt;,&lt;exhibit id&gt;,&lt;exhibit state&gt;,&lt;seconds left&gt;,&lt;difficulty&gt;,&lt;pause reasons&gt;,&lt;errors&gt;,&lt;seed&gt;,&lt;saved run's exhibit or 0&gt;</c>:
    /// at once when it changes, and every second while the timer runs.</item>
    /// <item><c>INFO,&lt;key&gt;,&lt;text&gt;</c> (APP, ROOM, BATTERY, HZ, RTT): every 5 s, and at once when the room changes.</item>
    /// </list>
    /// </summary>
    public sealed class BridgeStatus : MonoBehaviour
    {
        string _lastState = "", _lastRoom = "";
        float _sinceState, _sinceInfo = 99f;
        bool _wasUp;

        void Update()
        {
            var link = BombLink.Current;
            var game = GameManager.Instance;
            bool up = link != null && link.State != LinkState.NoLaptop;
            if (!up) { _wasUp = false; return; }
            if (!_wasUp) { _lastState = ""; _sinceInfo = 99f; _wasUp = true; }   // a fresh bridge gets everything at once

            _sinceState += Time.unscaledDeltaTime;
            _sinceInfo += Time.unscaledDeltaTime;

            if (game)
            {
                var state = State(game);
                if (state != _lastState || _sinceState >= 1f)
                {
                    if (link.SendToBridge(state)) { _lastState = state; _sinceState = 0; }
                }
            }

            var room = Clean(MuseumLayout.Status);
            if (_sinceInfo >= 5f || room != _lastRoom)
            {
                _sinceInfo = 0;
                _lastRoom = room;
                link.SendToBridge("INFO,APP," + Clean(Application.version));
                link.SendToBridge("INFO,ROOM," + room);
                float battery = SystemInfo.batteryLevel;
                if (battery >= 0) link.SendToBridge($"INFO,BATTERY,{Mathf.RoundToInt(battery * 100)}");
                float hz = OVRManager.display != null ? OVRManager.display.displayFrequency : 0f;
                if (hz > 0) link.SendToBridge($"INFO,HZ,{hz:0}");
                if (link.RoundTripMs > 0) link.SendToBridge($"INFO,RTT,{link.RoundTripMs:0}");
                if (HeadsetVolume.Percent >= 0) link.SendToBridge($"INFO,VOL,{HeadsetVolume.Percent}");
            }
        }

        static string State(GameManager game)
        {
            var run = game.Logic;
            bool inExhibit = run.Phase == RunPhase.Exhibit;
            int n = inExhibit ? run.ExhibitIndex + 1 : 0;
            string id = inExhibit ? run.CurrentExhibit.ToString() : "-";
            string exState = "-";
            if (inExhibit)
                foreach (var e in game.AllExhibits)
                    if (e != null && e.Id == run.CurrentExhibit) { exState = e.State.ToString(); break; }
            string pause = run.IsPaused ? run.Pause.ToString().Replace(", ", "+") : "None";
            int secs = Mathf.CeilToInt((float)(run.RemainingMs / 1000.0));
            int saved = game.PendingResume != null ? game.PendingResume.exhibitIndex + 1 : 0;   // an interrupted run that can be resumed
            return $"STATE,{run.Phase},{n},{id},{exState},{secs},{run.Difficulty},{pause},{run.TotalErrors},{run.Seed},{saved}";
        }

        /// <summary>No commas or line breaks inside a field.</summary>
        /// <summary>One field: no commas or line breaks, plain ASCII (the link is ASCII), at most 200 characters.</summary>
        static string Clean(string s)
        {
            var sb = new System.Text.StringBuilder();
            foreach (var c in s ?? "")
            {
                if (c == ',') sb.Append(';');
                else if (c == '\n' || c == '\r') sb.Append(' ');
                else if (c == '\u2026') sb.Append("...");
                else if (c == '\u00b7' || c == '\u2014' || c == '\u2013') sb.Append('-');
                else if (c == '\u00d7') sb.Append('x');
                else if (c >= ' ' && c < 127) sb.Append(c);
            }
            return sb.Length > 200 ? sb.ToString(0, 200) : sb.ToString();
        }
    }
}
