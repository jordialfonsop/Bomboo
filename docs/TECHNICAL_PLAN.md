# Bomboo — Technical Plan

Companion to [GAME_DESIGN.md](GAME_DESIGN.md). Covers architecture, the Unity app, the Arduino firmware and hardware, the serial protocol, and the build milestones.

---

## 1. Architecture

```
┌──────────────┐  Link cable (USB-C)  ┌───────────────────────────────┐   USB serial 115200   ┌──────────────────┐
│   Quest 3    │◄────────────────────►│  Windows PC — Unity app       │◄────────────────────►│ Arduino Uno/Nano │
│ passthrough  │  video, head pose,   │  • game logic (AUTHORITY)     │  line-based ASCII    │ • LCD 16x2 (I2C) │
│ QR detection │  QR trackable poses  │  • AR twin rendering          │                      │ • buzzer         │
│ (MRUK)       │                      │  • serial link + mock device  │                      │ • buttons, dial, │
└──────────────┘                      │  • desktop debug window       │                      │   wires, LEDs    │
                                      └───────────────────────────────┘                      └──────────────────┘
```

### Key decisions

| Decision | Choice | Why |
|---|---|---|
| AR engine | **Unity** (not Processing) | Meta's XR SDK, MR Utility Kit (QR tracking) and passthrough over Link are Unity/Unreal-only. Processing can't drive Quest passthrough. |
| Processing's role | *Optional* **hardware test bench**: a sketch that speaks the serial protocol, to test firmware before Unity is ready | Fast to write, and useful in milestone M1. Skip it if Unity's mock tools are enough. |
| Who owns game state | **Unity (PC) is authoritative.** The Arduino is a smart terminal | Puzzle generation and rules live in C#, which is easier to iterate on. The twin and the hardware can't disagree. The firmware stays small and generic. |
| Arduino ↔ PC | USB serial on the **same PC** that runs Link | No networking, low latency, and the Arduino gets power from it too. |
| Bomb anchoring | **MRUK QR code trackable** on the box's **back panel** (facing Eyes), then **lock** the pose | It's native QR support on Quest 3. Locking avoids jitter and a known flakiness over Link (§3.4). |
| Anchoring fallback | **Controller calibration**: touch two printed crosshairs on the back panel with the controller | Always works over Link, and takes about 5 s. |

---

## 2. Spikes first (de-risk before building anything)

Prove these three things in a throwaway scene before M1. Each should take under half a day.

| # | Spike | Pass criteria |
|---|---|---|
| S1 | **Passthrough over Link** in Editor Play mode **and** in a Windows `.exe` build | Passthrough is visible in the headset with a cube rendered on top. |
| S2 | **MRUK QR detection over Link** | A printed QR is detected, a cube sits on it within ~1 cm, and it survives a second Play-mode run (if not, apply the workaround in §3.4). |
| S3 | **Serial in Unity** (`System.IO.Ports`) | Unity receives Arduino button presses and sends LCD text, with round-trip under 30 ms. |

If **S2 fails**, ship the controller-calibration fallback as the main method. The rest of the plan doesn't change.

---

## 3. Unity app

### 3.1 Setup
- **Unity 6 LTS**, URP, target **Windows x86_64**.
- **Meta XR Core SDK** and **Meta MR Utility Kit** (v83+, where QR detection is no longer experimental), installed through Package Manager or the Meta XR All-in-One SDK.
- **Player settings:** Api Compatibility Level = **.NET Framework**, which `System.IO.Ports` needs.
- **OVRManager:** Passthrough support = Required. Insight Passthrough enabled. Scene support enabled, which QR trackables need.
- **Camera:** clear flags = solid colour, alpha 0, plus an `OVRPassthroughLayer` underlay.
- **Meta Horizon Link PC app** → Settings → Developer (called Beta in older versions): turn on **Developer Runtime Features**, then **Passthrough over Link** and **Spatial data over Link**. Restart Unity afterwards. You need to be signed in to a developer account on both the PC app and the headset.

### 3.2 Project layout
```
Assets/Bomboo/
  Scripts/
    Core/        GameManager, GameState, BombTimer, StrikeManager, RoundConfig, SeededRandom
    Link/        IBombDevice, SerialBombDevice, MockBombDevice, Protocol (encode/decode), DeviceEvents
    Modules/     BombModule (abstract), FrequencyLock, GlyphRelay, LiveWires, PressureValve, SyncWindow
    Anchoring/   IBombAnchorProvider, QrAnchorProvider, ControllerCalibrationAnchorProvider, PoseStabilizer
    Twin/        BombTwin, DepthMask, FieldGuidePanel, ModuleVisual (per module)
    UI/          DesktopDebugPanel, ResultsPanel
    Telemetry/   RoundLogger (CSV)
  Prefabs/       BombTwin, module visuals, FieldGuide
  Art/ Audio/ Materials/
  Scenes/        Main.unity, Sandbox_Spikes.unity
```

### 3.3 Core classes

- **`IBombDevice`**: `event Action<DeviceEvent> OnEvent` and `Send(Command)`. It has two implementations:
  - `SerialBombDevice` reads on a background thread into a `ConcurrentQueue` and drains it on the main thread in `Update`. It auto-detects the COM port by trying each port and waiting for `HELLO,BOMBOO`, and remembers the last good port in `PlayerPrefs`.
  - `MockBombDevice` is an on-screen virtual LCD, buttons, dial and wires in the desktop window, with keyboard shortcuts. **The whole game must be playable without the Arduino.** This is essential for development.
- **`GameManager`** is a state machine (`Linking → Lobby → Arming → Active → Defused/Exploded → Results`). It owns `BombTimer`, `StrikeManager` and the list of modules.
- **`BombModule`** (abstract):
  ```csharp
  abstract void Generate(SeededRandom rng, Difficulty d, BombContext ctx); // ctx has serial tag, etc.
  abstract void OnActivate();                    // push LCD screen, glyphs, sounds
  abstract void OnDeviceEvent(DeviceEvent e);    // BTN / POT / WIRE
  abstract void Tick(float dt);                  // gauges, drift, windows
  event Action Solved; event Action<string> Strike; // reason string shown in results
  ModuleVisual Visual;                           // AR side
  FieldGuideCard Card;                           // rules shown to Eyes
  ```
- **`BombContext`** holds the shared facts rules can reference: serial tag, seed, difficulty and strike count.

### 3.4 Anchoring
- **QR payload** is `BOMBOO:BOX:v1`. Any other QR code is ignored.
- **Placement:** the QR goes on the **back panel**, facing Eyes. With Eyes seated about 1 m away, it's seen almost straight on, which gives the best detection.
- **Print** the QR at a known size (10 cm) on matte paper, with a white quiet-zone border. Glue it flat, since a curled sheet gives a tilted pose. Its bottom edge should be at least 3 cm above the table.
- **Box origin:** the centre of the box's bottom face. `BoxDimensions` stores the box width, depth and height, plus the QR's centre offset on the back panel. The twin is built in box-origin space, so `twinPose = qrPose * inverse(qrOffsetInBox)`.
- **`QrAnchorProvider`** subscribes to MRUK trackable events and filters `TrackableType.QRCode` with a matching payload.
- **`PoseStabilizer`** collects samples for about 1 s. Once the position spread is under 5 mm and the rotation spread under 1°, it **locks** the pose and spawns the twin. It also snaps the twin's "up" axis to world up, because the box sits flat on the table and this removes small QR tilt errors.
- After locking, it stops following QR updates. A controller button or desktop key triggers **Re-scan**.
- **Known Link issue:** Meta documents that over Link, QR detection may only work on the **first** run of the PC app, and that rebooting the headset clears it. Mitigations: locking means one good detection per session is enough; the desktop panel shows the anchor status; and the controller-calibration fallback is always one button away.
- **`ControllerCalibrationAnchorProvider`**: two printed crosshairs on the back panel, at its bottom-left and bottom-right corners. Eyes touches each with the tip of the right controller and pulls the trigger. Two points plus world up give a full pose.

### 3.5 The twin
- Model it to the **real box dimensions**. Measure after the enclosure is built, and store the numbers in `BoxDimensions`.
- **Faces as Eyes sees them:**
  - **Back:** a "maintenance hatch" window, the main X-ray view (circuit traces, the active module's internals) and the tag display.
  - **Top:** the wire overlay, plus floating holograms such as the scope and the gauge.
  - **Left/right:** glyph panels.
  - **Front:** never used for information, since Eyes can't see it.
- **A transparent "depth mask" box** the size of the real box writes depth only. Internals look like they're *inside* the box, and holograms behind it are hidden correctly.
- **Field guide panel** floats to Eyes' left of the box and turns to face Eyes on the Y axis only. Text is at least about 3 cm tall at 1 m. Put it on the side away from Eyes' dominant hand, so it doesn't get in the way of calibration.
- Each module visual sits on a set face or socket of the twin.
- **Rendering:** URP unlit/emissive materials read best over passthrough. Avoid dark colours, which look muddy.

### 3.6 Desktop window (game master / debug)
- A mirror of the HMD view, plus a panel with: COM status, anchor status, round state, current solution (**spoiler toggle**), a serial log, and buttons for **force solve module**, **add strike** and **restart with seed**.

### 3.7 Telemetry
- `RoundLogger` writes one CSV row per round (seed, difficulty, result, time left, strikes) and per module (solve time, strikes, strike reasons) to `%USERPROFILE%/Documents/Bomboo/logs`.

---

## 4. Arduino

### 4.1 Bill of materials

| Part | Qty | Notes |
|---|---|---|
| Arduino Uno R3 (or Nano) | 1 | Uno is easier to prototype on. Nano fits a smaller box. |
| 16×2 LCD with **I2C backpack** (PCF8574) | 1 | Needs only 2 pins. Address is usually 0x27 or 0x3F. |
| **Passive** piezo buzzer + 100 Ω resistor | 1 | Passive, so `tone()` can play pitches. |
| 12 mm arcade-style or tactile buttons (R, B, Y, G caps) | 4 | Label the caps with R/B/Y/G as well. |
| 10 kΩ linear potentiometer + knob | 1 | Frequency Lock. Optional (there's a button variant). |
| Black jumper wires (M-F) + 4-pin header + GND strip | 4 | Live Wires. Optional (there's a virtual variant). |
| 5 mm LEDs (2 red, 1 green) + 220 Ω resistors | 3 | Optional strike and solved lights. |
| Enclosure (laser-cut MDF, 3D print or a sturdy shoebox for the prototype), roughly 22×14×12 cm (W×D×H) | 1 | Front: LCD, buttons, dial, LEDs. Top: wire header. Back: flat panel at least 12×12 cm for the QR. |
| Female header + GND bus (or a small perfboard) on the lid | 1 | The 4 jumpers plug in here. |
| Velcro strips | 1 | Fix the box to the table. |
| USB cable (long, 2–3 m) | 1 | Reaches the PC. |

### 4.2 Pin map (Uno)

| Pin | Use | Mode |
|---|---|---|
| A4 / A5 | LCD SDA / SCL | I2C |
| D2, D3, D4, D5 | Buttons R, B, Y, G (to GND) | `INPUT_PULLUP` |
| D8 | Buzzer (+ via 100 Ω) | `tone()` |
| A0 | Potentiometer wiper | analog |
| D10, D11, D12, A1 | Wires 1–4 (each jumper connects the pin to GND) | `INPUT_PULLUP`: LOW = inserted, HIGH = pulled |
| D6, D7 | Strike LEDs | output |
| D9 | Solved LED | output |
| A2, A3 | Spare | — |

Avoid D13 for wire inputs: its onboard LED interferes with the pull-up. D0/D1 are reserved for USB serial.

### 4.3 Firmware structure (single sketch, non-blocking)
No `delay()` anywhere. Everything runs off `millis()` in `loop()`:

```
loop():
  SerialLink.poll()      // read lines, dispatch commands
  Buttons.update()       // 20 ms debounce → BTN events
  Wires.update()         // 100 ms stable → WIRE events
  Dial.update()          // smoothed, send POT only if Δ > 8, max 20 Hz
  Buzzer.update()        // plays sound patterns (sequences of tone steps)
  Display.update()       // local timer rendering; only rewrites changed chars
  Watchdog.update()      // no PING for 2 s → "LINK LOST", freeze timer
```
- **Library:** `hd44780` by Bill Perry (`hd44780_I2Cexp` auto-detects the I2C address and backpack wiring), or `LiquidCrystal_I2C`.
- **Custom glyphs:** the HD44780 has **8 custom character slots** (CGRAM). Unity uploads the 4 glyphs it needs per Glyph Relay round, so the pool can be bigger than 8.
- **Sound patterns** are stored in firmware as arrays of `{freq, ms}` steps (TICK, BLIP, STRIKE, SOLVED, ARM, WIN, BOOM, LINKLOST). Unity triggers them by ID, so the timing is tight and the serial traffic is small.
- **Local timer:** Unity sends the remaining time and rate, and the Arduino counts down and draws it by itself. Unity re-syncs every second, so the display never stutters because of serial timing.

---

## 5. Serial protocol (v1)

115200 baud, ASCII, one message per line (`\n`), fields separated by commas. Keep each line under 64 bytes, since the Uno's RX buffer is 64.

### PC → Arduino

| Message | Meaning |
|---|---|
| `PING` | Heartbeat, sent at 4 Hz. Arduino replies `PONG`. |
| `LCD,<row>,<text>` | Write row 0/1. Text is padded to 16 characters. `~0`…`~7` insert custom glyph slots 0–7. |
| `GLY,<slot>,<b0>…<b7>` | Upload a custom 5×8 glyph (8 hex bytes) to a slot. |
| `TMR,<ms_left>,<rate_x100>,<row>,<col>` | Start or re-sync the local countdown display at a position. `rate_x100=125` means 1.25× speed. |
| `TMR,STOP` | Freeze the timer display. |
| `SND,<id>` | Play a stored sound pattern. |
| `TONE,<hz>,<ms>` | Play a raw tone (Frequency Lock chirp). |
| `LED,<id>,<0/1>` | Set an LED. |
| `MODE,<IDLE|ARMED|BOOM|WIN>` | Global mode. Changes buzzer ticking and local behaviour. |

### Arduino → PC

| Message | Meaning |
|---|---|
| `HELLO,BOMBOO,<fw>` | Sent on boot and in reply to `PING` before the handshake. |
| `PONG` | Heartbeat reply. |
| `BTN,<R|B|Y|G>,<1|0>` | Button down (1) or up (0). Unity measures hold times itself. |
| `POT,<0-1023>` | Dial value (smoothed, sent only when it changes). |
| `WIRE,<1-4>,<1|0>` | Wire inserted (1) or pulled (0). |
| `WIRES,<bitmask>` | Full wire state, sent on connect and on request. |
| `ERR,<text>` | Parse error, for debugging. |

**Disconnect handling:** if the Arduino gets no `PING` for 2 s, it shows `LINK LOST`. If Unity gets no `PONG` for 2 s, it pauses the round and shows a banner, then resumes on reconnect.

---

## 6. Milestones

> The step-by-step version of these milestones, with every task and acceptance check, is in **[IMPLEMENTATION_PLAN.md](IMPLEMENTATION_PLAN.md)**.

| # | Milestone | Deliverable / exit criteria | Est. |
|---|---|---|---|
| **M0** | Spikes S1–S3 (§2) | All three pass, or the fallback is chosen | 1–2 days |
| **M1** | Hardware bring-up + firmware | Breadboard with every part working; firmware implements the full protocol; a serial-monitor or Processing bench script exercises every message | 3–4 days |
| **M2** | Unity core loop | State machine, timer, strikes, `SerialBombDevice` + `MockBombDevice`, **Pressure Valve** playable end-to-end on the desktop with no headset | 3–4 days |
| **M3** | AR anchoring + twin | QR lock (or calibration fallback), twin aligned to a test box (QR on back panel), depth mask, field guide panel, passthrough over Link | 3–5 days |
| **M4** | Remaining modules | Frequency Lock, Sync Window, Glyph Relay (glyph pool + face panels), Live Wires (physical + virtual variant) | 6–8 days |
| **M5** | Juice + flow | Lobby menu on the LCD, arming, results, all sounds and VFX from the feedback table, training bomb | 3–4 days |
| **M6** | Enclosure + playtesting | Final box with mounted parts, measured twin, 3+ pairs of playtesters, difficulty tuned from CSV logs | 4–5 days |

Estimates are for one person working part-time. **M1 and M2 can run in parallel**, because the mock device and the protocol spec decouple them.

---

## 7. Risks

| Risk | Impact | Mitigation |
|---|---|---|
| QR detection flaky over Link (a known MRUK issue) | Can't place the bomb | Lock the pose after one good detection; reboot the headset as the documented workaround; controller-calibration fallback |
| Passthrough over Link only works with developer features on | Doesn't work on a stock headset/PC | Fine for a dev/exhibition rig. Document the setup steps in the README |
| Twin drifts relative to the box after locking | The X-ray illusion breaks | Fix the box to the table, re-scan button, and keep the Guardian/boundary the same between sessions |
| Eyes leans over and sees the front panel | Information split breaks | A 3 cm hood/visor around the LCD on the front panel, plus the table rule (Eyes stays seated) |
| Serial port grabbed by the Arduino IDE serial monitor | Unity can't connect | Clear error in the desktop panel ("COM5 busy — close Arduino IDE") |
| Uno RX buffer overflow | Lost commands | Lines under 64 bytes, and LCD only sent on change, not every frame |
| Passthrough makes small text unreadable | Eyes can't use the guide | Big emissive text, and limit each card to 3 lines of rules |

---

## 8. Open questions for you

1. **Arduino model:** Uno, Nano or Mega? (The pin map assumes an Uno.)
2. **Optional hardware:** are the potentiometer and jumper wires in? Every module has a buttons-only fallback.
3. **Who runs the PC?** Is there a third person as game master (a desktop panel with spoilers), or should it be fully self-service?
4. **Target setting:** a class or exhibition demo (short rounds, a strong tutorial) or a game night (longer, harder bombs)?
