namespace Bomboo.Bridge.Relay;

public enum OperatorKind { ToQuest, Status, Lcd, Help, Quit, Quiet, Verbose, Press, Knob, Unplug, Plug, Error }

/// <summary>
/// A command typed in the bridge console (STRUCTURE_PLAN §9). Game commands go to the Quest as
/// <c>OP,…</c> lines and the Quest stays the authority: OP,SKIP · OP,TIME,±s · OP,PAUSE · OP,RESUME · OP,RESTART.
/// </summary>
public sealed record OperatorCommand(OperatorKind Kind, string? QuestLine = null, string? Arg = null, string? Error = null)
{
    public const string Help = """
        Commands
          status           Connections and link statistics
          lcd              What the bomb's LCD shows
          skip             Skip the current exhibit (in the lobby: start a run)
          enter            Count the Explorer as in the current wing
          poke eye         Poke a part of the current exhibit (testing: eye, R, B, G, Y, …)
          time +60         Add (or with -, remove) seconds from the timer
          pause / resume   Pause or resume the run
          restart          Back to the lobby
          quiet / verbose  Hide or show the protocol lines
          quit             Stop the bridge
        Virtual board only (--virtual)
          arrow keys, or press U|L|R|D    Buttons
          [ and ], or knob -64|+64        Turn the knob
          unplug / plug                   Simulate the USB cable
        """;

    public static OperatorCommand Parse(string input)
    {
        var parts = input.Trim().Split(' ', StringSplitOptions.RemoveEmptyEntries);
        if (parts.Length == 0) return new(OperatorKind.Error, Error: "");
        var word = parts[0].ToLowerInvariant();
        var arg = parts.Length > 1 ? parts[1] : null;

        switch (word)
        {
            case "skip": return new(OperatorKind.ToQuest, "OP,SKIP");
            case "enter": return new(OperatorKind.ToQuest, "OP,ENTER");
            case "poke":
                if (arg is null || arg.Length > 12 || !arg.All(char.IsLetterOrDigit)) return new(OperatorKind.Error, Error: "Usage: poke eye (or R, B, G, Y, …: a part of the current exhibit)");
                return new(OperatorKind.ToQuest, $"OP,POKE,{arg.ToUpperInvariant()}");
            case "pause": return new(OperatorKind.ToQuest, "OP,PAUSE");
            case "resume": return new(OperatorKind.ToQuest, "OP,RESUME");
            case "restart": return new(OperatorKind.ToQuest, "OP,RESTART");
            case "time":
                if (arg is null || !int.TryParse(arg, out var seconds) || seconds == 0 || Math.Abs(seconds) > 3600)
                    return new(OperatorKind.Error, Error: "Usage: time +60 (or time -30)");
                return new(OperatorKind.ToQuest, $"OP,TIME,{seconds:+0;-0}");
            case "status": return new(OperatorKind.Status);
            case "lcd": return new(OperatorKind.Lcd);
            case "help" or "?": return new(OperatorKind.Help);
            case "quit" or "exit": return new(OperatorKind.Quit);
            case "quiet": return new(OperatorKind.Quiet);
            case "verbose": return new(OperatorKind.Verbose);
            case "unplug": return new(OperatorKind.Unplug);
            case "plug": return new(OperatorKind.Plug);
            case "press":
                if (arg is not { Length: 1 } || "ULRDulrd".IndexOf(arg[0]) < 0)
                    return new(OperatorKind.Error, Error: "Usage: press U|L|R|D");
                return new(OperatorKind.Press, Arg: arg.ToUpperInvariant());
            case "knob":
                if (arg is null || !int.TryParse(arg, out _)) return new(OperatorKind.Error, Error: "Usage: knob +64 (or knob -64)");
                return new(OperatorKind.Knob, Arg: arg);
            default: return new(OperatorKind.Error, Error: $"Unknown command '{parts[0]}'. Type help.");
        }
    }
}
