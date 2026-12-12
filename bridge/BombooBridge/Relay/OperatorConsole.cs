using System.Text;

namespace Bomboo.Bridge.Relay;

/// <summary>
/// The operator's console (STRUCTURE_PLAN §9): typed commands, and with <c>--virtual</c> the board's
/// buttons (arrow keys) and knob (<c>[</c> <c>]</c>).
/// </summary>
public sealed class OperatorConsole(BridgeHost host)
{
    private const int KnobStep = 64;
    private readonly StringBuilder _typed = new();

    /// <summary>Runs one command. Returns false to quit.</summary>
    public bool Execute(string input)
    {
        var cmd = OperatorCommand.Parse(input);
        var log = host.Log;
        var board = host.Virtual;
        switch (cmd.Kind)
        {
            case OperatorKind.Error:
                if (cmd.Error is { Length: > 0 }) log.Print(cmd.Error);
                break;
            case OperatorKind.ToQuest:
                if (!host.SendOperator(cmd.QuestLine!)) log.Print("No Quest is connected.");
                else log.Event($"Operator: {input.Trim()}");
                break;
            case OperatorKind.Status: log.Print(host.Status()); break;
            case OperatorKind.Help: log.Print(OperatorCommand.Help); break;
            case OperatorKind.Quit: return false;
            case OperatorKind.Quiet: log.ShowTraffic = false; log.Print("Protocol lines hidden (still in the log file)."); break;
            case OperatorKind.Verbose: log.ShowTraffic = true; log.Print("Protocol lines shown."); break;
            case OperatorKind.Lcd:
                if (board is not null) { log.Print(board.Render()); break; }
                var rows = host.ReadLcd(TimeSpan.FromMilliseconds(500));
                log.Print(rows is null
                    ? (host.Relay.IsUp ? "The board didn't answer LCD? (it needs firmware v2)." : "The Arduino isn't connected.")
                    : $"  │{rows[0],-16}│\n  │{rows[1],-16}│");
                break;
            case OperatorKind.Press or OperatorKind.Knob or OperatorKind.Unplug or OperatorKind.Plug when board is null:
                log.Print("That's for the virtual board (--virtual).");
                break;
            case OperatorKind.Press: board!.Press(cmd.Arg![0]); break;
            case OperatorKind.Knob:
                var k = cmd.Arg!.Split(',');
                if (k.Length == 2) board!.Turn(int.Parse(k[1]), int.Parse(k[0])); else board!.Turn(int.Parse(k[0]));
                break;
            case OperatorKind.Unplug: board!.Unplug(); log.Event("Virtual board unplugged."); break;
            case OperatorKind.Plug: board!.Plug(); log.Event("Virtual board plugged in (it boots fresh)."); break;
        }
        return true;
    }

    /// <summary>Reads commands until "quit", Ctrl+C or the end of input.</summary>
    public void Run(CancellationToken ct)
    {
        if (host.Virtual is not null) host.Virtual.DisplayChanged += () => host.Log.Print(host.Virtual.Render());

        if (Console.IsInputRedirected || host.Virtual is null)
        {
            while (!ct.IsCancellationRequested)
            {
                var line = ReadLineCancellable(ct);
                if (line is null)
                {
                    // No more input (run in the background, or input from a file): keep bridging until Ctrl+C.
                    ct.WaitHandle.WaitOne();
                    return;
                }
                if (!Execute(line)) return;
            }
            return;
        }

        // Virtual board, interactive: keys act on the board as soon as they're pressed.
        while (!ct.IsCancellationRequested)
        {
            if (!Console.KeyAvailable) { ct.WaitHandle.WaitOne(15); continue; }
            var key = Console.ReadKey(intercept: true);
            switch (key.Key)
            {
                case ConsoleKey.UpArrow: host.Virtual.Press('U'); continue;
                case ConsoleKey.LeftArrow: host.Virtual.Press('L'); continue;
                case ConsoleKey.RightArrow: host.Virtual.Press('R'); continue;
                case ConsoleKey.DownArrow: host.Virtual.Press('D'); continue;
                case ConsoleKey.Enter:
                    Console.WriteLine();
                    var line = _typed.ToString();
                    _typed.Clear();
                    if (!Execute(line)) return;
                    continue;
                case ConsoleKey.Backspace:
                    if (_typed.Length > 0) { _typed.Length--; Console.Write("\b \b"); }
                    continue;
            }
            if (key.KeyChar == '[') { host.Virtual.Turn(-KnobStep); continue; }
            if (key.KeyChar == ']') { host.Virtual.Turn(KnobStep); continue; }
            if (!char.IsControl(key.KeyChar)) { _typed.Append(key.KeyChar); Console.Write(key.KeyChar); }
        }
    }

    private static string? ReadLineCancellable(CancellationToken ct)
    {
        var read = Task.Run(Console.ReadLine);
        try { read.Wait(ct); }
        catch (OperationCanceledException) { return null; }
        return read.Result;
    }
}
