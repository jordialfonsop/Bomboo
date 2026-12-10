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
| Hardware | An **Arduino Uno + Grove Base Shield** with 2 buttons, a knob, 2 LEDs, a buzzer and a **Grove LCD RGB Backlight** (HARDWARE.md). A **capability-based device layer**, plus a **hybrid device** that draws any missing part on the PC | Hands plays on the real box now, and the kit can grow without code changes |
| Puzzles | A **plug-in framework** (§3.4) with a wizard, sandbox and generic tests | You design the puzzles. The framework makes adding one cheap |
| Bomb anchoring | MRUK **QR trackable** on the box's back panel, locked after it stabilises | Native on Quest 3. Locking avoids jitter and a known flakiness over Link |
| Anchoring fallback | **Controller calibration** on two printed crosshairs | Always works, and takes about 5 s |
| AR UI | **uGUI world-space canvases + TextMeshPro**, with Meta Interaction SDK ray interaction | Ray-to-canvas works out of the box with controllers, and hands later |
| Desktop UI | **UI Toolkit** (screen-space), with the LCD drawn to a point-filtered texture | Crisp 2D UI, independent of the headset's rendering |
| Desktop vs headset view | The desktop window **must not mirror the headset**. Use `XRSettings.gameViewRenderMode = None` and a separate non-XR camera/UI for the window | Mirroring would leak Eyes' information to Hands (verify in spike S3) |
| Firmware | Developed **on the real Uno** now (Wokwi is optional, for working without the board) | The board is already here, so each step gets checked on real hardware |
| Serial link | 115200 baud, port found by `HELLO` (not by COM number), **DTR off** so connecting doesn't reset the board | The Grove buzzer sounds during a reset, and COM numbers change between USB ports |

---

## 2. Spikes (first, headset + PC only)

| # | Spike | Pass criteria |
|---|---|---|
| S1 | **Passthrough over Link**, in the Editor and a Windows `.exe` | Passthrough is visible, with a cube rendered on top |
| S2 | **MRUK QR detection over Link** | A printed 10 cm QR is detected and a cube sits on it within about 1 cm. It's still detected after a second Play run (reboot the headset if it isn't) |
| S3 | **Desktop window ≠ headset view** | The headset shows the passthrough scene while the PC window shows a different UI Toolkit screen. No mirror |
| S4 | **Audio routing** | Game audio can play from the PC speakers while running over Link (needed so Hands hears the virtual buzzer) |
| S5 | **Serial** (`System.IO.Ports`) with the real Uno. **Can be done now** | Found by `HELLO` with DTR off, round trip under 30 ms, **no reset or buzzer chirp** on connect |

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
    Device/      IBombDevice, Protocol, DeviceCaps, DeviceProfile, VirtualBombDevice, SerialBombDevice, HybridBombDevice, DeviceProvider, ConformanceRunner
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
  - **`SerialBombDevice`**:
    - Opens each COM port at 115200 with **`DtrEnable = false`**, so the board doesn't reset and the buzzer doesn't chirp.
    - Sends `PING`, and accepts the port that answers `HELLO,BOMBOO,…`. That port is saved as a hint for next time.
    - A read thread feeds a `ConcurrentQueue`. PING runs at 4 Hz, a PONG timeout raises `Disconnected`, and it re-scans every 2 s.
  - **`HybridBombDevice`** wraps a `SerialBombDevice` and a `VirtualBombDevice`.
    - Each capability is routed to the real board if its `HELLO` lists it, and to the virtual one otherwise.
    - It's a fallback: with today's board every part is real, so `serial` is the default. Hybrid covers an unplugged module, or a new part you're still trying out (HARDWARE.md §5).
- **`DeviceProfile`** presets: **`Grove-Current`** (the board as it is now: `BTN:2,POT:1,LED:2,BUZ,LCD:RGB`), and any others you add. The virtual bomb uses the one set in `config.json` (`virtualProfile`). On connect, Unity compares the real `HELLO` with the expected profile, and shows any difference in the F1 panel.
- **`ConformanceRunner`** runs the shared conformance script (command lines → expected responses) against any `IBombDevice`.
- **`config.json`** (in `persistentDataPath`): `device` (`virtual`/`serial`/`hybrid`), `virtualProfile`, `comPortHint`, `defaultMode`, `volumes`, `boxDimensionsOverride`.
- **Buttons are numbered, not coloured.** The protocol sends `BTN,1` and `BTN,2`. The profile gives each button a **label** (e.g. "B1", or a colour sticker you add) that the LCD, the field guide and the AR all use.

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

## 4. Arduino (what you have now, and how it grows)

The full wiring, gotchas and bring-up steps are in **HARDWARE.md**. This section is the summary the code depends on.

### 4.0 Current kit and growth path

| Step | Hardware | Capabilities in `HELLO` | Status |
|---|---|---|---|
| 0 — Virtual | PC screen only | any profile | Available |
| **1 — Grove kit (now)** | Uno + Grove Base Shield, 2 buttons, rotary angle sensor, 2 LEDs, Grove Buzzer v1.2, **Grove LCD RGB Backlight** | `BTN:2,POT:1,LED:2,BUZ,LCD:RGB` | **Plugged in and probed (10 Dec 2026)**. Everything the framework needs |
| 2 — Your additions | More Grove modules on D2, D8, A0, A2, A3 (buttons, sensors, LEDs) | e.g. `BTN:4`, `LIGHT`, new names | Driven by your puzzles (Gate H) |
| 3 — Out of pins | Grove I/O expander on I2C, or an Arduino Mega | — | Only if your puzzles need more than 5 more modules |

The framework works with step 1 as it is: two buttons plus the knob are enough to navigate menus (knob picks, B2 confirms, B1 goes back). Puzzles state the capabilities they need, and the game skips any that the connected kit can't support.

### 4.1 Parts list

| Part | Have? | Notes |
|---|---|---|
| Arduino Uno | ✅ | USB VID 2A03, PID 0043 |
| Grove Base Shield | ✅ | VCC switch on **5V** |
| Grove Button ×2 | ✅ | D6, D7. Active HIGH (they have their own pull-down) |
| Grove Rotary Angle Sensor | ✅ | A1 |
| Grove LED ×2 | ✅ | D3, D5. Colour stickers or LED colours set the labels |
| Grove Buzzer v1.2 | ✅ | D4. HIGH = sound. Pitch support is checked in bring-up step 5 |
| **Grove LCD RGB Backlight** | ✅ | On an I2C port. Text at 0x3E, backlight at 0x62 (v4) |
| Extra Grove buttons | optional | Only if your puzzles need more than 2 |
| Enclosure, about 22×14×12 cm | B3 | Front: LCD and inputs. Back: a flat panel at least 12×12 cm for the QR |
| USB cable 2–3 m, velcro | ✅/buy | The Uno's cable must reach the PC from the table |

### 4.2 Pin map (Uno + Grove shield) — mirrors `Config.h`

| Grove port | Pin | Use | Notes |
|---|---|---|---|
| D3 | D3 | LED 1 (strike 1) | On/off only: `tone()` blocks PWM on D3 |
| D4 | D4 | Buzzer | Set LOW first thing in `setup()` |
| D5 | D5 | LED 2 (strike 2 / signal) | PWM ok |
| D6 | D6 | Button 1 (B1) | Active HIGH |
| D7 | D7 | Button 2 (B2) | Active HIGH |
| A1 | A1 | Knob | Smoothed, 0–1023 |
| I2C | A4/A5 | Grove LCD RGB Backlight | Any of the 4 I2C ports, never a D port |
| D2, D8, A0, A2, A3 | — | Free for your puzzles | D8 can take a two-signal module (D8+D9) |
| UART | D0/D1 | **Reserved: USB serial** | Never plug a module here |

### 4.3 Firmware (single sketch, non-blocking, developed on the real Uno)

```
loop():  SerialLink.poll() · Buttons.update() · Dial.update() · Buzzer.update()
         · Leds.update() · Display.update() · Watchdog.update()
```
- **`Config.h`:** the pin map and flags (`HAS_LCD`, `BUZ_TONE`, `SELFTEST_SOUND`). The capability list in `HELLO` is built from these, so the firmware can't claim parts that aren't configured. Full listing in HARDWARE.md §6.
- **First lines of `setup()`:** buzzer pin LOW, LED pins LOW, then `Serial.begin(115200)`.
- **`Buttons.h`:** active-HIGH, 20 ms debounce, sends `BTN,<n>,1|0`.
- **`Display.h`**: a 2×16 shadow buffer, so only changed characters are written. Also custom glyph upload, `~0…~7` escapes, the local `MM:SS` timer, blinking, and RGB backlight colours.
- **`Buzzer.h`:** pattern tables in `PROGMEM`, **copied from the virtual bomb's `SoundPatterns`**, played by a non-blocking step player. If `BUZ_TONE` is 0, pitches play as beeps of the same length.
- **`Watchdog.h`:** no PING for 2 s → `LINK LOST` on the LCD, or LED 1 blinks if there's no LCD, and the timer freezes.
- **Self-test:** hold B1+B2 at power-up. LEDs blink, inputs are echoed over serial, and the buzzer chirps only if `SELFTEST_SOUND` is 1.
- No `delay()`, and `F()` for constant strings. Free RAM must stay above 500 bytes.
- No LCD library needed: `test_lcd` drives both chips with plain `Wire` (0x3E text, 0x62 backlight), which saves flash and RAM. Seeed's `rgb_lcd.h` is an alternative.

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
| `LED,<n>,<0/1>` | Set LED 1 or 2 (ignored if the kit has none) |
| `MODE,<IDLE\|ARMED\|BOOM\|WIN>` | Global mode |
| `BL,<r>,<g>,<b>` | LCD backlight colour (only with `LCD:RGB`) |

### Bomb → PC

| Message | Meaning |
|---|---|
| `HELLO,BOMBOO,<fw>,<caps…>` | Sent on boot, in reply to the first `PING`, and every 500 ms until then. Today: `HELLO,BOMBOO,1,BTN:2,POT:1,LED:2,BUZ,LCD:RGB` |
| `PONG` | Heartbeat reply |
| `BTN,<n>,<1\|0>` | Button `n` (1-based) down/up. Unity timestamps it and works out hold times. Labels (B1, or a colour) come from the device profile |
| `POT,<0-1023>` | Dial, smoothed, sent when it changes by more than 8, at most 20 Hz |
| `WIRE,<n>,<1\|0>` / `WIRES,<mask>` | Reserved for pull-wire modules, if you add them |
| `ERR,<text>` | Parse error |

**Connecting:** Unity opens the port with DTR off (no reset), sends `PING`, and waits up to 3 s for `HELLO`. If the board was just reset (e.g. after an upload), the `HELLO` it sends on boot also counts.

**Disconnects:** if either side hears nothing for 2 s, Unity goes to PAUSED and the bomb shows `LINK LOST` (or blinks LED 1). Unity re-scans every 2 s; the round resumes on `HELLO`.

---

## 6. Stages

| Stage | Phases | Result |
|---|---|---|
| **A: headset + PC + Grove kit** | A0–A7 (IMPLEMENTATION_PLAN). Firmware and the serial link (A2b) are built alongside, on the real Uno | The complete framework and UI, playable on the real box (LCD, buttons, knob, LEDs, buzzer) |
| **Gate H** | Combine the capabilities your puzzles need → what (if anything) to add to the Grove kit | Shopping list + updated `Config.h` |
| **B: finish the box** | B1–B5 | v1.0 in its enclosure |

---

## 7. Risks

| Risk | Mitigation |
|---|---|
| QR flaky over Link | Lock after one good detection, reboot the headset, calibration fallback |
| Desktop window mirrors the headset (an information leak) | Spike S3. Fallback: a separate virtual-bomb app |
| Hands can't hear the virtual buzzer over Link | Spike S4. Route VR audio to the PC speakers in virtual mode |
| Virtual and real bombs behave differently | One conformance script, run against both |
| Your puzzles need more than the Grove kit | 5 free ports (D2, D8, A0, A2, A3) plus I2C, a custom capability name, then an I2C expander or a Mega |
| Buzzer sounds when the board resets | DTR off on connect, buzzer pin LOW first thing, unplug the buzzer while uploading |
| `HELLO` doesn't match the expected profile (a module unplugged) | The F1 panel shows the difference; hybrid mode can draw the missing part on the PC |
| Twin drifts after locking | Fix the box to the table, re-scan button, keep the Guardian the same |
| Eyes leans and sees the LCD | A 3 cm hood around the LCD, and Eyes stays seated |
| Small text unreadable in passthrough | ≥ 3 cm text at 1 m, emissive materials, short cards |
| COM port busy (Arduino IDE open) | A clear error in the F1 panel and the setup guide |

## 8. Open questions

1. **Extra modules:** beyond the Grove LCD, which modules do your puzzles need? Decided at Gate H.
2. **Who runs the PC:** a game master using the F1 panel, or fully self-service?
3. **Setting:** a short demo for an event, or a game night? That decides the default mode lengths.
