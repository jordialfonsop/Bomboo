namespace Bomboo.Bridge.Relay;

public enum OperatorKind { ToQuest, Status, Lcd, Help, Quit, Quiet, Verbose, Press, Knob, Unplug, Plug, Error }

/// <summary>
/// A command typed in the bridge console (STRUCTURE_PLAN §9). Game commands go to the Quest as
/// <c>OP,…</c> lines and the Quest stays the authority: OP,SKIP · OP,TIME,±s · OP,PAUSE · OP,RESUME · OP,RESTART ·
/// OP,GOTO,n · OP,DIFF,level · OP,SOLVE.
/// </summary>
public sealed record OperatorCommand(OperatorKind Kind, string? QuestLine = null, string? Arg = null, string? Error = null)
{
    public const string Help = """
        Commands
          status           Connections and link statistics
          lcd              What the bomb's LCD shows
          skip             Skip the current exhibit (in the lobby: start a run)
          solve            Solve the current exhibit, as if the players had
          goto 3           Start a fresh run straight at exhibit 1-5 (debugging one puzzle)
          diff easy        Difficulty for the next run: easy, normal or hard
          volume 40        The headset's sound, 0-100 % (0 mutes it)
          enter            Count the Explorer as in the current wing
          poke eye         Poke a part of the current exhibit (testing: eye, R, B, G, Y, hit, L, end, P23, …)
          time +60         Add (or with -, remove) seconds from the timer
          pause / resume   Pause or resume the run (in the lobby, resume carries on an interrupted run)
          restart          Back to the lobby
          quiet / verbose  Hide or show the protocol lines
          quit             Stop the bridge
        Virtual board only (--virtual)
          arrow keys, or press U|L|R|D    Buttons
          [ and ], or knob -64|+64        Turn the knob (knob a0|a1|a2 +64: A0 digit, A1 slot, A2 potentiometer)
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
            case "solve": return new(OperatorKind.ToQuest, "OP,SOLVE");
            case "goto":
                if (arg is null || !int.TryParse(arg, out var n) || n < 1 || n > 5) return new(OperatorKind.Error, Error: "Usage: goto 1..5 (1 Safe, 2 Glass Wall, 3 Sequence, 4 Maat, 5 Finale)");
                return new(OperatorKind.ToQuest, $"OP,GOTO,{n}");
            case "volume" or "vol":
                if (arg is null || !int.TryParse(arg.TrimEnd('%'), out var vol) || vol < 0 || vol > 100) return new(OperatorKind.Error, Error: "Usage: volume 0..100");
                return new(OperatorKind.ToQuest, $"OP,VOL,{vol}");
            case "diff" or "difficulty":
                var level = arg?.ToUpperInvariant();
                if (level is not ("EASY" or "NORMAL" or "HARD")) return new(OperatorKind.Error, Error: "Usage: diff easy|normal|hard");
                return new(OperatorKind.ToQuest, $"OP,DIFF,{level}");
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
            {
                // knob +64 turns the control the current exhibit uses most; knob a0|a1|a2 +64 names one.
                string? which = null, amount = arg;
                if (arg is "a0" or "a1" or "a2" or "A0" or "A1" or "A2") { which = arg[1..]; amount = parts.Length > 2 ? parts[2] : null; }
                if (amount is null || !int.TryParse(amount, out _)) return new(OperatorKind.Error, Error: "Usage: knob +64, or knob a0|a1|a2 +64 (A0 digit, A1 slot, A2 potentiometer)");
                return new(OperatorKind.Knob, Arg: which is null ? amount : $"{which},{amount}");
            }
            default: return new(OperatorKind.Error, Error: $"Unknown command '{parts[0]}'. Type help.");
        }
    }
}
