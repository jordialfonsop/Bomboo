namespace Bomboo.Bridge.Relay;

/// <summary>
/// Where the game is, from the Quest's <c>STATE,…</c> line (sent every second while the bridge is connected):
/// <c>STATE,&lt;phase&gt;,&lt;exhibit 0–5&gt;,&lt;exhibit id&gt;,&lt;exhibit state&gt;,&lt;seconds left&gt;,&lt;difficulty&gt;,&lt;pause reasons&gt;,&lt;errors&gt;,&lt;seed&gt;[,&lt;saved&gt;]</c>.
/// Saved is the exhibit (1–5) of an interrupted run that can be resumed, or 0.
/// Phases: Connecting, Lobby, Intro, Exhibit, Defused, Exploded, Results. Exhibit states: Dormant, Awake (the wing
/// waits for the Explorer), Engaged (the puzzle is on), Done. Pause reasons: None, or e.g. "Operator+HeadsetOff".
/// </summary>
public sealed record QuestState(string Phase, int Exhibit, string ExhibitId, string ExhibitState, int SecondsLeft,
    string Difficulty, string Pause, int Errors, int Seed, int Saved = 0)
{
    public bool IsPaused => Pause != "None";
    public bool IsRunning => Phase is "Intro" or "Exhibit";

    /// <summary>Everything but the timer: a change here is worth a line in the log.</summary>
    public string Summary => $"{Phase} {Exhibit} {ExhibitId} {ExhibitState} {Difficulty} {Pause} {Errors} {Saved}";

    public static bool TryParse(string line, out QuestState state)
    {
        state = null!;
        var f = line.Split(',');
        if (f.Length < 10 || f[0] != "STATE") return false;
        if (!int.TryParse(f[2], out var exhibit) || !int.TryParse(f[5], out var secs) ||
            !int.TryParse(f[8], out var errors) || !int.TryParse(f[9], out var seed)) return false;
        int saved = f.Length > 10 && int.TryParse(f[10], out var s) ? s : 0;
        state = new QuestState(f[1], exhibit, f[3], f[4], secs, f[6], f[7], errors, seed, saved);
        return true;
    }

    /// <summary>The five exhibits in order (1–5), as the Quest names them, with their wing.</summary>
    public static readonly (string Id, string Title, string Wing)[] Exhibits =
    [
        ("Safe", "The Safe", "Renaissance Art"),
        ("GlassWall", "The Glass Wall", "Natural History"),
        ("Monolith", "The Alternating Sequence", "Prehistory"),
        ("MaatBridge", "The Trials of Maat", "Ancient Egypt"),
        ("Finale", "The Cable Defusal", "Main Hall"),
    ];
}
