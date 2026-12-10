# Bomboo — Implementation Plan (zero → v1.0)

The full process from an empty repo to a finished game you can set up and play. Each phase has **tasks** (checkboxes) and a **Done when** check. Don't start a phase until the previous phase's check passes, unless it's marked as a parallel track.

- What the game is: [GAME_DESIGN.md](GAME_DESIGN.md)
- How it's built (architecture, protocol, pin map): [TECHNICAL_PLAN.md](TECHNICAL_PLAN.md)

---

## Overview

```
            ┌─ Hardware track ─────────────────────────────────────────────┐
            │  P2 Breadboard → P3 Firmware ─────────────→ P9 Enclosure ────┤
P0 Setup →  P1 Spikes                                                     ├→ P10 Test & tune → P11 Release
            │  P4 Unity foundation → P5 Vertical slice → P6 AR → P7 Modules → P8 Polish ┘
            └─ Software track ───────────────────────────────────────────────────────────┘
```

| Phase | What | Est. (days) | Track |
|---|---|---|---|
| P0 | Environment & repo setup | 1 | — |
| P1 | Tech spikes (passthrough, QR, serial) | 1–2 | — |
| P2 | Hardware on breadboard | 2–3 | Hardware |
| P3 | Arduino firmware | 3–4 | Hardware |
| P4 | Unity foundation | 3–4 | Software |
| P5 | Vertical slice: one module, no headset | 2–3 | Software (needs P3) |
| P6 | AR layer: anchoring + twin | 4–5 | Software |
| P7 | Remaining 4 modules | 6–8 | Software |
| P8 | Game flow, feedback, polish | 3–4 | Software |
| P9 | Final enclosure | 3–5 | Hardware (start any time after P3) |
| P10 | Testing, playtests, tuning | 4–5 | — |
| P11 | Release packaging & setup guide | 1–2 | — |
| | **Total** | **≈ 33–50 working days** | about 8–12 weeks part-time for one person; faster with two working in parallel tracks |

---

## Target repo layout

```
Bomboo/
├─ docs/                      design, technical plan, this plan, SETUP_GUIDE (P11)
├─ firmware/
│  ├─ BombooBomb/             final sketch (.ino + .h modules)
│  └─ tests/                  one tiny sketch per component (P2)
├─ unity/Bomboo/              Unity project
├─ tools/bench/               optional Processing serial test bench
└─ hardware/                  wiring diagram, BOM, enclosure cut files, printable QR + crosshair PDF
```

---

## P0 — Environment & repo setup (≈ 1 day)

**Headset & Link**
- [ ] Create or verify a Meta developer account (an organisation is needed for developer mode).
- [ ] Turn on **Developer Mode** for the Quest 3 in the Meta Horizon phone app.
- [ ] Install the **Meta Horizon Link** PC app. Connect the Link cable and run the cable test. You need a USB 3 port and roughly 2 Gbps or more.
- [ ] In the Link app (Settings → Developer, or Beta on older versions), enable **Developer Runtime Features**, then **Passthrough over Link** and **Spatial data over Link**. Sign in with the developer account on both the PC app and the headset.
- [ ] Check the PC meets Link's GPU requirements.

**Tools**
- [ ] Unity Hub + **Unity 6 LTS** with Windows Build Support.
- [ ] Arduino IDE 2.x + the **hd44780** library (by Bill Perry).
- [ ] *(Optional)* Processing 4, for the serial test bench.
- [ ] Git LFS (`git lfs install`).

**Repo**
- [ ] Create the folder layout above.
- [ ] **Fix the .gitignore.** The current Unity `.gitignore` uses root-anchored paths (`/[Ll]ibrary/`), so it won't ignore anything inside `unity/Bomboo/`. Move it to `unity/Bomboo/.gitignore`, where nested gitignores resolve relative to their own folder, and add a small root `.gitignore` for OS and editor junk.
- [ ] Add `.gitattributes` with LFS for `*.png *.psd *.fbx *.wav *.mp3 *.ogg *.tga *.exr *.pdf`.
- [ ] Create the Unity project at `unity/Bomboo` from the **Universal 3D (URP)** template.

✅ **Done when:** the headset shows the Link home environment, the Unity project opens, and the Arduino IDE can upload Blink to the board.

---

## P1 — Tech spikes (≈ 1–2 days)

Do these in a throwaway `Scenes/Sandbox_Spikes.unity`. The goal is to find out whether the risky parts work before building on them.

**S1 — Passthrough over Link**
- [ ] Install **Meta XR Core SDK** and **Meta MR Utility Kit** (v83+).
- [ ] Run the **Meta XR Project Setup Tool** and apply all fixes. Use the XR plug-in it recommends for your SDK version.
- [ ] Add the Building Blocks **Camera Rig** and **Passthrough**, plus a 10 cm cube at 1 m.
- [ ] Press Play and check you see passthrough with the cube.
- [ ] Make a **Windows build** (scripting backend **Mono**). Run the `.exe` with Link active and check passthrough again.

**S2 — QR detection over Link**
- [ ] Open the MRUK QR code sample (`MRUKSamples/QRCodeDetection`) or reproduce it: an MRUK prefab with QR code trackables enabled, subscribed to trackable-added and trackable-removed events.
- [ ] Print a 10 cm QR with the payload `BOMBOO:BOX:v1` and tape it to a box.
- [ ] On detection, spawn a cube at the trackable pose and log the payload.
- [ ] Test: detect it, stop, Play again, and check it's detected again. If it isn't, reboot the headset and note whether that fixes it (this is Meta's documented workaround).
- [ ] Test the same in the Windows `.exe`.
- [ ] Measure the error: how far the cube centre is from the printed QR centre (target ≤ 1 cm).

**S3 — Serial**
- [ ] Arduino echo sketch: reply `PONG` to `PING`, and print `BTN` when a button is pressed.
- [ ] Unity: Player Settings → **Api Compatibility Level = .NET Framework**, then a script using `System.IO.Ports.SerialPort` on a background read thread.
- [ ] Measure the PING→PONG round trip with a `Stopwatch` (target < 30 ms).
- [ ] Check the error message when the Arduino IDE serial monitor already has the port open.

🚦 **Decision gate**
- S2 ok → QR is the main anchoring method.
- S2 flaky → controller calibration becomes the main method and QR is "nice to have".
- S1 or S3 fails → stop and fix it. Nothing else works without them.

---

## P2 — Hardware on breadboard (≈ 2–3 days) · *Hardware track*

Order the parts from the BOM in TECHNICAL_PLAN §4.1, plus spares: 2 extra buttons and 6 extra jumpers. Wire **one component at a time** following the pin map, with a separate test sketch in `firmware/tests/` for each.

- [ ] **LCD** (`test_lcd`): hd44780 HelloWorld. Adjust the contrast trimmer on the backpack, and write down the I2C address.
- [ ] **Custom glyph** (`test_glyph`): show one 5×8 custom character, to confirm CGRAM works.
- [ ] **Buttons** (`test_buttons`): `INPUT_PULLUP`, print press and release, and check there's no bouncing with 20 ms debounce.
- [ ] **Buzzer** (`test_buzzer`): sweep 200→2000 Hz. Check the volume, and change the resistor (47–220 Ω) if it's too loud or too quiet.
- [ ] **Dial** (`test_dial`): print `analogRead(A0)`. Note which direction is low, and check the noise (it should be ±2 after smoothing).
- [ ] **Wires** (`test_wires`): pull and insert each of the 4 jumpers, and check you get clean transitions.
- [ ] **LEDs** (`test_leds`).
- [ ] **All together** (`test_selftest`): a combined test that cycles through everything. It becomes the firmware's self-test mode.
- [ ] Draw the wiring diagram (Fritzing, or a clear photo plus a pin table) and save it in `hardware/`.

✅ **Done when:** the self-test sketch exercises every component on one breadboard without glitches.

---

## P3 — Arduino firmware (≈ 3–4 days) · *Hardware track*

Implement the protocol from TECHNICAL_PLAN §5 in `firmware/BombooBomb/`.

**Files**
- `Config.h`: pins, timings and the firmware version.
- `SerialLink.h`: 64-byte line buffer; lines that are too long are dropped with `ERR`; comma tokeniser; dispatch table.
- `Display.h`: a 2×16 **shadow buffer**, so only changed characters are written (no flicker); `~0..~7` glyph escapes; `GLY` upload; local timer rendering `mm:ss` at any row and column; blinking.
- `Buttons.h`: debounce, `BTN,<c>,<1|0>` events.
- `Dial.h`: exponential smoothing; send when the value changes by more than 8, at most 20 Hz.
- `Wires.h`: 100 ms stable-state filter, `WIRE,n,0|1` events, `WIRES,<mask>` on request.
- `Buzzer.h`: pattern table in `PROGMEM` (TICK, BLIP, STRIKE, SOLVED, ARM, WIN, BOOM, LINKLOST) and a non-blocking step player. `TONE` overrides the current pattern.
- `Leds.h`, `Watchdog.h` (no PING for 2 s → `LINK LOST` screen and timer frozen), `SelfTest.h` (hold R+G at boot).

**Behaviour**
- [ ] On boot, show `BOMBOO v1` / `WAITING FOR PC` and send `HELLO,BOMBOO,1` every 500 ms until the first `PING`.
- [ ] Use `F("...")` for all constant strings, to keep RAM free (the Uno has only 2 KB).
- [ ] No `delay()` anywhere.

**Testing**
- [ ] Write a manual test script in `firmware/README.md`: a list of commands to paste into the Serial Monitor, with the expected result for each.
- [ ] *(Optional)* Processing bench in `tools/bench/`: on-screen buttons that send each command, plus a live log of incoming events and round-trip time.
- [ ] **Soak test:** run 30 min with PING at 4 Hz and random LCD, TONE and SND traffic. Check there are no resets, no lost lines and no frozen display.
- [ ] Check free RAM is above 500 bytes. Report it in the self-test output.

✅ **Done when:** every message in the protocol tables behaves as specified, and the soak test passes.

---

## P4 — Unity foundation (≈ 3–4 days) · *Software track*

**Project config**
- [ ] Packages: Meta XR Core SDK, MR Utility Kit, TextMeshPro, Input System, Unity Test Framework.
- [ ] Player Settings: .NET Framework API compatibility, Mono backend, Linear colour space.
- [ ] Assembly definitions: `Bomboo.Runtime` (all game code), `Bomboo.Tests.EditMode` and `Bomboo.Tests.PlayMode`, so the rules logic is unit-testable.

**Link layer** (`Scripts/Link/`)
- [ ] `Protocol`: pure C# encoding and decoding of every message. **Unit tests** for round-trips and malformed lines.
- [ ] `IBombDevice`, `DeviceEvent`, `Command` types.
- [ ] `SerialBombDevice`:
  - Port scan: try each COM port and wait 1.5 s for `HELLO`.
  - Remember the last good port.
  - Read thread feeds a `ConcurrentQueue`.
  - PING at 4 Hz.
  - PONG timeout raises a `Disconnected` event, and the device auto-reconnects.
- [ ] `MockBombDevice`: a desktop UI panel with a 16×2 virtual LCD that renders custom glyphs, 4 buttons (keys `1`–`4`), a dial slider (mouse wheel), 4 wire toggles (`Q W E R`) and a buzzer log. It plays a synthesised beep for `TONE`.
- [ ] `DeviceProvider`: picks the serial or mock device from config, and can switch at runtime.

**Core** (`Scripts/Core/`)
- [ ] `SeededRandom` (deterministic, with its own state, not `UnityEngine.Random`).
- [ ] `Difficulty` + `RoundConfig` ScriptableObjects (Easy/Normal/Hard), holding every tunable from GAME_DESIGN §4 and §11.
- [ ] `BombContext`: tag generator (format `L D - L D`, no I or O), seed, difficulty, strikes, hardware flags.
- [ ] `BombTimer`: rate multiplier, events at 30 s and 0 s, and a `TMR` re-sync sent to the Arduino every 1 s.
- [ ] `StrikeManager`: counts strikes, applies the speed-up, and fires events with a reason string.
- [ ] `GameManager`: state machine `Linking → Lobby → Arming → Active → Defused/Exploded → Results`.
- [ ] `LcdService`: a high-level API, `ShowScreen(line0, line1)`, which keeps the tag in the corner and only sends rows that changed.
- [ ] `SoundService`: maps game events to an Arduino `SND` id plus a headset audio clip.

**Desktop panel & config**
- [ ] `DesktopDebugPanel`: device status, anchor status (stub for now), state, timer, strikes, a spoiler toggle showing the current solution, a serial log, and buttons for **force solve**, **add strike** and **restart with seed**.
- [ ] `config.json` in `Application.persistentDataPath`. Fields: `comPort`, `useMock`, `hasWires`, `hasDial`, `defaultDifficulty`, `volumes`, `boxDimensionsOverride`. Write the defaults on first run.

✅ **Done when:** on the desktop with the mock device, a round goes Lobby → Arming → Active → Defused (via a dummy module solved by pressing G) or Exploded (when the timer runs out) → Results → Lobby, and the protocol unit tests pass.

---

## P5 — Vertical slice: Pressure Valve, no headset (≈ 2–3 days)

This proves the game is fun **before** spending time on AR.

- [ ] `BombModule` abstract class (TECHNICAL_PLAN §3.3), plus `ModuleVisual` and `FieldGuideCard` (ScriptableObject with the rule text for each difficulty).
- [ ] `PressureValve`:
  - Generator: word, colour and needle curve.
  - Hold rule (GAME_DESIGN §11.5).
  - Band logic, and the 300 ms accidental-press filter.
  - Buzzer tick rate rises with the needle.
- [ ] **Unit tests:** the hold rule for every word × colour × tag-parity combination, and band hit/miss at the edges.
- [ ] Temporary **flat** visual: the gauge and the field guide drawn on the desktop window.
- [ ] Play it with the **real Arduino**. One person holds the hardware, the other watches the desktop screen as a stand-in for Eyes.

✅ **Done when:** two people play 5 rounds of Pressure Valve with the real Arduino, and both understand why each strike happened. Note whether it's fun and what to change, and feed that into P7.

---

## P6 — AR layer: anchoring and twin (≈ 4–5 days)

**Rig**
- [ ] `Main.unity`: the camera rig with a passthrough underlay, the MRUK prefab with QR trackables on, and a desktop mirror view.

**Test box**
- [ ] Make a cardboard box at about the final size (22×14×12 cm). Put the 10 cm QR on the **back panel** and the wire header on top.
- [ ] Create a `BoxDimensions` ScriptableObject: size, QR centre offset, wire hole positions and the crosshair positions.

**Anchoring** (`Scripts/Anchoring/`)
- [ ] `QrAnchorProvider`: filters for the `BOMBOO:BOX:v1` payload.
- [ ] `PoseStabilizer`: about 1 s of samples, the spread check from TECHNICAL_PLAN §3.4, then lock with up snapped to world up.
- [ ] `ControllerCalibrationAnchorProvider`: touch two crosshairs with the controller tip.
- [ ] `AnchorManager`: states `Searching → Stabilizing → Locked`. Re-scan on controller **B** or desktop key **F5**. If QR finds nothing within 10 s, it offers calibration.
- [ ] Eyes-side prompts: "Look at the back of the bomb" with a scan reticle, then "Locked ✓".

**Twin** (`Scripts/Twin/`, `Prefabs/BombTwin`)
- [ ] Build the twin procedurally from `BoxDimensions`, so a change to the real box only needs new numbers.
- [ ] Depth-mask box, back "maintenance hatch" window, and sockets for `Top`, `Back`, `Left`, `Right` and `Guide`.
- [ ] **Alignment gizmo** (debug toggle): a wireframe of the real box edges and the wire holes, to check the overlay error is ≤ 1 cm.
- [ ] Eyes HUD on the back panel: timer, strike lights and `TAG: ?????`.
- [ ] Status banners: Linking, Arduino disconnected, Anchor lost.
- [ ] Field guide panel: a world-space uGUI canvas with TextMeshPro, to Eyes' left of the box, with the active card expanded.
- [ ] Move Pressure Valve's gauge to a hologram above the lid.

**Readability pass**
- [ ] Emissive, bright materials. Field guide text ≥ 3 cm tall at 1 m.
- [ ] Check it with Eyes **seated** at the real table distance.

✅ **Done when:** Eyes, seated, sees the twin within about 1 cm of the real box edges for a 10-minute session, and a full Pressure Valve round can be played with the headset on.

---

## P7 — Remaining modules (≈ 6–8 days)

**Checklist for every module**
1. [ ] Rules and generator in pure C#, following GAME_DESIGN §11 exactly.
2. [ ] **Unit tests:** hand-written cases from the rule table, plus a **fuzz test over 10,000 seeds**. Every generated bomb must be solvable, have exactly one correct answer, and avoid impossible states.
3. [ ] LCD screens (both rows, with the tag in the corner).
4. [ ] Arduino feedback: SND/TONE/LED usage.
5. [ ] AR visual on its socket, plus the field guide card text.
6. [ ] Tested three ways: mock device on the desktop → real Arduino on the desktop → headset at the table.

**Order and module-specific notes**

1. **Sync Window** (easiest)
   - Number stream with the "valid number at least every 4 numbers" guarantee, and the grace window.
   - Hard twist: same-digit numbers.

2. **Frequency Lock**
   - Map the dial to pitch on a log scale.
   - Rate-limit the `TONE` chirps to 10 Hz, so they don't overflow the serial link.
   - AR scope: two sine traces drawn with LineRenderers, a coloured frame, and a green state when in tolerance.
   - Hard: target drift.
   - Button-only fallback when `hasDial = false`.

3. **Glyph Relay**
   - `GlyphLibrary` ScriptableObject: 12 glyphs stored as **8-byte arrays**, the same bytes that are uploaded with `GLY`.
   - Generate the AR panel textures **from those same bytes**, so the hologram and the LCD always match pixel for pixel.
   - Panel generator with decoys (exactly 3 of 4). Upload 4 glyphs to CGRAM when the module starts.
   - Hard: blinking glyph via `Display` blink.

4. **Live Wires**
   - Use the wire hole positions from `BoxDimensions` to place the coloured overlay *on* the real jumpers, plus traces going down into the hatch.
   - Lobby check: all 4 inserted (`WIRES` mask).
   - Strike → re-evaluate the rules with the remaining wires.
   - Virtual variant when `hasWires = false`: Eyes points the controller at a wire and pulls the trigger while Hands holds the safety button.

✅ **Done when:** all 5 modules pass their checklist, and a Normal bomb (4 random modules) can be played start to finish with the headset.

---

## P8 — Game flow, feedback and polish (≈ 3–4 days)

**Flow**
- [ ] **Lobby on the LCD:** R/B choose Easy/Normal/Hard/Training, and G confirms. Show `INSERT ALL WIRES` if the wire mask isn't full, and `WAITING FOR EYES` until the anchor is locked.
- [ ] **Eyes ready:** a "READY" hologram button on the twin, pressed with the trigger or a pinch. The round only arms when both players are ready.
- [ ] **Arming:** a 3-2-1 sequence on the LCD with the ARM sound. The tag appears and the shell "closes" in AR.
- [ ] **Results:** both sides show the grade, time, strikes and seed. Hands presses G to return to the lobby; Eyes gets a "Play again" button.
- [ ] **Training bomb:** Pressure Valve only, no timer, with the "how to talk" card.
- [ ] **Interference** event on Hard (GAME_DESIGN §11.7).
- [ ] **Pause:** if the Arduino disconnects or the headset is removed, pause the timer and show banners on both sides.

**Feedback** (all of GAME_DESIGN §7)
- [ ] Finalise the firmware sound patterns, tuned by ear on the real buzzer inside the box.
- [ ] AR effects: strike shake and red flash, module-solved particles, under-30-s strobe, defuse confetti, explosion particles, and a red full-view tint on explode (a tinted quad in front of the camera).
- [ ] Spatial audio from the twin's position: ticks, heartbeat under 30 s, explosion and win sting.

**Logging & settings**
- [ ] `RoundLogger`: CSV logs per round and per module (TECHNICAL_PLAN §3.7).
- [ ] Desktop settings panel that edits and saves `config.json`.

✅ **Done when:** you can go boot → lobby → round → results → another round **without touching the PC keyboard or mouse**.

---

## P9 — Final enclosure (≈ 3–5 days) · *Hardware track, start any time after P3*

**Design** (about 22×14×12 cm; generate a finger-joint box with a box generator and laser-cut 3 mm MDF, or 3D-print the panels)
- [ ] **Measure the real parts before cutting.** A 1602 module's visible window and board size vary.
- [ ] **Front panel:** LCD window, a **3 cm hood around the LCD** (blocks Eyes peeking from the side), 4 button holes, dial hole, LED holes, and R/B/Y/G labels.
- [ ] **Top lid:** a slot for the female header, number stickers 1–4 readable from both sides, and screws (not glue) so you can get inside.
- [ ] **Back panel:** a flat area for the QR plus the two calibration crosshairs, and a USB notch with strain relief.
- [ ] Velcro strips on the bottom.

**Build**
- [ ] Move the circuit from the breadboard to perfboard or a screw-terminal shield, and mount the Uno on standoffs.
- [ ] Hot-glue the connectors, label the wires inside, and add strain relief on the jumpers' GND bus.
- [ ] Paint it a matte "bomb" colour, and keep the QR area matte white.
- [ ] Print the QR at **100 % scale**, check it measures 10 cm, and glue it dead flat.

**Calibrate the twin**
- [ ] Measure the final box and enter the numbers in `BoxDimensions` (size, QR offset, wire holes, crosshairs).
- [ ] Use the alignment gizmo to check the error is ≤ 1 cm.

✅ **Done when:** the box survives 20 rounds of wire pulling and button mashing with nothing coming loose, and the twin lines up with it.

---

## P10 — Testing, playtests and tuning (≈ 4–5 days)

**Automated** (run before every playtest)
- [ ] EditMode tests: protocol, every module's rules, and the 10,000-seed generator fuzz.
- [ ] PlayMode test: run a whole Normal round with `MockBombDevice` and scripted correct inputs → Defused, and scripted wrong inputs → Exploded.

**Robustness**
- [ ] 1-hour soak test with the real hardware and repeated rounds.
- [ ] Unplug the Arduino USB mid-round → pause → replug → resume.
- [ ] Take the headset off and put it back on; quit and restart Link.
- [ ] COM port busy (Arduino IDE open) shows a clear message.
- [ ] Run a cold start of the whole setup with the setup guide (P11), done by someone other than you.

**Playtests** (at least 5 pairs who haven't played before)
- [ ] Protocol: a 1-minute briefing → training bomb → Easy → Normal. Observe without helping.
- [ ] Note where people get confused, which strikes feel unfair, and what they say out loud. Use the CSV logs.
- [ ] A short questionnaire covering the design's playtest questions (GAME_DESIGN §10).
- [ ] Tune **only through the ScriptableObjects and config** (tolerances, bands, timers), so no code changes are needed.

**Tuning targets**

| Difficulty | First-try win rate |
|---|---|
| Easy | ~70 % |
| Normal | ~40–50 % |
| Hard | ~20 % |

✅ **Done when:** the targets are roughly met, there are no blocker or crash bugs, and the strikes testers called unfair are fixed.

---

## P11 — Release packaging (≈ 1–2 days)

- [ ] Final Windows build in `Builds/`, which is gitignored. Zip it and attach it to a GitHub release `v1.0`.
- [ ] Final firmware committed and tagged. Put the board, port and library versions in `firmware/README.md`.
- [ ] `hardware/`: printable QR + crosshair PDF (with a "print at 100 %" note), wiring diagram, BOM and enclosure cut files.
- [ ] `docs/SETUP_GUIDE.md`, for the day you play:
  1. Place the box on the table with velcro, back panel facing Eyes' chair.
  2. Plug the Arduino USB and the Link cable into the PC.
  3. Start the Meta Horizon Link app, put the headset on and enable Link.
  4. Launch `Bomboo.exe`. The desktop panel should show Arduino ✓.
  5. Eyes sits down and looks at the back of the box until the anchor shows ✓ (or calibrates with the crosshairs).
  6. Hands picks a difficulty on the LCD. Eyes presses READY.
  - Plus a troubleshooting table: QR not detected → reboot the headset or use calibration; Arduino not found → close the Arduino IDE or check the cable; no passthrough → check the Link developer toggles.
- [ ] Spare kit: extra jumper wires, a spare printed QR, a USB cable and a spare button.

✅ **Done when:** someone else sets up and plays a full round using only `SETUP_GUIDE.md`.

---

## v1.0 Definition of Done (the "fully functional game")

- [ ] Two players sit face to face. Hands uses the real box, and Eyes sees an aligned X-ray twin in passthrough over Link.
- [ ] The bomb anchors from the QR on the back panel, with working controller calibration as a fallback.
- [ ] 5 modules (Frequency Lock, Glyph Relay, Live Wires, Pressure Valve, Sync Window), each following the GAME_DESIGN §11 rules, with a fallback for each piece of optional hardware.
- [ ] Easy, Normal, Hard and Training modes. Seeded, replayable bombs.
- [ ] A full loop with no keyboard: lobby → arming → round → results → lobby.
- [ ] All feedback from GAME_DESIGN §7 on the LCD, buzzer, LEDs, AR and audio.
- [ ] Survives disconnects (pause and resume), and passes the 1-hour soak.
- [ ] Unit tests, the generator fuzz and the PlayMode test all pass.
- [ ] Setup guide, printable assets, firmware and the Windows build all released.

## After v1.0 (ideas, not scheduled)

- More modules: a light sensor, a tilt switch, a second LCD.
- Eyes does more: a virtual tool belt (scanner, multimeter) for poking at the twin.
- A spectator screen on the PC that shows both views side by side, for events.
- Building the headset app as a standalone Android version with the Arduino over Wi-Fi (ESP32), so no PC or cable is needed.
