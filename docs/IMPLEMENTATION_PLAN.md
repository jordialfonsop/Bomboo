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
- **The GDD needs 2 more buttons and an addressable LED strip** (HARDWARE §2). Every exhibit has a fallback until they arrive.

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

- [ ] **Order:** 2 × Grove Button, 1 × Grove WS2813 RGB LED strip (30 LEDs, 1 m). See HARDWARE §2. *(Still to do.)*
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
- **Gotcha 3:** with nobody wearing the headset the Guardian dialog takes focus a couple of seconds after launch. Wear it, or set a stationary boundary, to check the 90 Hz heartbeat.
- **Gotcha 4:** two adb versions on this PC: Android Studio's (34.0.5, on PATH) and Unity's (37.0.1). Each kills the other's server, and a Unity build once hung for 25 min waiting on adb. Use Unity's copy: `C:\Program Files\Unity\Hub\Editor\6000.3.29f1\Editor\Data\PlaybackEngines\AndroidPlayer\SDK\platform-tools\adb.exe` (or put it first on PATH).

✅ **Done when:** an empty APK installs and runs on the Quest, and the bridge project builds.

## P1 — Spikes (≈ 2–3 days)

The details are in STRUCTURE_PLAN §10.

- [ ] **S1** Standalone APK at 90 Hz with the rig and teleport.
- [ ] **S2** Quest ⇄ bridge over **your** Wi-Fi: discovery, latency, reconnect. *If client isolation blocks it, switch to the laptop hotspot or a travel router now.*
- [ ] **S3** Bridge ⇄ Arduino: DTR-off connect, ACK/resend, 10,000 lines, no reset or chirp.
- [ ] **S4** Throwing feel through a 25 cm gap.
- [ ] **S5** Teleport onto tiles, fall and respawn comfort.

🚦 **Gate:** S2 or S3 failing changes the architecture (e.g. a USB-tethered Quest with `adb reverse`), so don't continue until they pass or a fallback is chosen.

## P2 — Structure (≈ 6–8 days)

**Link** (STRUCTURE_PLAN §3–4)
- [ ] `BombooBridge`: port scan by `HELLO`, TCP server, UDP discovery, `#seq` + ACK/resend, heartbeats, logs, operator commands, `--virtual` mode.
- [ ] `BridgeClient`, `Discovery`, `Protocol`, `BombLink` (typed API), `FakeBridge` (Editor).
- [ ] Capability check against the GDD profile, with warnings in the connection panel.
- [ ] Pause and resume for all causes; `Checkpoint` save and "Resume run?".

**Player** (STRUCTURE_PLAN §5)
- [ ] Rig, recenter-on-start-marker, teleport with valid-area layer, snap turn, optional smooth locomotion + vignette, head-in-wall fade, fall-and-respawn.
- [ ] Interaction SDK set up for grab/throw, poke, snap sockets, ray UI.

**Museum greybox** (STRUCTURE_PLAN §7, VISUALS_PLAN §1)
- [ ] Main Hall + 4 wings + the Egypt chasm at final sizes, colour-coded blockouts, teleport anchors, wing trigger volumes, occlusion partitions.
- [ ] `WingController` with dormant / active / done states (placeholder lighting).

**Tools**
- [ ] Wrist menu (settings, connection, debug page), bridge console commands, run log CSV.

✅ **Done when:** in the APK, the Explorer can recenter, teleport through the whole greybox museum, and see the bridge and Arduino status; pulling the USB or toggling Wi-Fi pauses and resumes cleanly.

## P3 — Core logic + firmware v2 framework (≈ 5–6 days)

(GAMEPLAY_PLAN §1–3, §5–7)
- [ ] `GameManager` with every run state, `RunTimer` (sync to the Arduino every 5 s), penalties, difficulty config, `SeededRandom`.
- [ ] `ExhibitBase`, registry, sequential waking, wing-entry detection, `DisplayCase` unlocking, `FeedbackService`.
- [ ] Lobby (Defuser button + Explorer START), intro, DEFUSED / EXPLODED / RESULTS flows (greybox versions).
- [ ] **Firmware v2 framework:** `Link` (ACK), `Buttons` (4, or 2 with fallback), `Dial`, `Lcd` (direct Wire), `Timer`, `Watchdog`, `Buzzer`, `Strip` (compiled out until the strip arrives), mode handlers `Lobby`, `Nav`, `Pause`, `End`.
- [ ] **5 NAV icons + 4 mini emblems** designed and tested on the real LCD (VISUALS_PLAN §9.1).
- [ ] `conformance.txt` for the common messages; passes on the bridge's virtual Arduino and the real board.

✅ **Done when:** a run goes LOBBY → INTRO → 5 placeholder exhibits ("press ▶ to solve") → DEFUSED, with the right NAV icon on the LCD each time, and a timeout gives EXPLODED.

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

## P5 — Greybox playtests → style brief gate (≈ 3–4 days)

- [ ] At least 5 pairs who haven't seen the game. Use the run logs.
- [ ] Tune the defaults in GAMEPLAY_PLAN §8: timer, penalties, sweep speed, sequence length, question difficulty, gap size.
- [ ] Fix navigation problems: can every wing be found from the icon description alone?
- [ ] **Style brief gate:** you provide the visual style; then VISUALS_PLAN §1 continues.

✅ **Done when:** most pairs finish Normal with 1–4 minutes left, and nobody gets lost or motion-sick.

## P6 — Visual production (≈ 12–20 days, depends on the style)

(VISUALS_PLAN)
- [ ] Style frame (one wing) on the device, meeting the budgets in VISUALS_PLAN §8.
- [ ] Art bible.
- [ ] Main Hall → wings 1–4 → finale pieces → state lighting → VFX → UI → player hands.
- [ ] LCD icons, backlight and strip patterns restyled if the brief needs it.
- [ ] Lighting bake, occlusion, LODs.

✅ **Done when:** the whole museum is final-art and holds 90 Hz on the device.

## P7 — Audio, polish, performance (≈ 4–6 days)

- [ ] Music states, ambience, every feedback sound, intro voice line.
- [ ] Performance pass with OVR Metrics Tool; fix any area under 90 Hz.
- [ ] Robustness: 1-hour soak with the strip, Wi-Fi drop, USB unplug, headset off/on, app restart → resume.
- [ ] Second round of playtests (≥ 5 new pairs) with final visuals.

✅ **Done when:** no blocker bugs, and every pause cause recovers.

## P8 — Release (≈ 1–2 days)

- [ ] Signed APK + `BombooBridge.exe` + firmware, attached to a GitHub release `v1.0`.
- [ ] SETUP_GUIDE updated; PDF rebuilt (`python tools/docs-pdf/build_pdf.py`).

✅ **Done when:** someone else sets up and plays using only the setup guide.

---

## v1.0 Definition of Done

- [ ] Quest 3 standalone app; the Arduino on the laptop via the bridge, over Wi-Fi.
- [ ] All 5 exhibits from the GDD, in order, with the navigation loop and the display cases.
- [ ] Timer, penalties, DEFUSED / EXPLODED / RESULTS, difficulty levels.
- [ ] Pause and resume for every cause; checkpoint resume after a crash.
- [ ] Comfortable locomotion: teleport, snap turn, safe falls.
- [ ] Final visuals in the agreed style, at 90 Hz.
- [ ] The hardware complete (4 buttons, LED strip), or the fallbacks documented.
- [ ] Setup guide, APK, bridge and firmware released.
