using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.IO.Ports;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;
using Bomboo.Bridge.Relay;

namespace Bomboo.Control;

/// <summary>
/// Bomboo Control: the laptop side of the game in one window. It runs the bridge, shows whether the bomb console,
/// the Quest and the game are working (and what to do when they aren't), mirrors the console's screen, and has the
/// operator's tools: pause, time, difficulty, jumping straight to a puzzle, acting for the Explorer, an on-screen
/// console, checking and uploading the firmware, and the log.
/// </summary>
public partial class MainWindow : Window
{
    private readonly BridgeService _bridge = new();
    private readonly DispatcherTimer _timer = new() { Interval = TimeSpan.FromMilliseconds(250) };
    private readonly string? _repo = FirmwareTools.FindRepo();
    private readonly Border[] _steps = new Border[5];
    private string _pokeFor = "?";
    private string? _busy;            // "Checking the bomb console…", while the bridge is stopped for a tool
    private bool _lcdReading;
    private int _lcdMisses;
    private DateTime _lastLcd = DateTime.MinValue;
    private bool _settingDifficulty;
    private bool _settingKnob;
    private bool _settingVirtual;
    private bool _settingVolume;
    private int _volumeBeforeMute = 50;
    private DateTime _volumeSentAt = DateTime.MinValue;
    private readonly DispatcherTimer _volumeSend = new() { Interval = TimeSpan.FromMilliseconds(300) };
    private int _logLines;

    private static readonly Brush Good = Brush("#4CC27A"), Warn = Brush("#E3A33B"), Bad = Brush("#E0584F"), Dim = Brush("#A89F8E"),
        Brass = Brush("#D4AF5A"), BannerGood = Brush("#1F3A28"), BannerWarn = Brush("#3E3018"), BannerBad = Brush("#45221E");

    public MainWindow()
    {
        InitializeComponent();
        BuildSteps();
        BuildJumpButtons();
        RefreshPorts();
        LogPath.Text = "  " + _bridge.LogFolder;
        CliNote.Text = FirmwareTools.FindArduinoCli() is string cli ? $"arduino-cli: {cli}" : "arduino-cli not found: install Arduino IDE 2 to upload from here.";
        if (_repo is null) CliNote.Text += "\nThe firmware folder wasn't found next to this app: run it from the Bomboo repository to check or upload the firmware.";
        _bridge.Start(useVirtual: false);
        _timer.Tick += (_, _) => Refresh();
        _volumeSend.Tick += (_, _) => { _volumeSend.Stop(); SendVolume((int)VolumeSlider.Value); };
        _timer.Start();
        Refresh();
    }

    private static SolidColorBrush Brush(string hex) => (SolidColorBrush)new BrushConverter().ConvertFromString(hex)!;

    // ---------- Building ----------

    private void BuildSteps()
    {
        for (int i = 0; i < 5; i++)
        {
            var (_, title, wing) = QuestState.Exhibits[i];
            var panel = new StackPanel();
            panel.Children.Add(new TextBlock { Text = $"{i + 1}", FontSize = 20, FontWeight = FontWeights.Bold, Foreground = Dim });
            panel.Children.Add(new TextBlock { Text = title, FontWeight = FontWeights.SemiBold });
            panel.Children.Add(new TextBlock { Text = wing, Style = (Style)FindResource("Small") });
            _steps[i] = new Border { Child = panel, BorderThickness = new Thickness(2), CornerRadius = new CornerRadius(6), Padding = new Thickness(10, 8, 10, 8), Margin = new Thickness(0, 0, 8, 0), BorderBrush = Brush("#3A3226") };
            Steps.Items.Add(_steps[i]);
        }
    }

    private void BuildJumpButtons()
    {
        for (int i = 0; i < 5; i++)
        {
            var (_, title, wing) = QuestState.Exhibits[i];
            var b = new Button { Tag = i + 1, MinWidth = 170, Padding = new Thickness(12, 8, 12, 8) };
            var sp = new StackPanel();
            sp.Children.Add(new TextBlock { Text = $"{i + 1}. {title}", FontWeight = FontWeights.SemiBold });
            sp.Children.Add(new TextBlock { Text = wing, Style = (Style)FindResource("Small") });
            b.Content = sp;
            b.Click += Jump_Click;
            JumpButtons.Children.Add(b);
        }
    }

    // ---------- Every 250 ms ----------

    private void Refresh()
    {
        DrainLog();
        var host = _bridge.Host;
        var state = host?.GameState;
        bool boardUp = host?.Relay.IsUp == true;
        bool questUp = host?.QuestConnected == true;
        var info = host?.QuestInfo ?? new Dictionary<string, string>();
        info.TryGetValue("ROOM", out var room);
        bool roomBad = room is not null && (room.Contains("waiting", StringComparison.OrdinalIgnoreCase) || room.Contains("no room", StringComparison.OrdinalIgnoreCase) || room.Contains("Space Setup", StringComparison.OrdinalIgnoreCase));
        var ips = BridgeService.LocalAddresses().ToList();
        LaptopIp.Text = ips.Count > 0 ? $"This laptop: {string.Join(", ", ips)}" : "This laptop has no network: turn on Wi-Fi or the hotspot";

        // --- Bomb console card ---
        if (_busy is not null) Set(BoardDot, BoardLine, BoardHint, Warn, "Busy", _busy);
        else if (host is null) Set(BoardDot, BoardLine, BoardHint, Bad, "Bridge not running", "See the message below.");
        else if (boardUp)
        {
            var (fw, caps) = Hello(host.Relay.Hello);
            var where = _bridge.UsingVirtual ? "On-screen console" : $"Connected on {host.Relay.BoardName}";
            if (!caps.Any(c => c.StartsWith("LCD", StringComparison.Ordinal)))
                Set(BoardDot, BoardLine, BoardHint, Warn, where, NoScreenHint(caps));
            else if (caps.Contains("LCD:TEXT"))
                Set(BoardDot, BoardLine, BoardHint, Warn, where, "The screen works but its backlight chip doesn't answer, so it may be too dark to read. Re-seat the LCD's Grove cable.");
            else if (!caps.Any(c => c.StartsWith("POT", StringComparison.Ordinal)))
                Set(BoardDot, BoardLine, BoardHint, Warn, where, "The knob isn't reported: check its Grove cable (A0).");
            else
                Set(BoardDot, BoardLine, BoardHint, Good, where, $"Firmware v{fw} · {Caps(caps, brief: true)}");
        }
        else Set(BoardDot, BoardLine, BoardHint, Bad, "Not found", "Plug it into a USB port of this laptop. Close the Arduino IDE's Serial Monitor if it's open.");

        // --- Quest card ---
        if (host is null) Set(QuestDot, QuestLine, QuestHint, Bad, "—", "");
        else if (questUp)
        {
            var bits = new List<string>();
            if (info.TryGetValue("BATTERY", out var bat)) bits.Add($"battery {bat}%");
            if (info.TryGetValue("HZ", out var hz)) bits.Add($"{hz} Hz");
            if (info.TryGetValue("RTT", out var rtt)) bits.Add($"ping {rtt} ms");
            if (info.TryGetValue("APP", out var app)) bits.Add($"app {app}");
            var where = host.QuestEndpoint?.Split(':')[0];
            if (roomBad) Set(QuestDot, QuestLine, QuestHint, Warn, $"Connected ({where})", "The room isn't set up: on the Quest, run Settings → Physical space → Space Setup, then restart Bomboo.");
            else Set(QuestDot, QuestLine, QuestHint, Good, $"Connected ({where})", string.Join(" · ", bits) + (room is null ? "" : "\n" + room.Replace("Museum: ", "")));
        }
        else Set(QuestDot, QuestLine, QuestHint, Bad, "Not connected",
            $"Start Bomboo on the Quest, on the same Wi-Fi as this laptop{(ips.Count > 0 ? $" ({ips[0]})" : "")}. It finds the laptop by itself.");

        // --- Headset sound: follows the Quest's report unless it was just changed here ---
        bool hasVol = questUp && info.TryGetValue("VOL", out var volText) && int.TryParse(volText, out _);
        VolumeSlider.IsEnabled = MuteBox.IsEnabled = hasVol;
        if (hasVol && (DateTime.Now - _volumeSentAt).TotalSeconds > 7 && !VolumeSlider.IsMouseCaptureWithin && int.TryParse(info["VOL"], out var vol))
        {
            _settingVolume = true;
            VolumeSlider.Value = vol;
            MuteBox.IsChecked = vol == 0;
            _settingVolume = false;
        }
        VolumeText.Text = hasVol ? $"{(int)VolumeSlider.Value} %" : "—";

        // --- Game card, banner, play tab ---
        UpdateGame(host, state, boardUp, questUp, roomBad);
        UpdateBoardTab(host);
        PollCalibration(boardUp);
        PollLcd(boardUp);
    }

    private static void Set(System.Windows.Shapes.Ellipse dot, TextBlock line, TextBlock hint, Brush colour, string text, string detail)
    {
        dot.Fill = colour;
        line.Text = text;
        hint.Text = detail;
    }

    private void UpdateGame(BridgeHost? host, QuestState? s, bool boardUp, bool questUp, bool roomBad)
    {
        string title(int n) => n is >= 1 and <= 5 ? QuestState.Exhibits[n - 1].Title : "";
        string wing(int n) => n is >= 1 and <= 5 ? QuestState.Exhibits[n - 1].Wing : "";

        // Game card
        if (s is null) Set(GameDot, GameLine, GameHint, Dim, "—", questUp ? "Waiting for the Quest's first report…" : "Shown once the Quest is connected.");
        else
        {
            var (text, detail) = s.Phase switch
            {
                "Connecting" => ("Waiting for the bomb console", "The Quest can't see the bomb console yet."),
                "Lobby" => ("In the lobby", "Ready for a new game."),
                "Intro" => ("Starting", "The bomb is arming."),
                "Exhibit" => ($"Puzzle {s.Exhibit} of 5: {title(s.Exhibit)}", s.ExhibitState switch
                {
                    "Awake" => $"The Explorer is looking for the {wing(s.Exhibit)} wing.",
                    "Engaged" => $"Being solved in the {wing(s.Exhibit)} wing.",
                    "Done" => "Solved.",
                    _ => wing(s.Exhibit),
                }),
                "Defused" => ("DEFUSED!", "The players won."),
                "Exploded" => ("BOOM", "The time ran out."),
                "Results" => ("Results", "Showing the results."),
                _ => (s.Phase, ""),
            };
            if (s.IsPaused) detail = $"PAUSED: {Reasons(s.Pause)}. " + detail;
            Brush c = s.IsPaused ? Warn : s.Phase is "Exploded" ? Bad : s.Phase is "Connecting" ? Warn : Good;
            Set(GameDot, GameLine, GameHint, c, text, detail);
        }

        // Banner: the one thing to do next
        string banner; Brush bg; bool retry = false;
        if (_bridge.StartError is string err) { banner = err; bg = BannerBad; retry = true; }
        else if (_busy is not null) { banner = _busy; bg = BannerWarn; }
        else if (!boardUp) { banner = "Plug the bomb console into this laptop (USB)."; bg = BannerBad; }
        else if (!questUp) { banner = "Start Bomboo on the Quest, on the same Wi-Fi as this laptop."; bg = BannerBad; }
        else if (roomBad) { banner = "Run Space Setup on the Quest (Settings → Physical space), then restart Bomboo."; bg = BannerWarn; }
        else if (s is null) { banner = "Connected. Waiting for the game…"; bg = BannerWarn; }
        else if (s.IsPaused && s.IsRunning) { banner = $"Paused: {Reasons(s.Pause)}."; bg = BannerWarn; }
        else
        {
            (banner, bg) = s.Phase switch
            {
                "Connecting" => ("Waiting for the Quest to see the bomb console…", BannerWarn),
                "Lobby" when s.Saved > 0 => ($"A game was interrupted at puzzle {s.Saved}, {title(s.Saved)}. Resume it, or start a new one (▶ and START).", BannerWarn),
                "Lobby" => ("Ready to play! The Defuser presses ▶ and the Explorer pokes START under the bomb.", BannerGood),
                "Intro" => ("Game on: the bomb is arming…", BannerGood),
                "Exhibit" => ($"Game on: puzzle {s.Exhibit} of 5, {title(s.Exhibit)} ({wing(s.Exhibit)}).", BannerGood),
                "Defused" => ($"DEFUSED with {Clock(s.SecondsLeft)} left!", BannerGood),
                "Exploded" => ("BOOM: the time ran out.", BannerBad),
                "Results" => ("Game over. Press ▶ on the console (or Back to the lobby) for a new game.", BannerGood),
                _ => (s.Phase, BannerWarn),
            };
        }
        BannerText.Text = banner;
        Banner.Background = bg;
        RetryButton.Visibility = retry ? Visibility.Visible : Visibility.Collapsed;
        ResumeSavedButton.Visibility = !retry && _busy is null && s is { Phase: "Lobby", Saved: > 0 } ? Visibility.Visible : Visibility.Collapsed;

        // Timer, mistakes, difficulty, pause
        bool timed = s is not null && (s.IsRunning || s.Phase is "Defused" or "Exploded" or "Results");
        Timer.Text = timed ? Clock(s!.SecondsLeft) : "--:--";
        Timer.Foreground = timed && s!.SecondsLeft <= 60 ? Bad : Brush("#FF9A1A");
        Errors.Text = s?.Errors.ToString() ?? "0";
        _settingDifficulty = true;
        DiffEasy.IsChecked = s?.Difficulty == "Easy";
        DiffNormal.IsChecked = s?.Difficulty == "Normal";
        DiffHard.IsChecked = s?.Difficulty == "Hard";
        _settingDifficulty = false;
        bool running = s?.IsRunning == true;
        PauseButton.IsEnabled = running;
        PauseButton.Content = s is not null && s.Pause.Contains("Operator") ? "Resume" : "Pause";
        DiffEasy.IsEnabled = DiffNormal.IsEnabled = DiffHard.IsEnabled = s is not null && !running;

        // Progress steps
        for (int i = 0; i < 5; i++)
        {
            int n = i + 1;
            bool done = s is not null && (s.Phase == "Defused" || s.Phase == "Exhibit" && n < s.Exhibit);
            bool current = s is not null && s.Phase == "Exhibit" && n == s.Exhibit;
            _steps[i].BorderBrush = current ? Brass : done ? Good : Brush("#3A3226");
            _steps[i].Background = current ? Brush("#3A3020") : Brushes.Transparent;
            var number = (TextBlock)((StackPanel)_steps[i].Child).Children[0];
            number.Text = done ? $"{n} ✓" : $"{n}";
            number.Foreground = current ? Brass : done ? Good : Dim;
        }

        // Puzzles tab
        string id = s?.Phase == "Exhibit" ? s.ExhibitId : "-";
        CurrentPuzzle.Text = s?.Phase == "Exhibit"
            ? $"{s.Exhibit}. {title(s.Exhibit)} ({wing(s.Exhibit)}): {(s.ExhibitState == "Engaged" ? "the puzzle is on" : s.ExhibitState == "Awake" ? "waiting for the Explorer to arrive" : s.ExhibitState)}"
            : "No puzzle right now. Jump to one above, or start a game.";
        if (id != _pokeFor) BuildPokes(id);
        foreach (UIElement child in PokePanel.Children) child.IsEnabled = s?.ExhibitState == "Engaged";
        CablePanel.IsEnabled = s?.ExhibitState == "Engaged";
        if (UseVirtual.IsChecked != _bridge.UsingVirtual) { _settingVirtual = true; UseVirtual.IsChecked = _bridge.UsingVirtual; _settingVirtual = false; }
        VirtualPanel.Visibility = _bridge.UsingVirtual ? Visibility.Visible : Visibility.Collapsed;
        if (_bridge.Virtual is VirtualBoard vb)
        {
            void Sync(System.Windows.Controls.Slider sl, int v)
            {
                if (sl.IsMouseCaptureWithin || Math.Abs(sl.Value - v) <= 1) return;
                _settingKnob = true; sl.Value = v; _settingKnob = false;
            }
            Sync(Knob, vb.Knob); Sync(SlotKnob, vb.SlotKnob); Sync(PotSlider, vb.Pot);
        }
    }

    private void BuildPokes(string id)
    {
        _pokeFor = id;
        PokePanel.Children.Clear();
        CablePanel.Visibility = Visibility.Collapsed;
        void Poke(string label, string target)
        {
            var b = new Button { Content = label, Tag = "poke " + target };
            b.Click += Command_Click;
            PokePanel.Children.Add(b);
        }
        switch (id)
        {
            case "Safe":
                PokeHelp.Text = "Nothing to do for the Explorer: on the console, knob A0 sets the digit, knob A1 the slot, and ▶ locks it in.";
                break;
            case "GlassWall":
                PokeHelp.Text = "The Defuser times a press first (a sphere appears); then this throws it at the button. Three hits open the glass.";
                Poke("Throw a sphere at the button", "hit");
                break;
            case "Monolith":
                PokeHelp.Text = "Poke the eye when both players have memorised their sequence, then the colour gems in the Explorer's turns.";
                Poke("The eye", "eye"); Poke("Red gem", "R"); Poke("Blue gem", "B"); Poke("Green gem", "G"); Poke("Yellow gem", "Y");
                break;
            case "MaatBridge":
                PokeHelp.Text = "The console's tilt sensor shows the two answers, one per tile. Step onto the live row's tile (left or right, as the Explorer faces along the bridge), or walk off the far end once all rows are crossed.";
                Poke("Step on the left tile", "L"); Poke("Step on the right tile", "R"); Poke("Reach the far platform", "end");
                break;
            case "Finale":
                PokeHelp.Text = "Each cable comes out when its case opens. Grab one to show its hint on the console, then plug it into a socket.";
                Poke("Grab cable 1", "G1"); Poke("Grab cable 2", "G2"); Poke("Grab cable 3", "G3"); Poke("Grab cable 4", "G4");
                CablePanel.Visibility = Visibility.Visible;
                break;
            default:
                PokeHelp.Text = "Shown during a puzzle.";
                break;
        }
    }

    private void UpdateBoardTab(BridgeHost? host)
    {
        if (!IsLoaded || Tabs.SelectedIndex != 2) return;
        var sb = new StringBuilder();
        if (host is null) sb.AppendLine("The bridge isn't running.");
        else if (!host.Relay.IsUp) sb.AppendLine("Not connected. Looking for it on every USB serial port every 2 s.");
        else
        {
            var (fw, caps) = Hello(host.Relay.Hello);
            sb.AppendLine($"Port       {host.Relay.BoardName}");
            sb.AppendLine($"Firmware   v{fw}");
            sb.AppendLine($"Hardware   {Caps(caps, brief: false)}");
            var ack = double.IsNaN(host.Relay.LastAckMs) ? "-" : $"{host.Relay.LastAckMs:0.0} ms";
            sb.AppendLine($"Messages   {host.Relay.Delivered} delivered, {host.Relay.Resends} resent, {host.Relay.Undelivered} lost; last answer {ack}");
        }
        BoardDetails.Text = sb.ToString().TrimEnd();

        var cfg = FirmwareTools.ReadConfig(_repo);
        string v(string k) => cfg.TryGetValue(k, out var x) ? x : "?";
        ConfigDetails.Text = _repo is null ? "Not found (run the app from the repository)." :
            $"FIRMWARE_VERSION  {v("FIRMWARE_VERSION")}\nBTN_COUNT         {v("BTN_COUNT")}   (buttons: 2 = ◀ ▶, 4 = D-pad)\nHAS_STRIP         {v("HAS_STRIP")}   (LED strip fitted)\nBUZ_ENABLED       {v("BUZ_ENABLED")}   (0 = silent)";
    }

    // ---------- Calibration ----------

    private bool _calReading;
    private DateTime _lastCal;

    private void PollCalibration(bool boardUp)
    {
        if (!IsLoaded || Tabs.SelectedIndex != 3) return;
        if (!boardUp || _busy is not null) { CalStatus.Text = _busy ?? "Connect the bomb console to calibrate it."; return; }
        if (_calReading || (DateTime.Now - _lastCal).TotalMilliseconds < 250) return;
        RunCalibration("CAL?", 3);
    }

    private void RunCalibration(string request, int expected)
    {
        _calReading = true;
        _lastCal = DateTime.Now;
        Task.Run(() => _bridge.Calibration(request, expected)).ContinueWith(t =>
        {
            _calReading = false;
            var lines = t.IsCompletedSuccessfully ? t.Result : [];
            if (lines.Count == 0)
            {
                CalStatus.Text = "The console didn't answer. If it has older firmware, upload the firmware from the Bomb console tab.";
                return;
            }
            CalStatus.Text = _bridge.UsingVirtual ? "The on-screen console (its sliders already span the full range)." : "Live from the board.";
            foreach (var l in lines) ShowCalibration(l);
        }, TaskScheduler.FromCurrentSynchronizationContext());
    }

    /// <summary>CAL,&lt;name&gt;,&lt;raw&gt;,&lt;lo&gt;,&lt;hi&gt;,&lt;pos&gt;,&lt;calibrated&gt; → that control's bar and line.</summary>
    private void ShowCalibration(string line)
    {
        var f = line.Split(',');
        if (f.Length < 7 || f[0] != "CAL") return;
        if (!int.TryParse(f[2], out int raw) || !int.TryParse(f[3], out int lo) || !int.TryParse(f[4], out int hi) || !int.TryParse(f[5], out int pos)) return;
        bool fixedEnds = f[6] == "1";
        var (bar, text) = f[1] switch
        {
            "DIGIT" => (CalDIGITBar, CalDIGITText),
            "SLOT" => (CalSLOTBar, CalSLOTText),
            "TILT" => (CalTILTBar, CalTILTText),
            _ => ((System.Windows.Controls.ProgressBar?)null, (System.Windows.Controls.TextBlock?)null),
        };
        if (bar is null || text is null) return;
        bar.Value = pos;
        string value = f[1] switch
        {
            "DIGIT" => $"digit {Math.Min(9, pos * 10 / 1024)}",
            "SLOT" => $"slot {Math.Min(3, pos * 4 / 1024) + 1}",
            _ => pos < 512 ? "left answer" : "right answer",
        };
        string ends = lo < 0 || hi < 0 ? "ends not known yet" : $"min {lo}, max {hi}";
        string state = fixedEnds ? "calibrated, saved on the board"
            : f[1] == "TILT" ? "not calibrated: using ±45°"
            : "not calibrated: learning its ends from use";
        text.Text = $"Now {value} (reading {raw}) · {ends} · {state}";
    }

    private void Calibrate_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not FrameworkElement { Tag: string tag } || _bridge.Host?.Relay.IsUp != true) return;
        var parts = tag.Split(',');
        string request = parts[0] == "RESET" ? $"CAL,RESET,{parts[1]}" : $"CAL,{parts[0]},{parts[1]}";
        if (parts[0] == "RESET" &&
            MessageBox.Show(this, "Forget this control's saved ends? Until it's calibrated again, it learns them from use.", "Bomboo Control",
                MessageBoxButton.OKCancel) != MessageBoxResult.OK) return;
        _bridge.Event($"Calibration: {request}");
        RunCalibration(request, 1);
    }

    // ---------- The LCD mirror ----------

    private void PollLcd(bool boardUp)
    {
        if (!boardUp || _busy is not null) { Lcd0.Text = "                "; Lcd1.Text = "                "; LcdNote.Text = "Shown when the bomb console is connected."; return; }
        if (_lcdReading || (DateTime.Now - _lastLcd).TotalMilliseconds < (_bridge.UsingVirtual ? 250 : 1000)) return;
        _lcdReading = true;
        _lastLcd = DateTime.Now;
        Task.Run(() => _bridge.ReadLcd()).ContinueWith(t =>
        {
            _lcdReading = false;
            var rows = t.IsCompletedSuccessfully ? t.Result : null;
            if (rows is null)
            {
                if (++_lcdMisses >= 3) LcdNote.Text = "The console isn't answering.";
                return;
            }
            _lcdMisses = 0;
            Lcd0.Text = rows[0].PadRight(16)[..16];
            Lcd1.Text = rows[1].PadRight(16)[..16];
            bool lcdFound = _bridge.Host?.Relay.Hello?.Contains(",LCD", StringComparison.Ordinal) == true;
            LcdNote.Text = _bridge.UsingVirtual ? "The on-screen console."
                : lcdFound ? "Read from the board every second."
                : "What the board is drawing; its screen isn't detected, so the Defuser can't see it.";
        }, TaskScheduler.FromCurrentSynchronizationContext());
    }

    // ---------- The log ----------

    private void DrainLog()
    {
        var sb = new StringBuilder();
        foreach (var line in _bridge.TakeLogLines()) { sb.AppendLine(line); _logLines++; }
        if (sb.Length == 0) return;
        bool atEnd = LogBox.VerticalOffset + LogBox.ViewportHeight >= LogBox.ExtentHeight - 4;
        LogBox.AppendText(sb.ToString());
        if (_logLines > 5000)
        {
            var text = LogBox.Text;
            LogBox.Text = text[(text.Length / 2)..];
            _logLines = 2500;
        }
        if (atEnd) LogBox.ScrollToEnd();
    }

    // ---------- Helpers ----------

    private static string Clock(int seconds) => seconds < 0 ? "--:--" : $"{seconds / 60}:{seconds % 60:00}";

    private static string Reasons(string pause) => string.Join(", ", pause.Split('+').Select(r => r switch
    {
        "Operator" => "from this laptop",
        "Explorer" => "the Explorer paused",
        "LaptopLost" => "the Quest lost the laptop",
        "BombConsoleLost" => "the bomb console is unplugged",
        "HeadsetOff" => "the headset is off",
        _ => r,
    }));

    /// <summary>What to do when the board reports no LCD, from what it found on the I2C bus instead.</summary>
    private static string NoScreenHint(string[] caps)
    {
        var bus = caps.FirstOrDefault(c => c.StartsWith("I2C:", StringComparison.Ordinal))?[4..];
        if (bus is null)   // firmware from before 12 Dec 2026: it only looks once, at power-on
            return "The screen isn't detected: the Defuser will see nothing. Check the LCD's Grove cable is in an I2C port, then unplug and replug the USB. Updating the firmware (Bomb console tab) makes the board keep looking for it.";
        var found = bus.Split('+');
        if (bus == "-")
            return "Nothing answers on the I2C bus, so the screen isn't reached: plug the LCD's Grove cable into an I2C port (not a D or A port), push it fully home at both ends, and check the shield's VCC switch is on 5V. The board keeps looking, so it appears within 2 s once connected.";
        if (found.Contains("3E"))
            return "The LCD answers but didn't accept its set-up. The board keeps trying every 2 s; if it stays like this, unplug and replug the USB.";
        if (found.Contains("62") || found.Contains("30"))
            return "The LCD's backlight chip answers but its text chip doesn't: re-seat the Grove cable. If that doesn't help, the LCD module may be faulty.";
        if (found.Contains("27") || found.Contains("3F"))
            return $"An I2C screen with a different adapter answers (0x{found[0]}), but Bomboo needs the Grove LCD RGB Backlight on an I2C port.";
        return $"The screen isn't detected (the I2C bus has {bus}). Check the LCD's Grove cable is in an I2C port.";
    }

    private static (string Firmware, string[] Caps) Hello(string? hello)
    {
        if (hello is null) return ("?", []);
        var f = hello.Split(',');
        return (f.Length > 2 ? f[2] : "?", f.Skip(3).ToArray());
    }

    private static string Caps(string[] caps, bool brief)
    {
        var parts = new List<string>();
        foreach (var c in caps)
        {
            var kv = c.Split(':');
            switch (kv[0])
            {
                case "LCD": parts.Add(brief ? "screen" : kv.Length > 1 && kv[1] == "TEXT" ? "LCD screen (backlight not answering)" : "LCD screen (RGB backlight)"); break;
                case "I2C": if (!brief) parts.Add($"no screen (I2C bus: {(kv.Length > 1 ? kv[1] : "?")})"); break;
                case "POT": parts.Add("knob"); break;
                case "BTN": parts.Add($"{(kv.Length > 1 ? kv[1] : "?")} buttons"); break;
                case "STRIP": parts.Add(brief ? "LED strip" : $"LED strip ({(kv.Length > 1 ? kv[1] : "?")} LEDs)"); break;
                case "BUZ": parts.Add("buzzer on"); break;
                case "RAM": if (!brief) parts.Add($"{(kv.Length > 1 ? kv[1] : "?")} bytes free"); break;
                case "VIRTUAL": if (!brief) parts.Add("virtual"); break;
            }
        }
        if (!caps.Contains("BUZ") && !brief) parts.Add("buzzer muted");
        return string.Join(" · ", parts);
    }

    private void Say(string? error)
    {
        CommandResult.Text = error ?? "";
    }

    // ---------- Buttons: play ----------

    private void Command_Click(object sender, RoutedEventArgs e)
    {
        var words = (string)((FrameworkElement)sender).Tag;
        Say(_bridge.Command(words));
    }

    private void Pause_Click(object sender, RoutedEventArgs e)
    {
        var s = _bridge.Host?.GameState;
        Say(_bridge.Command(s is not null && s.Pause.Contains("Operator") ? "resume" : "pause"));
    }

    private void Restart_Click(object sender, RoutedEventArgs e)
    {
        var s = _bridge.Host?.GameState;
        if (s?.IsRunning == true && MessageBox.Show(this, "End this game and go back to the lobby?", "Bomboo Control", MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes) return;
        Say(_bridge.Command("restart"));
    }

    private void Volume_Changed(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (_settingVolume || !IsLoaded) return;
        VolumeText.Text = $"{(int)e.NewValue} %";
        _settingVolume = true; MuteBox.IsChecked = (int)e.NewValue == 0; _settingVolume = false;
        _volumeSend.Stop();
        _volumeSend.Start();   // once the slider rests
    }

    private void Mute_Changed(object sender, RoutedEventArgs e)
    {
        if (_settingVolume || !IsLoaded) return;
        int to;
        if (MuteBox.IsChecked == true) { if (VolumeSlider.Value > 0) _volumeBeforeMute = (int)VolumeSlider.Value; to = 0; }
        else to = _volumeBeforeMute > 0 ? _volumeBeforeMute : 50;
        _settingVolume = true; VolumeSlider.Value = to; _settingVolume = false;
        VolumeText.Text = $"{to} %";
        SendVolume(to);
    }

    private void SendVolume(int percent)
    {
        _volumeSentAt = DateTime.Now;
        Say(_bridge.Command($"volume {percent}"));
    }

    private void Difficulty_Click(object sender, RoutedEventArgs e)
    {
        if (_settingDifficulty || !IsLoaded) return;
        Say(_bridge.Command("diff " + (string)((FrameworkElement)sender).Tag));
    }

    // ---------- Buttons: puzzles ----------

    private async void Jump_Click(object sender, RoutedEventArgs e)
    {
        int n = (int)((FrameworkElement)sender).Tag;
        var s = _bridge.Host?.GameState;
        if (s?.IsRunning == true && MessageBox.Show(this, $"End the current game and start a new one at puzzle {n}, {QuestState.Exhibits[n - 1].Title}?", "Bomboo Control", MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes) return;
        var error = _bridge.Command($"goto {n}");
        Say(error);
        if (error is not null || JumpEnter.IsChecked != true) return;
        await Task.Delay(1500);   // the wing wakes, then the Explorer "arrives"
        Say(_bridge.Command("enter"));
    }

    private void Plug_Click(object sender, RoutedEventArgs e) =>
        Say(_bridge.Command($"poke P{CableBox.SelectedIndex + 1}{SocketBox.SelectedIndex + 1}"));

    private void UseVirtual_Click(object sender, RoutedEventArgs e)
    {
        if (_settingVirtual || !IsLoaded) return;
        bool want = UseVirtual.IsChecked == true;
        if (want == _bridge.UsingVirtual) return;
        if (_bridge.Host?.GameState?.IsRunning == true &&
            MessageBox.Show(this, "Switching consoles pauses the game for a moment (the Quest reconnects by itself). Switch?", "Bomboo Control", MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes)
        {
            _settingVirtual = true; UseVirtual.IsChecked = !want; _settingVirtual = false;
            return;
        }
        _bridge.Start(want);
    }

    private void Press_Click(object sender, RoutedEventArgs e) => _bridge.Virtual?.Press(((string)((FrameworkElement)sender).Tag)[0]);

    private void Knob_Changed(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (_settingKnob || _bridge.Virtual is not VirtualBoard vb) return;
        int control = int.Parse((string)((FrameworkElement)sender).Tag);
        vb.SetControl(control, (int)Math.Round(e.NewValue));
    }

    private void Unplug_Click(object sender, RoutedEventArgs e) => _bridge.Virtual?.Unplug();
    private void Replug_Click(object sender, RoutedEventArgs e) => _bridge.Virtual?.Plug();

    // ---------- Buttons: bomb console ----------

    private void RefreshPorts_Click(object sender, RoutedEventArgs e) => RefreshPorts();

    private void RefreshPorts()
    {
        var current = _bridge.Host?.Relay.BoardName;
        PortBox.Items.Clear();
        foreach (var p in SerialPort.GetPortNames().OrderBy(p => p)) PortBox.Items.Add(p);
        if (current is not null && PortBox.Items.Contains(current)) PortBox.SelectedItem = current;
        else if (PortBox.Items.Count > 0) PortBox.SelectedIndex = PortBox.Items.Count - 1;
    }

    private void Output(string line)
    {
        Dispatcher.BeginInvoke(() => { ToolOutput.AppendText(line + Environment.NewLine); ToolOutput.ScrollToEnd(); });
    }

    private bool ConfirmStopping(string what)
    {
        if (_bridge.Host?.GameState?.IsRunning != true) return true;
        return MessageBox.Show(this, $"A game is on. {what} stops the bridge for a while, so the game pauses until it's back. Continue?",
            "Bomboo Control", MessageBoxButton.YesNo, MessageBoxImage.Warning) == MessageBoxResult.Yes;
    }

    private async void Check_Click(object sender, RoutedEventArgs e)
    {
        var script = FirmwareTools.ConformanceScript(_repo);
        if (script is null || !File.Exists(script)) { MessageBox.Show(this, "firmware/conformance.txt wasn't found: run the app from the Bomboo repository.", "Bomboo Control"); return; }
        if (!ConfirmStopping("Checking the console")) return;
        bool wasVirtual = _bridge.UsingVirtual;
        _busy = "Checking the bomb console…";
        CheckButton.IsEnabled = UploadButton.IsEnabled = false;
        ToolOutput.Clear();
        _bridge.Stop();
        try
        {
            var (passed, report) = await Task.Run(() => FirmwareTools.RunConformance(script, wasVirtual ? new VirtualBoard() : null));
            ToolOutput.Text = report + Environment.NewLine + (passed ? "The bomb console works." : "Some checks failed. If the firmware was changed, upload it again.");
            ToolOutput.ScrollToEnd();
            _bridge.Event($"Bomboo Control: console check {(passed ? "PASSED" : "FAILED")}");
        }
        finally
        {
            _busy = null;
            _bridge.Start(wasVirtual);
            CheckButton.IsEnabled = UploadButton.IsEnabled = true;
        }
    }

    private async void Upload_Click(object sender, RoutedEventArgs e)
    {
        var cli = FirmwareTools.FindArduinoCli();
        var sketch = FirmwareTools.SketchFolder(_repo);
        if (cli is null) { MessageBox.Show(this, "arduino-cli wasn't found. Install Arduino IDE 2, then try again.", "Bomboo Control"); return; }
        if (sketch is null) { MessageBox.Show(this, "The firmware folder wasn't found: run the app from the Bomboo repository.", "Bomboo Control"); return; }
        if (_bridge.UsingVirtual) { MessageBox.Show(this, "Turn off the on-screen console first (Puzzles tab), and plug in the real one.", "Bomboo Control"); return; }
        if (PortBox.SelectedItem is not string port) { MessageBox.Show(this, "No serial port: plug in the bomb console and press Refresh.", "Bomboo Control"); return; }
        if (MessageBox.Show(this,
                $"Upload the firmware to the bomb console on {port}?\n\nThe bridge stops while it compiles and uploads (about a minute), and the board restarts.\nTip: unplug the buzzer's Grove cable (D4) first, as it can sound while the board resets.",
                "Upload the firmware", MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes) return;
        if (!ConfirmStopping("Uploading")) return;

        _busy = "Uploading the firmware…";
        CheckButton.IsEnabled = UploadButton.IsEnabled = false;
        ToolOutput.Clear();
        _bridge.Stop();
        int code = -1;
        try
        {
            code = await FirmwareTools.UploadAsync(cli, sketch, port, Output, CancellationToken.None);
            Output(code == 0 ? "Upload finished." : $"arduino-cli stopped with code {code}.");
            _bridge.Event($"Bomboo Control: firmware upload to {port} {(code == 0 ? "done" : "failed")}");
        }
        catch (Exception ex) { Output("Upload failed: " + ex.Message); }
        finally
        {
            _busy = null;
            _bridge.Start(false);
            CheckButton.IsEnabled = UploadButton.IsEnabled = true;
        }
        if (code == 0) MessageBox.Show(this, "Uploaded. Plug the buzzer back in if you unplugged it, then press \"Check the bomb console\" to make sure it works.", "Bomboo Control");
    }

    // ---------- Buttons: log, retry ----------

    private void ShowTraffic_Click(object sender, RoutedEventArgs e) => _bridge.ShowTraffic = ShowTraffic.IsChecked == true;

    private void OpenLogs_Click(object sender, RoutedEventArgs e)
    {
        Directory.CreateDirectory(_bridge.LogFolder);
        Process.Start(new ProcessStartInfo("explorer.exe", $"\"{_bridge.LogFolder}\"") { UseShellExecute = true });
    }

    private void ClearLog_Click(object sender, RoutedEventArgs e) { LogBox.Clear(); _logLines = 0; }

    private void ResumeSaved_Click(object sender, RoutedEventArgs e) => Say(_bridge.Command("resume"));

    private void Retry_Click(object sender, RoutedEventArgs e) => _bridge.Start(UseVirtual.IsChecked == true);

    protected override void OnClosing(CancelEventArgs e)
    {
        if (_bridge.Host?.GameState?.IsRunning == true &&
            MessageBox.Show(this, "A game is on. Closing Bomboo Control stops the bridge, and the game pauses. Close anyway?", "Bomboo Control", MessageBoxButton.YesNo, MessageBoxImage.Warning) != MessageBoxResult.Yes)
        {
            e.Cancel = true;
            return;
        }
        _timer.Stop();
        _bridge.Dispose();
        base.OnClosing(e);
    }
}
