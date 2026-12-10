# Bomboo — Implementation Plan (headset-first, framework + UI)

The full process from an empty repo to a finished game.

**What this plan covers:** the **functionality and UI** of the game: the round loop, the virtual and real bomb, AR anchoring, the X-ray twin, every UI screen, and a **puzzle framework**.

**What it doesn't cover:** the **puzzles themselves**, which you design. They run as their own track, and plug into the framework from phase A4 on.

**Current situation (10 Dec 2026):** you have the Quest 3, the PC and Link, **and an Arduino Uno with a Grove Base Shield**: 2 buttons, a knob, 2 LEDs, a buzzer and a **Grove LCD RGB Backlight**: every part the framework needs. The exact wiring is in [HARDWARE.md](HARDWARE.md).

- What the game and UI are: [GAME_DESIGN.md](GAME_DESIGN.md)
- How it's built: [TECHNICAL_PLAN.md](TECHNICAL_PLAN.md)
- What's wired and how it connects: [HARDWARE.md](HARDWARE.md)
- How to set it up: [SETUP_GUIDE.md](SETUP_GUIDE.md)

---

## Strategy

1. **Virtual bomb first, real board right behind it.**
   - Hands can play a pixel-accurate copy of the Arduino bomb on the PC screen. It's a first-class device that also ships in v1.0.
   - Because the Uno is already here, the **serial link and firmware are built in parallel** (phase A2b). From then on Hands plays on the **real box**. The virtual bomb stays as a backup, and **hybrid mode** can draw any part that's missing.
   - A **cardboard box** with a printed QR code stands in for the bomb in AR. The Uno can sit inside it from day one.
2. **Framework before puzzles.**
   - Build the round loop, the UI and a puzzle plug-in API, with a wizard, sandbox and tests.
   - A placeholder **Test Puzzle** proves the whole pipeline works, so your puzzles drop straight in.
3. **Your puzzles decide what to add.** Each puzzle declares the parts it needs. At **Gate H** those needs are combined with the Grove kit you have, and you buy only what's missing (maybe nothing).
4. **Every link is checked continuously:** handshake by `HELLO`, heartbeat, auto-reconnect, and a conformance script that both the virtual and the real bomb must pass (HARDWARE.md §4).

```
YOUR TRACK:  puzzle design on paper ───────────────► implement in framework (A6) ───► playtest (A7)
                                                       ▲ starts once A4 is done
STAGE A:  A0 Setup → A1 Spikes → A2 Core + virtual bomb → A3 AR anchoring + twin + Eyes UI
          → A4 Puzzle framework + Test Puzzle → A5 Game flow & full UI → A6 Puzzle integration → A7 Playtests
                         │                                                              │
                         └► A2b Arduino link + firmware on the real Uno                 │
                                                                                        ▼
GATE H:   combine the capabilities your puzzles need → what (if anything) to add to the Grove kit → buy
          ▼
STAGE B:  B1 Add the new modules → B2 Box-only play → B3 Final enclosure → B4 Test & tune → B5 Release
```

| Phase | What | Est. (days) | Needs |
|---|---|---|---|
| A0 | Environment & repo setup | 1 | Headset, PC |
| A1 | Spikes: passthrough, QR, desktop ≠ headset view, audio routing | 1–2 | Headset, printed QR |
| A2 | Core loop + device layer + **virtual bomb** (Hands' UI) | 5–6 | PC |
| **A2b** | **Arduino link + firmware on the real Uno** | 3–4 | Uno + Grove kit |
| A3 | Cardboard bomb + anchoring + twin + Eyes UI shell | 4–5 | Headset, cardboard |
| A4 | **Puzzle framework** + tools + Test Puzzle → first full round | 3–4 | Headset + PC |
| A5 | Game flow and **complete UI** on all three surfaces | 4–5 | Headset + PC |
| A6 | Integrate **your puzzles** | about 1–2 per puzzle | Your designs |
| A7 | Playtests → **Gate H** (what to add) | 2–3 | Players |
| B1 | Add the new modules (Grove LCD first) | 1–2 (+ shipping) | New modules |
| B2 | Box-only play, tune the feel | 1–2 | Full kit |
| B3 | Final enclosure | 3–5 | Parts, materials |
| B4 | Testing & tuning | 3–4 | Everything |
| B5 | Release | 1–2 | — |
| | **Total (framework + UI + hardware)** | **≈ 32–45 working days + about 1–2 days per puzzle** | |

---

## Target repo layout

```
Bomboo/
├─ docs/                      design, technical plan, this plan, setup guide, PDF
├─ unity/Bomboo/              Unity project (Assets/Bomboo/... per TECHNICAL_PLAN §3.2)
├─ firmware/
│  ├─ probe/BombooProbe/      read-only hardware probe     ✅ (used 10 Dec 2026)
│  ├─ BombooBomb/             sketch + Config.h            ← A2b
│  ├─ conformance.txt         shared protocol test script  ← A2
│  └─ tests/                  per-module bring-up sketches ← A2b
├─ tools/docs-pdf/            PDF builder
└─ hardware/                  QR + crosshairs PDF, cardboard template, parts list, wiring, enclosure
```

---

# Stage A — Headset + PC only

## A0 — Environment & repo setup (≈ 1 day)

- [ ] Developer Mode on the Quest 3 (Meta Horizon phone app, developer account).
- [ ] Meta Horizon Link PC app: run the cable test, and turn on **Developer Runtime Features**, **Passthrough over Link** and **Spatial data over Link**.
- [ ] Unity Hub + **Unity 6 LTS** (Windows Build Support). Git LFS.
- [ ] Repo: create the folders above, and **move the Unity `.gitignore` into `unity/Bomboo/`** (its root-anchored paths don't work from the repo root). Add a root `.gitignore` for OS junk, and `.gitattributes` for LFS (images, audio, models).
- [ ] Create the Unity project at `unity/Bomboo` (Universal 3D template).

✅ **Done when:** Link home shows in the headset, and the Unity project opens.

## A1 — Spikes (≈ 1–2 days)

All of these go in `Sandbox_Spikes.unity`. Details are in TECHNICAL_PLAN §2.

- [ ] **S1 Passthrough** in the Editor and a `.exe`: install Meta XR Core SDK and MRUK, run the Project Setup Tool, add the Camera Rig + Passthrough building blocks and a test cube.
- [ ] **S2 QR over Link:** print a 10 cm `BOMBOO:BOX:v1` QR, spawn a cube on detection, re-run Play, measure the error (≤ 1 cm).
- [ ] **S3 Desktop ≠ headset:** set `XRSettings.gameViewRenderMode = None`, and render a UI Toolkit screen to the desktop window while the headset shows passthrough. Check this in the **built `.exe`**, not only in the Editor.
- [ ] **S4 Audio:** play a test tone over Link and get it out of the **PC speakers** (Link app audio settings).

🚦 **Decision gate**
- S2 fails → controller calibration becomes the main anchoring method.
- S3 fails → the virtual bomb runs as a second small app.
- S4 fails → put a small USB or Bluetooth speaker on the table as the "buzzer" output.

✅ **Done when:** all four spikes pass, or their fallbacks are chosen.

## A2 — Core loop + device layer + virtual bomb (≈ 5–6 days)

**Project**
- [ ] Packages: Meta XR Core SDK, MRUK, Meta XR Interaction SDK, TextMeshPro, Input System, Test Framework.
- [ ] Player Settings: Mono, .NET Framework API compatibility, Linear colour space.
- [ ] Assembly definitions: Runtime, Editor, Tests.EditMode, Tests.PlayMode.

**Device layer** (TECHNICAL_PLAN §3.3, §5)
- [ ] `Protocol`: encodes and decodes every message, including `HELLO` with capabilities. Unit tests.
- [ ] `DeviceCaps`, `DeviceProfile` presets (**`Grove-Current`**: `BTN:2,POT:1,LED:2,BUZ,LCD:RGB`), `DeviceProvider`.
- [ ] **`VirtualBombDevice`:** the firmware's behaviour in C#, driven by protocol text (LCD + CGRAM + local timer, numbered buttons, dial, LEDs, buzzer patterns).
- [ ] `SerialBombDevice` and `HybridBombDevice`: written here, tested on the real Uno in A2b.
- [ ] **`firmware/conformance.txt`** + `ConformanceRunner`: an EditMode test that runs the script against the virtual bomb. The same file is used against the real firmware later.

**Core** (GAME_DESIGN §4)
- [ ] `SeededRandom`, `RoundConfig` per mode (Training/Easy/Normal/Hard), `BombContext` (seed, serial tag, caps), `BombTimer` (rate, 30 s warning, re-sync to the device every 1 s), `StrikeManager` (with reasons), `GameManager` (every state, including PAUSED), and `Grading`.
- [ ] `LcdScreens`: every framework LCD screen from GAME_DESIGN §6.1. Unit tests check each line is ≤ 16 characters and the puzzle area is reserved correctly (strike glyph in slot 7, timer in columns 11–15).
- [ ] `config.json` load and save, with defaults written on first run.

**Hands' UI: the virtual bomb view** (GAME_DESIGN §6.3)
- [ ] `LcdRenderer`: a 95×17 px texture (5×8 cells, 1 px gaps), point-filtered, green backlight, with an HD44780-style character ROM and custom glyphs.
- [ ] `VirtualBombView` (UI Toolkit):
  - One big button (≥ 120 px) per button in the profile, labelled from the profile (B1, B2…), with pressed and held states, and the keys `1`, `2`…
  - A dial knob (drag or wheel), shown only if the profile has one.
  - LED row, and a profile badge.
  - **In hybrid mode** only the parts the board lacks are drawn (e.g. just the LCD, full-screen, if its cable is out).
- [ ] Buzzer: the square-wave synth plays `SoundPatterns`.
- [ ] `NeutralScreen` for real-hardware mode. The F1 overlay is a stub for now.

✅ **Done when:** on the PC alone, a round can go lobby → arming → active (with a dummy "press B2 to solve") → defused, or a time-out → exploded → results; switching profiles changes the virtual bomb's parts; and the protocol, conformance and LCD-layout tests pass.

## A2b — Arduino link + firmware on the real Uno (≈ 3–4 days, alongside A2/A3)

Follows the bring-up checklist in HARDWARE.md §7. Keep the buzzer **unplugged** until you're ready for sound tests.

**Bring-up sketches** (`firmware/tests/`)
- [x] Probe: I2C scan, pin report, live input recording. Found: buttons D6/D7, knob A1, LEDs D3/D5, buzzer D4, and the Grove LCD on I2C (0x3E + 0x62).
- [x] `test_lcd` (silent): text, 8 custom glyphs, backlight colours. All confirmed.
- [ ] `test_leds` (silent), then `test_buzzer_beep` and `test_buzzer_tone` **only when noise is OK**. The tone test decides `BUZ_TONE`.

**Firmware v1** (`firmware/BombooBomb/`, TECHNICAL_PLAN §4.3)
- [ ] `Config.h` exactly as in HARDWARE.md §6. Buzzer and LED pins LOW as the first lines of `setup()`.
- [ ] `SerialLink`, `Buttons` (active HIGH, debounced), `Dial`, `Leds`, `Buzzer` (patterns copied from `SoundPatterns`), `Display` (shadow buffer, glyphs, local timer, backlight colour), `Watchdog` (`LINK LOST` on the LCD).
- [ ] Self-test: hold B1+B2 at power-up.

**Connectivity** (HARDWARE.md §4)
- [ ] **Spike S5:** `SerialBombDevice` opens each port with **DTR off**, finds the Uno by `HELLO` (whatever its COM number), and the round trip is under 30 ms. **No reset and no buzzer chirp on connect.**
- [ ] Heartbeat and recovery: unplug the USB mid-round → PAUSED within 2 s; plug it back in → resumes on `HELLO`. A busy port (Arduino IDE serial monitor open) shows "COM busy".
- [ ] Capability check: the F1 panel shows the board's `HELLO` vs the expected `Grove-Current` profile, and highlights a missing module.
- [ ] **`conformance.txt` passes on the real Uno**, run by `ConformanceRunner` over serial (the same script as the virtual bomb).
- [ ] **Hybrid fallback:** unplug the LCD cable with `device: "hybrid"`, and the LCD appears on the PC screen while the rest stays real.

✅ **Done when:** a dummy round plays entirely on the real box (LCD, buttons, knob, LEDs, buzzer), and survives a USB unplug/replug; conformance passes on both bombs.

## A3 — Cardboard bomb + anchoring + twin + Eyes UI shell (≈ 4–5 days)

**Cardboard bomb**
- [ ] A box of about 22×14×12 cm (**keep these dimensions** for the final enclosure). Print and glue on the 10 cm QR on the back, two crosshairs at the bottom corners, and a front-panel sticker. Put the templates in `hardware/`.
- [ ] Cut holes in the front for the 2 Grove buttons, the knob and the 2 LEDs, and put the Uno inside, so Hands already uses the real box. Leave a slot where the Grove LCD will go.

**Anchoring** (TECHNICAL_PLAN §3.5)
- [ ] `BoxDimensions` asset, `QrAnchorProvider`, `PoseStabilizer`, `ControllerCalibrationAnchorProvider`, and `AnchorManager` (re-scan on B/F5, Lost → PAUSED).

**Twin** (TECHNICAL_PLAN §3.6)
- [ ] Procedural `BombTwin`, depth mask, `SocketRegistry` (Top/Back/Left/Right/Above), and the alignment gizmo.

**Eyes UI shell** (GAME_DESIGN §6.2)
- [ ] Interaction SDK ray interaction on world-space canvases (controllers).
- [ ] **Scan prompt** (reticle, stabilising ring, "Locked ✓", the 10 s calibration offer) and the **calibration prompts**.
- [ ] **Status chips**, the **twin HUD** (timer, strike pips, progress dots, `TAG: ?????`) and **banners** (lazy-follow).
- [ ] Visual style: emissive materials, the colour scheme, text ≥ 3 cm at 1 m. Check it seated at the real table distance.

✅ **Done when:** Eyes sees the twin within about 1 cm of the cardboard box for 10 minutes, and the HUD's timer and strikes match the virtual bomb.

## A4 — Puzzle framework + tools + Test Puzzle (≈ 3–4 days)

From this point you can implement your own puzzles (A6) as soon as they're designed.

- [ ] `BombPuzzle` base class and API (TECHNICAL_PLAN §3.4):
  - `LcdArea` (enforces the puzzle area and glyph slots 0–6), `PuzzleAudio`, `PuzzleLeds`, sockets
  - `Correct` / `Strike(reason)` / `Solved`, and `OnEyesInteract`
- [ ] `PuzzleConfig` (per-difficulty parameters, field guide cards, sockets) and `PuzzleVariant` (chosen by capabilities).
- [ ] `ModulePicker`: filters by `RequiredCaps`, picks the best variant, orders from the seed. Unit tests, including "no puzzle fits this profile" (a clear error in the lobby).
- [ ] `FeedbackService`: one call drives every surface in GAME_DESIGN §5.
- [ ] **`NewPuzzleWizard`**: generates the class, config, prefab and card from a template.
- [ ] **`PuzzleSandbox.unity`**: one puzzle, the virtual bomb, a desktop orbit view of the twin, and fields for the seed, difficulty and profile.
- [ ] **Generic `ISolver` fuzz test:** finds every puzzle with a solver and runs 10,000 seeds per variant and difficulty.
- [ ] **`TestPuzzle`**, made with the wizard: Eyes sees a number on a socket (1 or 2, or a knob position), and Hands presses that button or turns the knob there. It has an `ISolver`, and is excluded from release builds.

✅ **Done when:** a Normal bomb made of 4 Test Puzzles plays start to finish with the headset and the virtual bomb, and the wizard produces a puzzle that runs in the sandbox with no code changes.

## A5 — Game flow and complete UI (≈ 4–5 days)

**LCD / virtual bomb (Hands)**
- [ ] Lobby: **the knob picks the mode, B2 confirms, B1 goes back** (works with just 2 buttons). `WAITING FOR EYES`.
- [ ] Arming 3-2-1 with the tag, the strike and module-clear overlays, defused / exploded / results screens, and `PAUSED` / `LINK LOST`.

**Headset (Eyes)**
- [ ] **READY button** on the lid, and chips that mirror Hands' mode.
- [ ] **Field guide panel:** header (name + n/N), the card body (rich text, tables, sprite), the puzzle list with status, and thumbstick scrolling.
- [ ] **Strike feedback** (vignette + shake + reason banner), the solve effect on the socket, the under-30-s strobe, the defuse hatch opening and confetti, and the explosion with its red tint.
- [ ] **Results panel:** grade, time, strikes, a per-puzzle times table, the seed, and **Play again** / **Lobby** buttons.
- [ ] Spatial audio from the twin: ticks, a heartbeat under 30 s, and the win and explosion sounds.

**PC**
- [ ] **F1 game-master panel:** device and caps (and any difference from the expected profile), COM port and link health (last PONG, round trip), anchor, state, spoiler toggle (a puzzle can optionally show its solution), protocol log, profile switcher, force solve, add strike, restart with seed, and a link to the sandbox.

**Flow**
- [ ] **Training mode:** pick one puzzle, no timer, unlimited strikes, with the "how to talk" card.
- [ ] **Pause and resume** on: device disconnect, anchor lost, headset taken off.
- [ ] `RoundLogger` CSV output.

✅ **Done when:** boot → lobby → round → results → another round works with no keyboard or F1, every screen in GAME_DESIGN §6 exists, and pause and resume work for all three causes.

## A6 — Integrate your puzzles (≈ 1–2 days per puzzle, ongoing)

For each puzzle you design, follow the checklist in GAME_DESIGN §7.5:

1. [ ] Create it with the **New Puzzle wizard**.
2. [ ] Write `Generate` (deterministic), the input handling, the LCD content, the AR visual on its sockets, and a field guide card for each difficulty.
3. [ ] Declare `RequiredCaps` and any **variants** for kits without some part.
4. [ ] Add an `ISolver` if you can, so the 10,000-seed fuzz test covers it.
5. [ ] Play it in the **sandbox** with each relevant profile, then in a full round with the headset.

**Framework feedback loop:** if a puzzle needs something the API doesn't offer (a new input type, a new socket, a new feedback event), add it to the framework once rather than working around it in the puzzle. Write down each change.

✅ **Done when:** enough puzzles exist for your Normal mode, and they all pass the checklist.

## A7 — Playtests → Gate H (≈ 2–3 days)

- [ ] At least 4–5 pairs: Training → Easy → Normal, using the virtual bomb and the cardboard box.
- [ ] Framework questions (GAME_DESIGN §10) plus your own puzzle questions. Use the CSV logs.
- [ ] Tune the `RoundConfig` and `PuzzleConfig` values (no code changes).

**Gate H: decide the hardware**
- [ ] List the `RequiredCaps` and variants of every puzzle you're keeping, and **combine them**. That's your kit (TECHNICAL_PLAN §4.0).
- [ ] Decide whether each optional part is worth having over its variant. For example: does the dial feel better than the two-button fallback?
- [ ] Any new part (a sensor, more buttons)? Give it a capability name, a free Grove port (D2, D8, A0, A2, A3, or I2C), and add it to the virtual bomb.
- [ ] Update **HARDWARE.md §1 and §8**, `Config.h` and the `Grove-…` profile together, and **buy any missing modules**.

✅ **Done when:** the additions are chosen, documented and ordered.

---

# Stage B — Finish the box

## B1 — Add any new modules (≈ 1–2 days, or skip)
- [ ] Plug in one module at a time on its planned Grove port, and re-run the probe after each.
- [ ] Any other modules from Gate H: a test sketch each, then a `Config.h` flag and capability.
- [ ] The conformance script passes on the real board with every module. Then a 30-minute soak test.

✅ **Done when:** the board's `HELLO` matches the final profile, and conformance passes.

## B2 — Box-only play (≈ 1–2 days)
- [ ] Set `device` to `serial`: nothing is drawn on the PC any more, and the PC shows the neutral screen.
- [ ] Tune what feels different on real hardware: debounce, the dial's curve, buzzer volume and timing, the LCD backlight colours.
- [ ] Send VR audio back to the **headset** for spatial sound (the real buzzer makes its own sound).

✅ **Done when:** a full Normal round with your puzzles plays on the real hardware.

## B3 — Final enclosure (≈ 3–5 days)
- [ ] **Same outer size** as the cardboard box.
- [ ] Front: LCD window with a **3 cm hood**, plus the inputs.
- [ ] Back: a flat QR area, the crosshairs, and a USB notch with strain relief.
- [ ] Mount the Grove modules on the front panel (the Grove cables make this easy). Print the QR at 100 % (check it's 10 cm) and glue it flat.
- [ ] Measure the finished box, update `BoxDimensions`, and check the alignment gizmo shows ≤ 1 cm.

✅ **Done when:** it survives 20 rough rounds, and the twin lines up with it.

## B4 — Testing & tuning (≈ 3–4 days)
- [ ] Automated: protocol, conformance (virtual + real), LCD layout, picker, fuzz, and a PlayMode full round.
- [ ] Robustness: a 1-hour soak, USB unplug/replug, headset off and on, a Link restart, a busy COM port.
- [ ] Playtests with real hardware, at least 5 new pairs. Tune `RoundConfig` until the win rates feel right for your audience.

✅ **Done when:** no blocker bugs, and pause and resume works for every cause.

## B5 — Release (≈ 1–2 days)
- [ ] Windows build zipped and attached to a GitHub release `v1.0`. Firmware tagged.
- [ ] `hardware/`: printables, parts list, wiring, enclosure files.
- [ ] Update SETUP_GUIDE.md, then rebuild the PDF (`python tools/docs-pdf/build_pdf.py`).

✅ **Done when:** someone else sets up and plays using only the setup guide.

---

## v1.0 Definition of Done

- [ ] Face-to-face play: Hands on the real box, Eyes on the aligned X-ray twin over Link.
- [ ] QR anchoring plus a calibration fallback, and re-scan.
- [ ] The complete round loop with every mode, pause and resume, grading, seeds and CSV logs.
- [ ] **Every UI screen in GAME_DESIGN §6** on the LCD, the headset and the PC.
- [ ] **The puzzle framework:** API, wizard, sandbox, fuzz tests, capability-based variants.
- [ ] Your puzzles integrated and passing the checklist.
- [ ] Virtual bomb mode still works, as a backup and for demos.
- [ ] The real bomb passes the conformance script, the soak test and the disconnect tests.
- [ ] Setup guide, printables, firmware and build released.
