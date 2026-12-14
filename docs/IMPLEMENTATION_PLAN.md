# Bomboo — Implementation Plan

The full process from today to a finished game, combining:
- **Part 1** [STRUCTURE_PLAN.md](STRUCTURE_PLAN.md): platform, link, tracking, room and museum layout
- **Part 2** [GAMEPLAY_PLAN.md](GAMEPLAY_PLAN.md): mechanics, game logic, sequence, protocol, firmware
- **Part 3** [VISUALS_PLAN.md](VISUALS_PLAN.md): everything visual (style decided at the style-brief gate)
- Plus [HARDWARE.md](HARDWARE.md) and [SETUP_GUIDE.md](SETUP_GUIDE.md)

**Design source:** `docs/Game Design Document_Bomboo.pdf`.

**Current situation (10 Dec 2026):**
- Quest 3 available, to run **standalone**.
- Arduino Uno + Grove shield connected to the laptop by USB. **Working and tested:** LCD 16×2 RGB, knob, 2 buttons, 2 LEDs, buzzer.
- **The GDD needs 2 more buttons and an addressable LED strip** (HARDWARE §2). Every exhibit has a fallback until they arrive. *(12 Dec 2026: the console turned out to have a Grove LED Bar on D8 all along, now driven; the game runs on 2 buttons as designed. Nothing to order.)*

---

## Strategy

1. **Structure first, then mechanics in greybox, then visuals.** Nothing gets final art until the whole run is playable with blockouts and the style brief is in.
2. **Build every exhibit against `FakeBridge` first** (in the Editor, no board needed), then against the real bridge and Arduino. Both use the same protocol, and the same conformance script checks both.
3. **Device truth early.** A standalone APK at least twice a week; the Wi-Fi link (S2) and the serial link (S3) are proven in week 1.
4. **Order the missing parts on day 1**, so the strip and the extra buttons are there before Exhibits 2 and 3.

```
P0 Setup ─► P1 Spikes ─► P2 Structure ─► P3 Core logic + firmware v2 ─► P4 Exhibits 1→5 ─► P5 Greybox playtests
                                                                                              │
                                    STYLE BRIEF GATE (you provide the style) ◄────────────────┘
                                              │
                                              ▼
                                   P6 Visual production ─► P7 Audio, polish, performance ─► P8 Release
```

| Phase | What | Est. (days) | Part |
|---|---|---|---|
| P0 | Setup: repo, Unity Android project, bridge skeleton, order parts | 1–2 | 1 |
| P1 | Spikes S1–S5 (S6 when the strip arrives) | 2–3 | 1 |
| P2 | Structure: rig, locomotion, museum greybox, link, pause/recovery, tools | 6–8 | 1 |
| P3 | Core logic: run state machine, timer, exhibit framework, feedback, protocol v2, firmware v2 framework, NAV icons | 5–6 | 2 |
| P4 | Exhibits 1–5 (Quest + firmware + tests each) | 14–18 | 2 |
| P5 | Greybox playtests & tuning → **style brief gate** | 3–4 | 2 |
| P6 | Visual production (scope depends on the style) | 12–20 | 3 |
| P7 | Audio, polish, performance pass | 4–6 | 3 |
| P8 | Release | 1–2 | — |
| | **Total** | **≈ 48–69 working days** | |

---

## P0 — Setup (≈ 1–2 days)

- [x] **Order:** 2 × Grove Button, 1 × Grove WS2813 RGB LED strip (30 LEDs, 1 m). See HARDWARE §2. *(Not needed, 12 Dec 2026: the console already had a Grove LED Bar on D8, now driven by the firmware, plus a potentiometer on A2 and knobs on A0 and A1. The game runs on 2 buttons as designed; two more on D2 and A3 are optional.)*
- [x] Unity **6000.3.29f1** (6.3 LTS) with **Android Build Support** (SDK, NDK, OpenJDK). Meta Quest Developer Hub. Developer Mode on the Quest (it shows in `adb devices`).
- [x] Unity project `unity/Bomboo` (URP template). Android, IL2CPP, ARM64, Vulkan, min API 32 / target 34, app id `com.bomboo.game`. OpenXR 1.18.1 + Meta Quest feature + Meta XR feature set; Meta XR Core SDK + Interaction SDK **v210**; Project Setup Tool fixes applied (STRUCTURE_PLAN §2). All of it is scripted: menu **Bomboo → Setup** (see the README).
- [x] Repo layout:
  ```
  unity/Bomboo/          Unity project (its own .gitignore)
  bridge/BombooBridge/   .NET 8 console app (+ BombooBridge.Tests)
  firmware/BombooBomb/   firmware v2   (created in P3; probe/ and tests/ already exist)
  firmware/conformance.txt            (created in P3)
  docs/  tools/docs-pdf/
  ```
- [x] `.gitattributes` with Git LFS for images, audio, models, fonts and video.

**P0 notes (10 Dec 2026)**
- **Bridge:** skeleton builds with 0 warnings; 14 unit tests pass (line framing with the 64-byte limit, `#seq`/`ACK`, `HELLO` parsing, options). `--list-ports` sees COM11. The relay itself is P2.
- **APK:** `Builds/Bomboo-dev.apk` (≈ 51 MB; first IL2CPP build ≈ 7 min, then ≈ 2 min) installs and runs on the Quest 3: the log shows `[Bomboo] P0 hello scene running. XR device: 'OpenXR Display'` and the OpenXR session reaches FOCUSED with the Meta XR feature on. The 90 Hz check moves to S1 (it needs someone wearing the headset). Scene `P0_Hello`: OVRCameraRig (floor level), floor, four coloured cubes 2 m away (N red, E green, S blue, W yellow), and a heartbeat that logs `[Bomboo] fps=… refresh=…Hz` every 5 s (`adb logcat -s Unity`).
- **Gotcha 1:** Meta's fix *"Disable hand pinch detection through OVRInput"* adds the define `OVR_DISABLE_HAND_PINCH_BUTTON_MAPPING`. With SDK v210 on Unity 6000.3 the editor then **crashes on every start** (ucrtbase abort, 0xC0000409). Leave that item unfixed; `ApplyKnownWorkarounds` strips the define.
- **Gotcha 2:** the URP template ships with Render Graph **Compatibility Mode** on, and Unity 6.3 refuses to build with it. `ApplyKnownWorkarounds` turns it off.
- **Gotcha 3:** with nobody wearing the headset the Guardian dialog takes focus a couple of seconds after launch, so headset checks need someone wearing it. (From P1 the app suppresses the boundary while it runs.)
- **Gotcha 4:** two adb versions on this PC: Android Studio's (34.0.5, on PATH) and Unity's (37.0.1). Each kills the other's server, and a Unity build once hung for 25 min waiting on adb. Use Unity's copy: `C:\Program Files\Unity\Hub\Editor\6000.3.29f1\Editor\Data\PlaybackEngines\AndroidPlayer\SDK\platform-tools\adb.exe` (or put it first on PATH).

✅ **Done when:** an empty APK installs and runs on the Quest, and the bridge project builds.

## P1 — Spikes (≈ 2–3 days)

The details are in STRUCTURE_PLAN §10.

- [x] **S1** Standalone MR APK at 90 Hz: passthrough, boundary suppressed, room layout via MR Utility Kit, locomotion off. *(12 Dec 2026: the museum APK asks for 90 Hz and the headset reports 90; passthrough and scene are required and the boundary suppressible in the project (`ProjectSetup.cs`); the room comes from MR Utility Kit; there is no locomotion, only real walking. PerfTour: 90 fps in every view.)*
- [x] **S2** Quest ⇄ bridge over **your** Wi-Fi: discovery, latency, reconnect. *If client isolation blocks it, switch to the laptop hotspot or a travel router now.*
- [x] **S3** Bridge ⇄ Arduino: DTR-off connect, ACK/resend, 10,000 lines, no reset or chirp.
- [ ] **S4** Throwing feel through a 25 cm gap.
- [ ] **S5** Walk the tiles over a chasm in the real floor, fall, walk back: comfort and fairness.

**P1 notes (10 Dec 2026)**
- **S2 pass** on the home Wi-Fi (laptop on 5 GHz, same subnet): bridge found by broadcast at once; 1,000 PINGs median **4.5 ms**, 99th percentile **30.8 ms**, 0 lost (second run 4.2 / 25.1 ms). Wi-Fi off for 5 s → reconnected 7 s after the drop. One PING per run takes ≈ 450 ms (Wi-Fi power save): harmless, since the heartbeat allows 2 s and Exhibit 2's timing is judged on the Arduino.
- **S3 pass:** no reset when the bridge opens the port; 10,000 lines in order; 134 injected drops all resent and delivered, 101 injected duplicates all ignored; ACK round trip median **4.1 ms**, max 8.3 ms. The chirp itself is unchecked (buzzer unplugged), but it only happens on a reset.
- **S1 so far:** 90 fps steady, worst frame 11.1 ms. The first build reported both controllers untracked through `OVRInput`; the board now reads Unity's XR input as well.
- **Design fix:** the first spike scene was a fully virtual museum with teleport, and the second sized itself to the Guardian. Bomboo is a **passthrough MR app on the Quest 3 room layout**, never using the Guardian, so the plan and the scene now use passthrough, MR Utility Kit, a suppressed boundary and real walking only (STRUCTURE_PLAN §5–7). VISUALS_PLAN is still written for a fully virtual museum and needs reworking for MR.
- **Gotcha 6:** two Meta pieces draw **magenta over the whole view** in a URP build. `OVRScreenFade` looks up a built-in-pipeline shader by name at runtime (it isn't in the build) and leaves its 4 m quad in front of the eyes; the Interaction SDK rig's tunneling vignettes (`SmoothMovementTunneling`, `WallPenetrationTunneling`) use built-in-pipeline shaders too. The spike uses its own `ViewFade` (URP material) and deactivates the vignettes. `SpikeBoard` logs any renderer with an unsupported shader or near the eyes, and `adb shell screencap -p` captures the headset view, passthrough included.
- **Gotcha 5:** opening the Uno's serial port sends it a few junk bytes, so the first command arrives garbled (`ERR,UNKNOWN,????UP?`). The bridge sends a lone newline right after opening and drops the reply (`ArduinoPort.Resync`).
- **Gotcha 7:** Unity in batch mode (and probably the editor too) **crashes a few seconds after start** (ucrtbase 0xC0000409, the log ends with `Telemetry_Init … pluginVersion=1.208.0` then `Shut down.`). The cause is the Interaction SDK's native editor telemetry (`ISDKEngineTelemetry.dll`), which starts on every load; it likely trips over a stale Meta account session. Workaround on this PC: a patched copy of the package in `unity/Bomboo/Packages/com.meta.xr.sdk.interaction/` (git-ignored; Unity prefers an embedded package over the registry one) where `ISDKTelemetryEditorEvents.SendPackageImportedEvent()` and `ISDKTelemetryInitializer.Initialize()` return at once in the editor. Signing in again in the Meta Horizon Link app may fix the root cause; then delete the folder. Don't commit `packages-lock.json` while it says `"source": "embedded"` for that package.

🚦 **Gate:** S2 or S3 failing changes the architecture (e.g. a USB-tethered Quest with `adb reverse`), so don't continue until they pass or a fallback is chosen.

## P2 — Structure (≈ 6–8 days)

**Link** (STRUCTURE_PLAN §3–4)
- [x] `BombooBridge`: port scan by `HELLO`, TCP server, UDP discovery, `#seq` + ACK/resend, heartbeats, logs, operator commands, `--virtual` mode. *(The virtual board's mode logic waits for firmware v2, P3.)*
- [x] `BridgeClient` (with discovery), `Protocol`, `BombLink` (typed API), `FakeBridge` + Bomb Console window (Editor). EditMode tests pass; on the Quest the link stays Ready (RTT ≈ 18 ms).
- [x] Capability check against the GDD profile (`BoardCapabilities`); the warnings show in the wrist menu's connection panel and on the Main Hall status board.
- [x] Pause and resume for all causes (operator, laptop lost, bomb console lost, headset off); checkpoint saved at every change, "Resume run?" via RESUME on the main menu.
- [x] **Main menu (12 Dec 2026):** a panel floating in front of the Explorer (`MainMenu`, built by `MuseumSceneBuilder.BuildMainMenu`): the title with START and QUIT; START shows the search for the laptop and bomb console, then the getting-ready page (difficulty, READY, RESUME, BACK) with a tick for each player. The museum stays hidden (`MuseumReveal`) until the run starts and goes again on the way back to the menu. Replaces the START / RESUME buttons on the Main Hall's reading stand. *Picture: `docs/screenshots/00_main_menu.png`; still to try in the headset.*
- [x] **Lights off (12 Dec 2026):** during a run the real room goes dark: the room scan (walls, floor, ceiling, furniture; not door or window frames) is drawn with `Bomboo/Room Darkness`, which only adds alpha, so the passthrough behind it dims (93 %, raised from 82 % on 13 Dec 2026) while virtual pieces in front stay as they are; the virtual pieces' ambient light and moonlight drop to 10 % (was 25 %). `LightsOut` keeps a soft-edged pool of light on the exhibit in play (its wing's bounds + 35 cm, an 80 cm soft edge; in the finale the Main Hall and the four display cases) and a dim glow around the Explorer's feet, and moves the pool as each puzzle is solved. A breaker clunk 1.6 s after the museum appears, and again when the lights come back at the end. *Picture: `docs/screenshots/13_lights_out.png`; still to try in the headset (how dark is comfortable to walk in).*

**Player** (STRUCTURE_PLAN §5)
- [~] Rig: passthrough, boundary suppressed, all locomotion off; MRUK room loading with the "run Space Setup" and minimum-size checks; room colliders and occlusion; fall-and-walk-back. *(Audit 12 Dec 2026: done except **room colliders and occlusion** in the museum scene. "No room found. Run Space Setup" and "room below 3 × 3 m" are reported (`MuseumLayout`, `RoomFloor`); the Maat bridge's fall fades out and sends the Explorer back to walk from the start. Only the spike scene has an `EffectMesh` for the room's colliders, so in the museum a thrown ball isn't stopped by a real wall or table, and real furniture doesn't hide virtual pieces behind it. The layout keeps pieces clear of furniture, so neither has shown up yet; worth checking in the first playtest.)*
- [x] Interaction SDK set up for grab/throw, poke, snap sockets, ray UI. *(Audit 12 Dec 2026: grab and throw with controllers and hands (`GrabInteractable`, `HandGrabInteractable`: the Glass Wall's balls, the finale's cables), poke (the START/RESUME buttons, the Prehistory stones and eye, through `PokeInteractor`), the finale's four sockets take a pushed-in cable. The wrist menu is poked, not ray-pointed, so there's no ray UI; none is needed.)*

**Museum greybox** (STRUCTURE_PLAN §7, VISUALS_PLAN §1)
- [x] `MuseumLayout`: the 4 wings on real walls (one per wall first, away from doors and furniture), the Main Hall on free floor. Works in the test room (7.1 × 3.3 m, 14 furniture, 2 doors); the Egypt bridge is placed on free floor first since P4 (4.4). *Second room, 12 Dec 2026: 5.7 × 5.2 m, 5 walls, 4 furniture, 1 door: 3/3 wall wings placed, the bridge on free floor, both portal windows, reported to Bomboo Control.*
- [x] `WingController` with dormant / awake / engaged / done states (placeholder panel colours and spotlights).

**Tools**
- [~] Bridge console commands, the run log CSV (`files/logs/runs.csv` on the Quest), and the **wrist menu** (left ☰ or the left hand's menu pinch): timer, connection panel, room, difficulty, the Explorer's pause, "Resume run"; the hidden debug page (both thumbsticks 2 s, or 5 pokes on the panel's top-right corner) has skip, ±60 s and solve. Still to do: the manual laptop-IP field (`BombLinkHost.SetManualHost` stores and uses an address, but nothing in the headset lets you type one yet; the automatic search has found the laptop on every network so far), and trying the menu in the headset.

**P2 notes (11 Dec 2026)**
- **Bridge relay done** (`bridge/BombooBridge/Relay/`): 50 unit tests pass, including the whole bridge over TCP with the virtual board (lost lines, lost ACKs, give-up after 3 tries, unplug/replug, silent board, too-long lines).
- **On the real board** (S3 firmware still on it): found by scanning all 3 COM ports in under a second; 201 lines from a test Quest client delivered in order, 0 resends, ACK round trip 4.1 ms.
- **With the real Quest**: the spike app found the bridge by broadcast and stayed connected; its 1,000-ping test through the new bridge gave median 4.0 ms, p99 21.6 ms, 0 lost.
- **Link drops on the Quest, fixed:** a socket read timeout on Android throws "would block", which looked like a lost link (reconnect every 1–2 s). `BridgeClient` now polls the socket instead.
- **Museum greybox on the Quest** (`P2_Museum` scene, now the APK's start scene): the room loads, the 4 wings are placed on 4 different walls and the Main Hall on free floor; the passthrough is dimmed and desaturated for the night look.
- **Whole run driven from the bridge console** (`skip`, `time`, `pause`, `resume`, `restart`): LOBBY → INTRO → 5 exhibits with FRAME / PAW / FOSSIL / PYRAMID / BOMB on the LCD → DEFUSED → RESULTS, and a timeout gives EXPLODED; each run adds rows to `runs.csv`. The P3 "done when" is met except the LCD icons themselves, which need firmware v2.
- **Pause and checkpoint on the Quest:** stopping the bridge mid-run pauses with `LaptopLost` and the LCD timer stops; starting it again resumes once, and the console gets its mode, icon and timer back. Killing the app mid-run and starting it again offers the saved run, with the time left at most 5 s old.
- **Still needs a person in the headset:** walking into each wing, the main menu (START, READY, RESUME, QUIT), and how the layout looks in the room.

✅ **Done when:** in the APK, the greybox museum places itself in two different real rooms, the Explorer can walk to and reach every exhibit, and see the bridge and Arduino status; pulling the USB or toggling Wi-Fi pauses and resumes cleanly.

## P3 — Core logic + firmware v2 framework (≈ 5–6 days)

(GAMEPLAY_PLAN §1–3, §5–7)
- [x] `GameManager` + `RunLogic` with every run state, the timer (sync to the Arduino every 5 s and on time changes), penalties, difficulty, `SeededRandom`. 15 EditMode tests.
- [x] `ExhibitBase`, sequential waking and wing-entry detection, with `PlaceholderExhibit`; `DisplayCase` (locked dark glass → a beam from the set-piece → the brass lid swings open and the case glows; the finale's plaque shows once it is open); `FeedbackService` (GAMEPLAY_PLAN §6 on the Quest side: short synthesised sounds at a low volume, controller pulses, the "-15 s" and "1:00 LEFT" pop-ups; the console side stays with PEN/END and the exhibits' lines, buzzer muted). Pictures: `ShowcaseCapture` (Unity, `docs/screenshots/`) and `tools/lcd-preview/draw_lcd.py` (the LCD screens).
- [x] Lobby (Defuser button + Explorer START), intro, DEFUSED / EXPLODED / RESULTS flows (greybox versions).
- [~] **Firmware v2 framework** (`firmware/BombooBomb/`, 12.5 KB flash, 781 B RAM): link with `#seq`/ACK and the duplicate filter, buttons (2 now, 4 with `BTN_COUNT 4`), dial (smoothing, bands with hysteresis), LCD (direct Wire, shadow buffer, a few characters per loop), timer, watchdog (`LINK LOST`), screens for CONNECTING, LOBBY, NAV, PAUSE, END and the penalty flash; the exhibit modes show their title until P4. The buzzer is muted (`BUZ_ENABLED 0`); `Strip` waits for the strip.
- [~] **5 NAV icons + 4 mini emblems** drawn as pixel art in `tools/lcd-icons/make_icons.py` (writes `Icons.h`); still to check by eye on the real LCD.
- [x] `firmware/conformance.txt` (13 checks in P3; 18 with the five exhibits) and `BombooBridge --conformance`: **the real board and the virtual board both pass** (the virtual one also in a unit test); the virtual board draws the same screens as the firmware.

✅ **Done when:** a run goes LOBBY → INTRO → 5 placeholder exhibits ("press ▶ to solve") → DEFUSED, with the right NAV icon on the LCD each time, and a timeout gives EXPLODED.

**P3 notes (11 Dec 2026)**
- **Firmware v2 on the real board** (uploaded with the Arduino IDE's `arduino-cli`): `HELLO,BOMBOO,2,LCD:RGB,POT:1,BTN:2,RAM:1225`, conformance passed first time, and the Quest's "firmware isn't v2" warning is gone.
- **A run with the Quest, the bridge and the real board**, read back with the bridge's `lcd` command: lobby screen, icon + `NEXT WING:` + the countdown, `time -30` shown at once, `PAUSED` with the timer frozen, then `*** DEFUSED ***` with the time left. Several operator skips in one frame reach the board as one state change.
- **Still to check by eye:** how the 5 icons look on the real LCD (the gaps between cells change some shapes).

## P4 — Exhibits (≈ 14–18 days)

For each exhibit: logic class + `ISolver` + EditMode tests → Unity greybox set-piece → firmware mode handler → conformance lines → sandbox test with `FakeBridge` → test with the real board → test in a full run.

| # | Exhibit | Est. | Notes (GAMEPLAY_PLAN §4) |
|---|---|---|---|
| 4.1 | **The Safe** | 2–3 | Knob bands + hysteresis on the Arduino, live VR dial, lock lamp |
| 4.2 | **The Glass Wall** | 3–4 | Pulse judged on the Arduino; throwing tuned from S4; gap timer and reset. **Strip spike S6 here** if it has arrived; otherwise the LCD bar fallback |
| 4.3 | **The Alternating Sequence** | 3 | Turn state machine on the Quest; backlight colour flashes; out-of-turn detection; the 2-button fallback |
| 4.4 | **The Trials of Maat** | 3–4 | Question bank asset (≥ 25 questions, written by you); tiles, fall, respawn |
| 4.5 | **Four-Key Cable Defusal** | 3–4 | Code entry, port clues with emblems, cable eject, snap sockets, the win sequence |

✅ **Done when:** a complete greybox run is playable start to finish on the Quest with the real board, with every exhibit's tests green.

**Status (11 Dec 2026):**
- [~] **4.1 The Safe.** Done: `SafeLogic` (seeded, no digit twice in a row) with tests over 10,000 seeds; the protocol messages; firmware `ModeSafe.h` (10 knob bands with ±12 hysteresis, `DIAL` on change, `SAFE,TRY` with a 400 ms lockout, the §4.1 screen); the same in the virtual board and in the Editor's fake bridge (`SafeConsole`); 9 conformance lines (14/14 checks pass on the virtual board); the greybox set-piece in wing 1 (a painting that swings open on touch, the safe door with the live dial, the green lock lamp, 4 code lights). A full Safe on the Quest through the bridge's virtual board: a wrong digit cost 15 s, 0-6-2-7 opened the door and the run moved on to wing 2. On the real board (new firmware flashed): the conformance passes 14/14, and in a run the board answers SAFE,START with the knob's digit and shows the safe screen. Still to do by hand: turning the real knob and pressing ▶ through a whole combination, and the painting and the dial in the headset.
- [~] **4.2 The Glass Wall.** Done: `GlassWallLogic` (the seeded zone, 2 spheres at most, the 2-minute gap that narrows over its last 20 s, closes, and reopens 5 s later with the hits reset; the sweep speeds up after each button hit) with tests over 10,000 seeds; firmware `ModePulse.h` with the LCD-bar fallback (no strip yet), judged on the board with a 400 ms lockout and a green or red backlight flash; the same in the virtual board and the fake bridge (`PulseConsole`); conformance 15/15 on the real board and the virtual one; the greybox set-piece in wing 2 (glass with a gap whose side panels slide in, the red button, 3 hit lights, a dispenser with 2 cups by a throw line, 4 throwable spheres). On the Quest with the virtual board: timed presses put spheres on the dispenser (a third waits for a free cup), and the gap closed after 2 minutes and reopened 5 s later with the hits back to 0. On the real board the bar and the gap's countdown show on the LCD. Still to do by hand: throwing (spike S4's tuning), the real buttons' timing, and the strip version (spike S6) when the strip arrives.
- [~] **4.3 The Alternating Sequence.** Done: `SequenceLogic` (lengths 3/4/5, turn order, out-of-turn and wrong steps back to memorising, Hard makes new sequences) with tests over 10,000 seeds per difficulty; firmware `ModeSeq.h` (colour names and the backlight cycling them, arrow glyphs, the knob picker for 2 buttons, `DIR` in every turn, 400 ms lockout); the same in the virtual board (4 buttons) and the fake bridge (`SeqConsole`, 2 or 4 buttons); conformance 16/16 on the real board and the virtual one; the greybox monolith in wing 3 (numbered carvings, progress lights, the turn lamp, the eye stone, 4 colour stones). A whole sequence on the Quest through the virtual board, with one out-of-turn press (−15 s, back to memorising) and then all 8 steps; on the real board the memorise and turn screens show, with the knob's pick in [ ]. Still to do by hand: poking the stones and the eye in the headset, and the knob picker with the real ▶.
- [~] **4.4 The Trials of Maat.** Done:
  - **Logic:** `MaatLogic` (5 rows, the right option's side holds, a new question after a fall, crossed rows stay solid, no repeats in a run), tested over 10,000 seeds.
  - **Questions:** the bank asset with 31 starter questions (`Assets/Bomboo/Data/QuestionBank.asset`), each checked to fit the LCD.
  - **Firmware:** `ModeQuiz.h` (the knob browses the options, ▶ picks one, then `GO LEFT!`/`GO RIGHT!`). The same runs in the virtual board and the fake bridge (`QuizConsole`). Conformance 17/17 on the real board and the virtual one.
  - **Set-piece:** wing 4 is the bridge itself on free floor (the layout places it first; the wall wings and the hall keep clear): a chasm patch, 5 rows of sandstone tiles, the end platform behind railings, a pylon gate with Case 4, and the question tablet over the live row. Steps are judged from the head (0.25 s, above 0.8 m); a fall fades to black and lights the path back.
  - **Tested** on the Quest with the virtual board and with the real board: a pick (`GO LEFT!`), a fall with a new question for the row, then all 5 rows and the far platform, on to the Finale.
  - **Fixed on the way:** after a fall the row's new question wasn't sent.
  - **Still to do by hand:** walking the tiles, falling and walking back in the headset (spike S5's comfort check), and browsing with the real knob and ▶.
  - **In the test room** (7.1 × 3.3 m, 14 furniture) the bridge fits along the long side at the shortest pitch (3.0 m), with 4 of its floor points over furniture or outside the room. The wall wings are more crowded with it there, and the Main Hall too. A bigger or emptier room is needed for a clean layout.
- [~] **4.5 Four-Key Cable Defusal.** Done:
  - **Logic:** `DefusalLogic` (4 seeded 3-digit segments, one per case; a seeded cable → socket mapping; any order; a wrong segment or socket costs −15 s), tested over 10,000 seeds.
  - **Firmware:** `ModeCode.h` (knob + ▶ to enter, ◀ to delete or to recall the clues, the emblem glyphs, `CODE,TRY` after the last digit). The same in the fake bridge (`CodeConsole`) and the virtual board (a copy of it in the bridge). Conformance 18/18 on the real board and the virtual one.
  - **Set-piece:** the Main Hall's finale: 4 coloured sockets I–IV on the bomb, a plaque over each wing's case (its segment, once the wing is solved), and a floating cable plug per case that the Explorer carries to a socket.
  - **Tested** on the Quest through the virtual board: a wrong segment (−15 s), all 4 segments typed with the knob and ▶ in any order with their clues, a recalled clue, a wrong socket (sparks, −15 s), then all 4 cables in → `END,DEFUSED`. On the real board the finale's entry screen shows with the real knob's digit.
  - **Still to do by hand:** typing segments with the real knob and buttons, and grabbing and plugging the cables in the headset.
  - **Changed 12 Dec 2026 (owner's controls):** no code entry. Each case releases its cable when its wing is solved; grabbing a cable shows its emblem → socket on the LCD. The Safe takes two knobs (left = slot, right = digit, ▶ locks it in, any order); the Trials of Maat uses a **3-axis tilt sensor** (MMA7660 on I2C) with **two options per row**, one per tile, and no button. Played on the real console: the Safe opened with both knobs; Maat rows crossed by tilt. Wiring found by measuring: the right knob's signal is on pin A1, the left knob moved to port A3, the tilt sensor moved from port A2 to I2C (HARDWARE §1).
- **Every exhibit now has its real logic and set-piece**, so a whole greybox run can be played on the Quest with the real board (P4's "done when"). Each one still needs the hand checks above.
- The bridge has new operator commands: `enter` counts the Explorer as in the current wing (for testing from the laptop, or when tracking fails), and `poke <target>` acts as if the Explorer poked part of the current exhibit (`poke eye`, `poke R`, …; on the Maat bridge, `poke L`/`poke R` steps on the live row's tile and `poke end` reaches the far platform; in the finale `poke P23` pushes cable 2 into socket III).

## P5 — Greybox playtests → style brief gate (≈ 3–4 days)

- [ ] At least 5 pairs who haven't seen the game. Use the run logs.
- [ ] Tune the defaults in GAMEPLAY_PLAN §8: timer, penalties, sweep speed, sequence length, question difficulty, gap size.
- [ ] Fix navigation problems: can every wing be found from the icon description alone?
- [x] **Style brief gate:** you provide the visual style; then VISUALS_PLAN §1 continues. *(Given: a natural-history museum at night, the "night at the museum" feel, original designs, layered over passthrough. The first art pass follows it.)*

✅ **Done when:** most pairs finish Normal with 1–4 minutes left, and nobody gets lost or motion-sick.

**Session checklist (what's left that needs people).** Everything else in the plan is built and tested without a player; these need someone in the headset. One afternoon with two or three pairs covers them. Before each pair: Bomboo Control open and all three lights green, the Quest's own volume at a comfortable level, difficulty **Normal**.

| # | Try | Look for | Plan item |
|---|---|---|---|
| 1 | Play a whole game, start to finish | Finishes with 1–4 min left on Normal? Where did they stall? (The run log on the Quest has the time per exhibit: `adb pull /sdcard/Android/data/com.bomboo.game/files/logs/runs.csv`) | P5 |
| 2 | The Defuser describes each wing's symbol; the Explorer finds the wing | Any wing they couldn't find from the description alone | P5 |
| 3 | Glass Wall: throw from behind the line through the gap | Does the throw feel fair? Too easy or too hard to land 3 hits in 2 min? | S4 |
| 4 | Maat bridge: step on a wrong tile on purpose, fall, walk back | Comfortable? Did the walk back feel fair? | S5 |
| 5 | Throw a ball at a real wall or table; walk behind real furniture | Does a ball pass through real things? Does real furniture hide the virtual pieces behind it (it should since 12 Dec)? | P2 rig (colliders, occlusion) |
| 6 | Take the headset off mid-game for 10 s, put it back on | Paused at once, the timer stood still, carried on | P7 robustness |
| 7 | Turn the laptop's Wi-Fi off for 10 s mid-game | Paused (`LaptopLost`), reconnected by itself, carried on | P7 robustness |
| 8 | Open the wrist menu (left ☰); pause from it; change difficulty in the lobby | Readable, easy to reach, every button responds | P2 tools |
| 9 | Listen with the headset's own volume at about half | Music and room sounds pleasant, not too loud, nothing grating | P7 audio |
| 10 | The Defuser reads the console's screen through a whole game | Every screen readable; the backlight colours make sense | P3/P6 |

Note anything that went wrong and roughly when; the run log and the bridge log (`%LOCALAPPDATA%\Bomboo\logs`) have the timings.

## P6 — Visual production (≈ 12–20 days, depends on the style)

(VISUALS_PLAN)
- [ ] Style frame (one wing) on the device, meeting the budgets in VISUALS_PLAN §8. *First art pass done (12 Dec 2026): every wing, the bridge, the Main Hall and the wrist menu are detailed, code-made and compact (VISUALS_PLAN §0 "As built"); portal windows into two virtual galleries and the EB Garamond lettering added. The app now runs at 90 Hz, and the budget check on the device (`PerfTour`, VISUALS_PLAN §8) holds 90 fps in every view, with the GPU at most 5.9 ms of 11.1. Still to do: the same check with someone wearing the headset.*
- [ ] Art bible.
- [ ] Main Hall → wings 1–4 → finale pieces → state lighting → VFX → UI → player hands.
- [ ] LCD icons, backlight and strip patterns restyled if the brief needs it.
- [x] Lighting bake, occlusion, LODs. *(12 Dec 2026: **baked**, after the first audit had ruled it out because the museum is fitted to each room. `LightBake` bakes every wing, the Main Hall and each portal gallery as a unit of its own, spread apart for the bake, so its lightmap moves with it. Mode Baked Indirect: the exhibit lamps keep their live direct light (they switch with the game) and the bake adds bounce light, contact shadows and the light strips' glow; the galleries' lamps are fully baked, shadows included. Only parts that never move are baked; the safe door, dial, Maat tiles, case lids and everything carried keep the ambient light. One 1024 px lightmap; the lights-off breaker turns the bake off on the dark exhibits. Shadowmask was tried and dropped: without light probes, which can't follow a museum that moves, unbaked parts lost their lamp light. **LODs** aren't needed at the measured cost (at most 5.9 ms of GPU time out of 11.1). **Occlusion** by real furniture: the furniture boxes from the room scan. Not yet measured on the device with the bake.)*
  - **Real-furniture occlusion (12 Dec 2026):** every furniture volume in the Space Setup layout gets an invisible depth-only box (`RoomOccluders`, shader `Bomboo/Real Occluder`), 2 cm smaller than the scan, so a desk or sofa hides the virtual pieces behind it while passthrough shows through. Walls, floor and ceiling get none (the portal galleries and the Maat's pit must stay visible). Not covered: people and hands (that needs Meta's Depth API on every material). *Still to check in the headset.*

✅ **Done when:** the whole museum is final-art and holds 90 Hz on the device.

## P7 — Audio, polish, performance (≈ 4–6 days)

- [ ] Music states, ambience, every feedback sound, intro voice line. *Music (lobby, exploring, last minute, defused, exploded), a room sound per wing, the main menu's sounds (click, back, ready chime, the museum's entrance chord) and the lights' breaker clunk, all made in code, played at full level so the headset's own volume sets the loudness (VISUALS_PLAN §10 "As built"). Still to do: the intro's voice line (needs a recording), and listening to it all in the headset.*
- [ ] Performance pass with OVR Metrics Tool; fix any area under 90 Hz. *(`PerfTour` gives a first pass without a player: VISUALS_PLAN §8. Re-run on 13 Dec 2026 with the light bake: every view 90 fps, GPU at most 4.7 ms of 11.1, so nothing to fix. Then raised to the panel's full resolution (render scale 1.25, 2100 × 2200 per eye): still 90 fps everywhere, GPU at most 7.1 ms. Still to do: the same check with someone wearing the headset and walking.)*
- [ ] Robustness: 1-hour soak with the strip, Wi-Fi drop, USB unplug, headset off/on, app restart → resume. *Scripted soak run on 12 Dec 2026 (`tools/robustness/soak.sh`, 60 min on the Quest against the virtual console): 184 cycles, 62 console unplugs, 61 laptop losses (bridge killed for 12 s) and 61 app kills with resume; **468 checks passed, 0 failed**, no exceptions, 90 fps outside the moments below. Each break paused the run, froze the timer (within 1 s) and recovered on its own; after a kill the lobby offered the saved run and `resume` carried on at the same puzzle and time. Found and fixed: a 0.25 s hitch (22 dropped frames) at every defuse or explosion — `DateTime.Now` loading the time zone database for the run log; the run log is now formatted and written on a worker thread, and the feedback sounds are made at start-up (the defuse now takes 0–1 ms on the Quest); operator `resume` now also resumes a saved run from the lobby, and Bomboo Control offers it. Still to do with people: the headset taken off and put back, and a real Wi-Fi drop rather than the bridge quitting. The LED Bar (driven since 12 Dec) wasn't animating during the soak; the board's conformance passes with it running.*
- [ ] **Puzzle and presence rework** (owner's requests, 13 Dec 2026; built and tested in the editor, not yet played in the headset):
  - Keys and locks: one golden key replaces the coins; steel roller shutters (with the LCD's own icon in pixels) lock each wall wing, steel hatches the Maat bridge, a glass cover the bomb. Every keyhole glows while the key is out; the right one opens the wing with a lights-on sound, a wrong one costs −15 s. The light pool follows the opened exhibit and the waiting key.
  - Start: once both are ready, the Explorer stands in a start circle near the room's centre, facing the Main Hall.
  - Safe: 4–6 paintings round the room at seeded places, a buzzer radar (`SAFE,NEAR`), grab a painting to look behind it, a steel digital safe with no buttons, an alarm (`SAFE,ALARM`, −15 s) on touch, the key inside.
  - Glass Wall: a moving twig nest on top of the case (6/4/2.8 s per sweep), a tube for 3 balls, the key knocked into a tray; misses vanish.
  - Sequence: turn signs on both sides, out-of-turn input ignored, only the difficulty's number of carvings.
  - Maat: starts on the start platform, no tile marker in VR, a fall restarts from row 1 with new questions (121 in the bank), finishes at row 5.
  - Finale: four wall cable boxes at seeded places, Verlet-simulated plain black cables, clues on the LCD only.
  - Hands: controller-driven hand models with physics colliders, a blinking outline on grabbables in reach, a floating controller with its grip lit. Main menu: raised brass keys that press in when poked.
  - Follow-up fixes (13 Dec 2026, after the first try in the headset): the Safe's wing has no shutter and opens at the start (the first key is in the safe); that's also why the radar had stayed silent (the Safe never started). The operator's jump, solve and skip now open the next wing by themselves, so the puzzle can be played at once. The start circle is picked first, as the clear floor nearest the room's middle, with the bomb ahead of it. Skin-toned hands; a 4 cm controller hint. The main menu shows who's ready with icons and one short line; the wrist menu's technical details are only on its debug page.
  - Second round (13 Dec 2026): the keys never came out (the key was saved switched off, so it never registered with the run: fixed). The safe shows the right digit in green with a green lamp and a tick; its touch zone reaches into the safe (solid hands stop at the door, the tracked hand goes on). No empty "?" frame; the paintings vary in shape, with mounts, slips and carved corners, glowing canvases and their own light pools (up to 10 pools). Cable boxes are hollow: the plug rests inside, the cable reels out and in, collides with the room and museum, and a plug let go glides home. A results panel (stats, MAIN MENU) ends the game. The Safe then lost its alcove altogether (only its paintings remain); its hint moved to the LCD as `BEHIND ART?`. Third round (13 Dec 2026): tilting left now shows the left answer (the firmware reverses the option order under the tilt); the Maat is shut in a steel box (two sliding halves, its icon on the front; the gate and railings appear as it opens); paintings and cable boxes keep clear of the shutters and the bridge; the key lies flat on surfaces (the Maat's on an altar past the last row), drops with gravity, sits in the hand pointing forward, and is turned in the lock by the Explorer's wrist with a clockwise arrow; the cables drop to the floor and lie against the bomb, its pedestal and the ball stand (new colliders); the Sequence shows only as many progress jewels as the difficulty's steps. Fourth round (13 Dec 2026): the hand stays on the real hand while holding the key (no hand alignment on the key's grab); the Glass Wall's chute key lands flat where the real key then lies, and a placed key settles onto the solid surface under it (new colliders on the safe shelf, the tray, the case cushion and the Maat altar); the scanned room is solid (the room-darkness effect mesh has colliders), so a dropped or rejected key lands on the floor or a table and is never lost (if it ever falls through, it's put back on the floor where it fell); the wrong-lock rejection runs on the key; the safe door swings out of the wall; with no fully clear start spot the bomb still never goes on the bridge (only furniture may come closer) and the hall rug shrinks to stay off it; cables collide along their whole length inside the rope solve (48 points), the lectern is solid, and a plugged plug is held in its socket every frame. A missed Glass Wall ball now breaks: 9 pooled marble chunks with physics scatter where it lands, lie on the floor 5 s and shrink away, with a new synthesised crack sound (poke `MISS` tests it).
  - Occlusion: every museum material (`Bomboo/Lit`, URP Lit + Meta's environment depth) is now hidden behind real people, moving objects and furniture, soft-edged, the Explorer's hands excluded; the room-layout furniture boxes still occlude too. Measured on the Quest: 90 fps in every view, GPU at most 9.3 ms of 11.1.
- [ ] Second round of playtests (≥ 5 new pairs) with final visuals.
- [x] **Bomboo Control**, the operator's Windows app (`bridge/BombooControl`, WPF, .NET 8). It runs the bridge in-process, so opening it is the whole laptop setup. Status lights for the bomb console (port, firmware, missing LCD or knob), the Quest (address, battery, refresh rate, ping, room scan) and the game, with a one-line "what to do next" banner. Play tab: progress through the five puzzles, timer, mistakes, difficulty, pause, ±1 min, back to the lobby, and a mirror of the LCD. Puzzles tab: jump straight to any puzzle, solve or skip it, act for the Explorer, and an on-screen bomb console. Bomb console tab: the HELLO details, `Config.h`, the conformance check and firmware upload through the Arduino IDE's `arduino-cli`. Log tab.
  - The Quest reports where the game is to the bridge: `STATE,<phase>,<exhibit>,<id>,<state>,<secs>,<difficulty>,<pause>,<errors>,<seed>,<saved>` (saved: the exhibit of an interrupted run that can be resumed, or 0) each second and `INFO,APP|ROOM|BATTERY|HZ|RTT,<text>` every 5 s (`Runtime/UI/BridgeStatus.cs`). The bridge keeps these (they never reach the board) and they may be up to 255 characters.
  - New operator commands: `OP,GOTO,<1-5>` (a fresh run straight at that exhibit, the earlier ones counted as skipped), `OP,DIFF,EASY|NORMAL|HARD` (between runs) and `OP,SOLVE`; and `poke hit` for the glass wall. The console bridge has them as `goto`, `diff` and `solve`.

✅ **Done when:** no blocker bugs, and every pause cause recovers.

## P8 — Release (≈ 1–2 days)

- [ ] Signed APK + Bomboo Control (published as one folder with the firmware) + `BombooBridge.exe`, attached to a GitHub release `v1.0`. *Prepared 12 Dec 2026, rebuilt 13 Dec 2026 with everything since (the controls, menu, lights off, calibration and the light bake): `tools/release/make_release.sh 1.0.0` makes `dist/Bomboo-1.0.0.zip` (184 MB): the release APK (version 1.0.0, code 10000), Bomboo Control and the console bridge as self-contained exes (no .NET on the laptop), the firmware and its conformance script, `Bomboo guide.pdf` (the README rendered with its pictures) and the font licence. Checked from a fresh folder: the APK installs and runs on the Quest as 1.0.0, the bridge reports 1.0.0 and lists the ports, Bomboo Control finds the firmware and `arduino-cli`. Signed with Unity's debug key (enough to sideload); `BOMBOO_KEYSTORE` and friends sign with your own key. Found and fixed on the way: a second Bomboo Control crashed silently on the locked log file; now one copy per laptop (a second brings the first to the front) and the log falls back to `bridge-<date>-2.log`. The release copy from a fresh unzip, alone on the laptop, connected to the board and the Quest (app 1.0.0, 90 Hz, lobby ready). Still to do: your own signing key if wanted, and publishing the GitHub release.*
- [x] SETUP_GUIDE updated for the release zip and Bomboo Control; PDF rebuilt.

✅ **Done when:** someone else sets up and plays using only the setup guide.

---

## v1.0 Definition of Done

- [ ] Quest 3 standalone app; the Arduino on the laptop via the bridge, over Wi-Fi.
- [ ] All 5 exhibits from the GDD, in order, with the navigation loop and the display cases.
- [ ] Timer, penalties, DEFUSED / EXPLODED / RESULTS, difficulty levels.
- [ ] Pause and resume for every cause; checkpoint resume after a crash.
- [ ] Passthrough MR throughout: the museum places itself in any scanned room from 3 × 3 m of floor, every exhibit in reach, safe falls, no Guardian.
- [ ] Final visuals in the agreed style, at 90 Hz.
- [x] The hardware complete (4 buttons, LED strip), or the fallbacks documented. *(12 Dec 2026: 2 buttons (the documented 2-button fallback) and a Grove LED Bar for the timing bar and time gauge; HARDWARE §1–2.)*
- [ ] Setup guide, APK, bridge and firmware released.
