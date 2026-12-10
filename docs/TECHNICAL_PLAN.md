# Bomboo — Technical Plan

Companion to [GAME_DESIGN.md](GAME_DESIGN.md), which defines the core game, the UI and the puzzle framework. This document covers how they're built: architecture, the Unity app, the virtual and real bomb, the protocol between them, hardware tiers, and risks. **Puzzles are out of scope.** They plug into the framework in §3.4.

---

## 1. Architecture

```
┌──────────────┐  Link (USB-C/Air)  ┌────────────────────────────────────┐  USB serial 115200  ┌──────────────────┐
│   Quest 3    │◄──────────────────►│  Windows PC: Unity app             │◄───────────────────►│ Arduino (later)  │
│ passthrough  │  video, head pose, │  • game loop + rules (AUTHORITY)   │  line-based ASCII   │ LCD, buttons,    │
│ QR detection │  QR poses, input   │  • puzzle framework                │                     │ buzzer, +dial?   │
│ (MRUK)       │                    │  • AR twin + Eyes UI               │                     │ +wires? +LEDs?   │
└──────────────┘                    │  • device layer: Virtual | Serial  │                     └──────────────────┘
                                    │  • desktop window: virtual bomb/GM │
                                    └────────────────────────────────────┘
```

### Key decisions

| Decision | Choice | Why |
|---|---|---|
| AR engine | **Unity 6 LTS** + Meta XR Core SDK + MR Utility Kit | Passthrough and QR tracking over Link are only available for Unity and Unreal |
| Who owns game state | **Unity is authoritative.** The bomb is a thin terminal | Rules live in C#, so the virtual and real bombs can't disagree |
| Hardware not decided | A **capability-based device layer** plus a **virtual bomb** that can pretend to be any kit | Everything can be built now, and the kit is chosen from your puzzles' needs |
| Puzzles | A **plug-in framework** (§3.4) with a wizard, sandbox and generic tests | You design the puzzles. The framework makes adding one cheap |
| Bomb anchoring | MRUK **QR trackable** on the box's back panel, locked after it stabilises | Native on Quest 3. Locking avoids jitter and a known flakiness over Link |
| Anchoring fallback | **Controller calibration** on two printed crosshairs | Always works, and takes about 5 s |
| AR UI | **uGUI world-space canvases + TextMeshPro**, with Meta Interaction SDK ray interaction | Ray-to-canvas works out of the box with controllers, and hands later |
| Desktop UI | **UI Toolkit** (screen-space), with the LCD drawn to a point-filtered texture | Crisp 2D UI, independent of the headset's rendering |
| Desktop vs headset view | The desktop window **must not mirror the headset**. Use `XRSettings.gameViewRenderMode = None` and a separate non-XR camera/UI for the window | Mirroring would leak Eyes' information to Hands (verify in spike S3) |
| Firmware before hardware | Developed in the **Wokwi** simulator | Ready the day the parts arrive |

---

## 2. Spikes (first, headset + PC only)

| # | Spike | Pass criteria |
|---|---|---|
| S1 | **Passthrough over Link**, in the Editor and a Windows `.exe` | Passthrough is visible, with a cube rendered on top |
| S2 | **MRUK QR detection over Link** | A printed 10 cm QR is detected and a cube sits on it within about 1 cm. It's still detected after a second Play run (reboot the headset if it isn't) |
| S3 | **Desktop window ≠ headset view** | The headset shows the passthrough scene while the PC window shows a different UI Toolkit screen. No mirror |
| S4 | **Audio routing** | Game audio can play from the PC speakers while running over Link (needed so Hands hears the virtual buzzer) |
| S5 | **Serial** (`System.IO.Ports`). *Deferred until an Arduino exists (phase B1)* | Round trip under 30 ms |

If S2 fails, controller calibration becomes the main method. If S3 fails, run the virtual bomb as a second small app (same code, a different scene), so it doesn't share a window with the headset view.

---

## 3. Unity app

### 3.1 Setup
- Unity 6 LTS, URP, Windows x86_64, **Mono** backend, Linear colour space. Api Compatibility Level = **.NET Framework**, for `System.IO.Ports`.
- Packages: Meta XR Core SDK, Meta MR Utility Kit (v83+), Meta XR Interaction SDK, TextMeshPro, Input System, Unity Test Framework.
- Run the Meta **Project Setup Tool** and apply its fixes.
- OVRManager: passthrough required, scene support on. The camera clears to transparent, with an `OVRPassthroughLayer` underlay.
- In the Link PC app: Developer Runtime Features, **Passthrough over Link** and **Spatial data over Link** on.

### 3.2 Project layout
```
Assets/Bomboo/
  Scripts/
    Core/        GameManager, GameState, RoundConfig, BombContext, BombTimer, StrikeManager, SeededRandom, ModulePicker, Grading
    Device/      IBombDevice, Protocol, DeviceCaps, DeviceProfile, VirtualBombDevice, SerialBombDevice, DeviceProvider, ConformanceRunner
    Puzzles/     Framework/ (BombPuzzle, PuzzleConfig, PuzzleContext, LcdArea, FieldGuideCard, ISolver, SocketId)
                 TestPuzzle/          ← framework placeholder
                 <YourPuzzle>/        ← one folder per puzzle (created by the wizard)
    Anchoring/   IBombAnchorProvider, QrAnchorProvider, ControllerCalibrationAnchorProvider, PoseStabilizer, AnchorManager
    Twin/        BombTwin, DepthMask, SocketRegistry, TwinHud, AlignmentGizmo
    UI/
      Eyes/      ScanPrompt, CalibrationPrompt, StatusChips, ReadyButton, FieldGuidePanel, Banners, StrikeVignette, ResultsPanel
      Desktop/   VirtualBombView (UI Toolkit), LcdRenderer, NeutralScreen, GameMasterPanel
      Lcd/       LcdScreens (framework-owned LCD layouts from GAME_DESIGN §6.1)
    Feedback/    FeedbackService (one call → LCD + buzzer + LEDs + AR + audio), SoundPatterns
    Telemetry/   RoundLogger
  Editor/        NewPuzzleWizard, BoxDimensionsEditor
  Scenes/        Main.unity, PuzzleSandbox.unity, Sandbox_Spikes.unity
  Tests/         EditMode (protocol, conformance, picker, timer/strikes, puzzle fuzz), PlayMode (full round)
```

### 3.3 Core and device layer

- **`GameManager`**: the state machine from GAME_DESIGN §4, including PAUSED. It owns `BombTimer`, `StrikeManager` and the active puzzle list.
- **`BombContext`**: seed, mode, difficulty, serial tag, strikes, time left, `DeviceCaps`.
- **`ModulePicker`**: picks N puzzles from those whose `RequiredCaps` the device has, chooses the best variant for each, and orders them from the seed.
- **`FeedbackService`**: one call (`Strike(reason)`, `Solved()`, `Correct()`, `Tick()`…) drives every surface in the GAME_DESIGN §5 table. Puzzles never talk to the LCD, buzzer or AR effects directly for shared feedback.
- **`IBombDevice`** has an `OnEvent` event and `Send(Command)`. There are two implementations:
  - **`VirtualBombDevice`** is a C# copy of the firmware's behaviour, and it ships in v1.0.
    - Every command goes **through `Protocol` as text** and gets parsed the way the firmware would parse it. Building against it therefore exercises the real protocol.
    - It draws a pixel-accurate HD44780 (5×8 cells, 8 CGRAM slots, local timer), and plays the firmware's buzzer patterns as a square wave.
  - **`SerialBombDevice`**: port scan (waits for `HELLO`), a read thread feeding a `ConcurrentQueue`, PING at 4 Hz, PONG timeout → `Disconnected`, auto-reconnect.
- **`DeviceProfile`** presets: Kit-Minimum, Kit-Dial, Kit-Full, or custom. The virtual bomb uses the one set in `config.json` (`virtualProfile`).
- **`ConformanceRunner`** runs the shared conformance script (command lines → expected responses) against any `IBombDevice`.
- **`config.json`** (in `persistentDataPath`): `device` (`virtual`/`serial`), `virtualProfile`, `comPort`, `defaultMode`, `volumes`, `boxDimensionsOverride`.

### 3.4 Puzzle framework

The API surface from GAME_DESIGN §7:

```csharp
public abstract class BombPuzzle : MonoBehaviour {
    public abstract string Name { get; }
    public virtual Caps RequiredCaps => Caps.Lcd | Caps.Buttons;
    public virtual IEnumerable<PuzzleVariant> Variants => null;     // optional, chosen by caps

    public abstract void Generate(SeededRandom rng, PuzzleContext ctx); // deterministic
    public virtual void OnActivate() {}
    public virtual void OnInput(DeviceEvent e) {}       // BTN / POT / WIRE, timestamped
    public virtual void OnEyesInteract(string id) {}    // Eyes pressed one of this puzzle's holograms
    public virtual void Tick(float dt) {}
    public virtual void OnDeactivate() {}

    protected LcdArea Lcd;            // row 0 (16) + row 1 cols 0–9, glyph slots 0–6
    protected PuzzleAudio Audio;      // stored patterns or raw tones
    protected PuzzleLeds Leds;        // no-op if the device has no LEDs
    protected SocketRegistry Sockets; // place visuals on Top/Back/Left/Right/Above
    protected void Correct();         // feedback only
    protected void Strike(string reason16);
    protected void Solved();
}
public interface ISolver { IEnumerable<SolverStep> Solve(BombPuzzle generated); } // optional, for fuzz tests
```

- **`PuzzleConfig`** (ScriptableObject): per-difficulty parameters, field guide cards (TextMeshPro rich text and an optional sprite), and the sockets used.
- **`NewPuzzleWizard`** (`Bomboo → New Puzzle…`) creates the folder, the class from a template, the config asset, the prefab and an empty card.
- **`PuzzleSandbox.unity`**: one puzzle with the virtual bomb plus a desktop AR preview (an orbit camera on the twin). The headset is optional. You can set the seed, difficulty and profile, and restart with one key.
- **Generic tests:** EditMode tests find every puzzle that implements `ISolver` and run it across 10,000 seeds per variant and difficulty.
- **`TestPuzzle`**: a placeholder (Eyes sees a colour, Hands presses it) that proves the whole pipeline works. It's excluded from release builds.

### 3.5 Anchoring
- **QR:**
  - The payload is `BOMBOO:BOX:v1`, a 10 cm matte print, flat on the **back panel**.
  - `twinPose = qrPose * inverse(qrOffsetInBox)`, taken from `BoxDimensions`.
- **`PoseStabilizer`:** about 1 s of samples. Once the spread is under 5 mm and 1°, it locks and snaps "up" to world up. After that it ignores QR updates, and **B** or **F5** re-scans.
- **Calibration fallback:** touch two crosshairs at the bottom corners of the back panel with the controller tip. Two points plus world up give a full pose.
- **`AnchorManager`:** Searching → Stabilizing → Locked, then Lost (paused) → Re-scan.
- **Known Link issue:** QR detection may only work on the first run after launch, and rebooting the headset fixes it. Locking means one good detection per session is enough.

### 3.6 Twin and Eyes UI
- **`BombTwin`** is built procedurally from `BoxDimensions` (size, QR offset, crosshairs, socket positions, planned input positions). A cardboard box and the final box can then share the same code, and only the numbers change.
- **Sockets:**
  - `Top`, `Back` (the hatch, and the HUD), `Left`, `Right`, `Above`.
  - `SocketRegistry` hands sockets out to the active puzzle, and highlights the active one.
- **Depth mask:** a box that writes depth only, so internals appear *inside* the box.
- **Eyes UI** is built from the elements in GAME_DESIGN §6.2:
  - Head-locked items (prompts, banners) use lazy-follow.
  - World items (chips, READY, field guide, results) are world-space canvases with ray interaction.
- **Alignment gizmo** (debug): a wireframe of the real box edges, to check the error is ≤ 1 cm.

### 3.7 Desktop window
- **Virtual mode:** `VirtualBombView`, built in UI Toolkit, is the layout in GAME_DESIGN §6.3.
  - `LcdRenderer` draws the 16×2 display into a 95×17 px texture (5×8 cells with 1 px gaps), scaled with point filtering.
  - Buttons get keyboard bindings through the Input System.
  - The dial, wires and LEDs are shown according to the profile.
- **Real hardware:** `NeutralScreen`.
- **F1** opens `GameMasterPanel`, an overlay or a second display if there is one.

### 3.8 Telemetry
- `RoundLogger` writes CSV rows to `Documents/Bomboo/logs`: one per round (seed, mode, result, time left, strikes, capabilities) and one per puzzle (name, variant, solve time, strikes and their reasons).

---

## 4. Arduino (decided at Gate H)

### 4.0 Hardware tiers

The kit = **everything your chosen puzzles require**, combined (IMPLEMENTATION_PLAN, A7). Each tier adds to the one before it, so the pin map in §4.2 works for all of them.

| Tier | Adds | Capabilities reported in `HELLO` | What it gives puzzles |
|---|---|---|---|
| 0 — Virtual | nothing (PC screen) | any profile | Everything, simulated |
| 1 — Minimum kit | Uno, I2C 16×2 LCD, 4 buttons, passive buzzer | `LCD,BTN:RBYG,BUZ` | Text and glyphs, 4 inputs with press/hold, tones. **The framework itself needs this tier.** |
| 2 — + Dial | 10 kΩ potentiometer | `+POT` | A continuous 0–1 input |
| 3 — + Wires | 4-pin header, GND bus, 4 black jumpers | `+WIRE:4` | One-shot "pull" inputs that physically stay pulled |
| + LEDs | 2 red + 1 green LED | `+LED:3` | Strike and solved lights, and puzzle signals |
| Your additions | e.g. a light sensor, a tilt switch, more buttons | new capability names | Whatever your puzzles need. Uses the spare pins A2/A3 (or a Mega) |

Tier 1 is needed whatever puzzles you design, so it's a safe early purchase.

### 4.1 Parts list (by tier)

| Part | Tier | Notes |
|---|---|---|
| Arduino Uno R3 (or Nano) | 1 | Uno for prototyping, Nano to fit a smaller box |
| 16×2 LCD with I2C backpack (PCF8574) | 1 | Address usually 0x27 or 0x3F |
| Passive piezo buzzer + 100 Ω resistor | 1 | Passive, so it can play pitches |
| 4 buttons with R/B/Y/G caps, plus letter labels | 1 | 12 mm tactile or arcade style |
| 10 kΩ linear potentiometer + knob | 2 | |
| Female header + GND bus + 4 black jumpers | 3 | Mounted on the lid |
| 2 red and 1 green 5 mm LEDs + 220 Ω resistors | LEDs | |
| Enclosure, about 22×14×12 cm (same as the cardboard stand-in) | B3 | Front: LCD and inputs. Back: a flat panel at least 12×12 cm for the QR |
| USB cable 2–3 m, velcro | 1 | |

### 4.2 Pin map (Uno)

| Pin | Use | Tier |
|---|---|---|
| A4 / A5 | LCD SDA / SCL (I2C) | 1 |
| D2, D3, D4, D5 | Buttons R, B, Y, G (`INPUT_PULLUP`, to GND) | 1 |
| D8 | Buzzer (via 100 Ω), `tone()` | 1 |
| A0 | Potentiometer wiper | 2 |
| D10, D11, D12, A1 | Wires 1–4 (`INPUT_PULLUP`; LOW = inserted) | 3 |
| D6, D7, D9 | LEDs: strike 1, strike 2, solved | LEDs |
| A2, A3 (+ D13 as an output only) | Spare, for your own puzzle hardware | — |

D0/D1 are reserved for USB serial. Don't use D13 as an input.

### 4.3 Firmware (single sketch, non-blocking, written in Wokwi first)

```
loop():  SerialLink.poll() · Buttons.update() · Dial.update()* · Wires.update()* · Buzzer.update()
         · Display.update() · Leds.update()* · Watchdog.update()          (* only if that part is in the build)
```
- **`Config.h`:** compile-time flags (`HAS_POT`, `HAS_WIRES`, `HAS_LEDS`). They also build the capability list in `HELLO`.
- **`Display.h`:** a 2×16 shadow buffer, so only changed characters are written. Also custom glyph upload, `~0…~7` escapes, the local `MM:SS` timer, and blinking.
- **`Buzzer.h`:** pattern tables in `PROGMEM`, **copied from the virtual bomb's `SoundPatterns`**, played by a non-blocking step player.
- **`Watchdog.h`:** no PING for 2 s → `LINK LOST`, and the timer freezes.
- **Self-test:** hold R+G at boot.
- No `delay()`, and `F()` for constant strings. Free RAM must stay above 500 bytes.
- Library: `hd44780` (`hd44780_I2Cexp`), or `LiquidCrystal_I2C`.

---

## 5. Protocol (v1)

115200 baud, ASCII, one message per line (`\n`), fields separated by commas. Lines are under 64 bytes, because of the Uno's RX buffer. The **conformance script** (`firmware/conformance.txt`) is the executable form of this section.

### PC → bomb

| Message | Meaning |
|---|---|
| `PING` | Heartbeat at 4 Hz. Reply `PONG` |
| `LCD,<row>,<text>` | Write row 0/1, padded to 16. `~0`…`~7` insert custom glyphs |
| `GLY,<slot>,<b0>…<b7>` | Upload a custom 5×8 glyph (8 hex bytes) |
| `TMR,<ms_left>,<rate_x100>,<row>,<col>` / `TMR,STOP` | Local countdown display: start or re-sync, or freeze |
| `SND,<id>` | Play a stored pattern (TICK, BLIP, STRIKE, SOLVED, ARM, WIN, BOOM, LINKLOST, plus puzzle patterns) |
| `TONE,<hz>,<ms>` | Raw tone, for puzzle sounds |
| `LED,<id>,<0/1>` | Set an LED (ignored if there are none) |
| `MODE,<IDLE\|ARMED\|BOOM\|WIN>` | Global mode |

### Bomb → PC

| Message | Meaning |
|---|---|
| `HELLO,BOMBOO,<fw>,<caps…>` | Sent on boot, then every 500 ms until the first PING. e.g. `HELLO,BOMBOO,1,LCD,BTN:RBYG,BUZ,POT,WIRE:4,LED:3` |
| `PONG` | Heartbeat reply |
| `BTN,<R\|B\|Y\|G>,<1\|0>` | Button down/up. Unity timestamps it and works out hold times |
| `POT,<0-1023>` | Dial, smoothed, sent when it changes by more than 8, at most 20 Hz |
| `WIRE,<1-4>,<1\|0>` / `WIRES,<mask>` | Wire inserted or pulled, or the full state |
| `ERR,<text>` | Parse error |

**Disconnects:** if either side hears nothing for 2 s, Unity goes to PAUSED and the bomb shows `LINK LOST`. The round resumes on reconnect.

---

## 6. Stages

| Stage | Phases | Result |
|---|---|---|
| **A: headset + PC** | A0–A7 (IMPLEMENTATION_PLAN) | The complete framework and UI, playable with the virtual bomb, plus your puzzles as they're written |
| **Gate H** | Combine the capabilities your puzzles need → choose the kit | Parts list + pin map, parts ordered |
| **A8** | Firmware in Wokwi while the parts ship | Firmware passes the conformance script |
| **B: parts** | B1–B5 | v1.0 on real hardware |

---

## 7. Risks

| Risk | Mitigation |
|---|---|
| QR flaky over Link | Lock after one good detection, reboot the headset, calibration fallback |
| Desktop window mirrors the headset (an information leak) | Spike S3. Fallback: a separate virtual-bomb app |
| Hands can't hear the virtual buzzer over Link | Spike S4. Route VR audio to the PC speakers in virtual mode |
| Virtual and real bombs behave differently | One conformance script, run against both |
| Your puzzles need hardware outside the tiers | Spare pins A2/A3, and a custom capability name. A Mega if you run out of pins |
| Twin drifts after locking | Fix the box to the table, re-scan button, keep the Guardian the same |
| Eyes leans and sees the LCD | A 3 cm hood around the LCD, and Eyes stays seated |
| Small text unreadable in passthrough | ≥ 3 cm text at 1 m, emissive materials, short cards |
| COM port busy (Arduino IDE open) | A clear error in the F1 panel and the setup guide |

## 8. Open questions

1. **Arduino model:** Uno, Nano or Mega? This can wait until Gate H, and depends on how many inputs your puzzles need.
2. **Who runs the PC:** a game master using the F1 panel, or fully self-service?
3. **Setting:** a short demo for an event, or a game night? That decides the default mode lengths.
