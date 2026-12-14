# Bomboo — Technical documentation

How the code is organised, how the three programs talk to each other, and where to change things. For how to set up and play, see the [README](../README.md). For the design behind each rule, see [GAMEPLAY_PLAN](GAMEPLAY_PLAN.md) (mechanics, protocol), [STRUCTURE_PLAN](STRUCTURE_PLAN.md) (architecture decisions), [VISUALS_PLAN](VISUALS_PLAN.md) (art and performance budgets) and [HARDWARE](HARDWARE.md) (the console's parts).

---

## Contents

1. [The system](#1-the-system)
2. [Repository map](#2-repository-map)
3. [The Quest app (Unity)](#3-the-quest-app-unity)
4. [The link and the protocol](#4-the-link-and-the-protocol)
5. [The laptop: BombooBridge and Bomboo Control](#5-the-laptop-bombooBridge-and-bomboo-control)
6. [The bomb console firmware](#6-the-bomb-console-firmware)
7. [Things that must stay in step](#7-things-that-must-stay-in-step)
8. [Building, testing and tools](#8-building-testing-and-tools)
9. [Recipes: common changes](#9-recipes-common-changes)
10. [Known limits](#10-known-limits)

---

## 1. The system

```
┌──────────── Quest 3 (Android, Unity 6.3) ────────────┐        ┌──────── Windows laptop ────────┐        ┌──── Arduino Uno ────┐
│ GameManager ─ RunLogic (rules, timer, checkpoints)   │        │ Bomboo Control (WPF)           │        │ BombooBomb firmware │
│   │                                                  │  TCP   │   └ BridgeService              │ serial │  mode handlers      │
│   ├ Exhibits (Safe, GlassWall, Sequence, Maat, Final)│ 7777   │       └ BridgeHost             │ 115200 │  LCD, knobs, tilt,  │
│   ├ MuseumLayout (fits the museum to the room)       │◄──────►│          ├ QuestServer          │◄──────►│  buttons, LED Bar,  │
│   └ BombLink ─ BridgeClient (threads, reconnect)     │  UDP   │          ├ DiscoveryResponder   │  USB   │  LEDs, buzzer       │
│                                                      │ 7778   │          ├ LinkRelay ─ board    │        │                     │
│ MR Utility Kit room layout, passthrough, live depth  │        │          └ BridgeLog            │        │                     │
└──────────────────────────────────────────────────────┘        └────────────────────────────────┘        └─────────────────────┘
```

**Who owns what.**

- **The Quest is the authority.** It holds the run: the phase, the timer, every rule, the random seed, the checkpoint. It decides what the console shows by sending it modes and data.
- **The Arduino judges what needs exact timing** (the Glass Wall's timed press) and does all the knob/tilt filtering. It reports decisions (`PULSE,HIT`, `SAFE,TRY,2,7`), never raw readings during play.
- **The laptop only relays.** It adds delivery guarantees towards the board, answers heartbeats, logs everything, and lets the operator send commands, which the Quest then accepts or ignores. Nothing about the game's state lives on the laptop.

This split means Wi-Fi latency never affects play (timing is on the board), and the laptop can be restarted mid-game (the Quest pauses and resumes).

---

## 2. Repository map

```
unity/Bomboo/Assets/Bomboo/
  Runtime/
    Core/        Bomboo.Core assembly: run rules, exhibit logic, sound synthesis, feedback   (no scene objects needed)
    Net/         Bomboo.Net assembly: protocol, BombLink, BridgeClient, console mirrors       (no Unity scene deps)
    Exhibits/    one MonoBehaviour per exhibit, connecting its logic class to the scene
    Museum/      placement in the room, keys and locks, lights-off, audio, cables, shutters
    Player/      room queries, hands, poking, grab hints, furniture warnings, fades
    UI/          main menu, hand menu, the STATE line for Bomboo Control
    Spikes/      the P0/P1 technical spikes (not in the game scene)
  Editor/        the scene builder, procedural art, light bake, project setup, builds, screenshots
    Art/         MeshKit (meshes), TextureKit (textures), Look (materials), Galleries (portal windows)
    Link/        FakeBridge + Fake Bomb Console window: play in the Editor without hardware
  Shaders/       BombooLit (the museum's lit shader, with depth occlusion)
  Resources/     shaders loaded at run time: room darkness, real-object occluder, grab glow
  Tests/EditMode NUnit tests of the logic and the link
bridge/
  BombooBridge/  the relay (console program; also a library for Bomboo Control)
  BombooBridge.Tests/
  BombooControl/ the operator's WPF app
firmware/
  BombooBomb/    the game firmware (one .ino and a header per subsystem)
  conformance.txt  the scripted check every board, real or virtual, must pass
  probe/ tests/ spikes/   hardware probes and early experiments
tools/           docs-pdf, lcd-icons, lcd-preview, release, robustness
docs/            plans, hardware, setup guide, screenshots, this file
```

About 21,000 lines of C#, C++ and shader code in total.

---

## 3. The Quest app (Unity)

### 3.1 Platform

Unity 6000.3.29f1, URP 17, Android (ARM64, Vulkan). OpenXR 1.18 with the Meta features, Meta XR SDK 210 (Core and Interaction), **MR Utility Kit** for the room layout, and **Unity OpenXR: Meta 2.7** (with AR Foundation) for the environment depth API. `Editor/ProjectSetup.cs` sets all of this from code and is safe to re-run. The app renders at the Quest 3 panel's full resolution (about 2100 × 2200 per eye, render scale 1.0, 4× MSAA) and asks for 90 Hz (`Museum/DisplayRate.cs`).

### 3.2 Assemblies

| Assembly | Folder | References | Why separate |
|---|---|---|---|
| `Bomboo.Net` | `Runtime/Net` | nothing | Protocol and link code, testable without a scene; shared shape with the bridge's C# |
| `Bomboo.Core` | `Runtime/Core` | Bomboo.Net, TextMeshPro | Rules and logic classes; all EditMode tests target it |
| `Assembly-CSharp` | `Runtime/Exhibits, Museum, Player, UI` | everything, plus Meta SDKs | Scene behaviour |
| `Assembly-CSharp-Editor` | `Editor` | everything | Builders and tools |
| `Bomboo.Tests.EditMode` | `Tests/EditMode` | Core, Net | 82 tests |

### 3.3 The scene is built in code

There is one game scene, `Scenes/P2_Museum.unity`, and **nobody edits it by hand**. `Editor/MuseumSceneBuilder.cs` (menu **Bomboo → Setup → Create P2 Museum Scene**) creates it from scratch every time: the camera rig, passthrough, the managers, every wing and set-piece (`Editor/MuseumPieces.cs`), the portal galleries (`Editor/Art/Galleries.cs`), and then bakes the light (`Editor/LightBake.cs`). Meshes and textures are generated by `MeshKit` and `TextureKit` and saved as assets; `Look.cs` holds the palette and materials.

So a change to how something **looks or is wired** goes in the builder, followed by a rebuild of the scene; a change to how it **behaves** goes in its runtime component. The builder wires components to each other through serialized fields, which is why most runtime classes have public fields and no `Find` calls.

### 3.4 Start-up and a run

```
App start ─► MainMenu (title: START / QUIT)
              │ START
              ▼
            searching: BombLink.State == Ready?  (laptop via BridgeClient, console via BRIDGE,ARDUINO,UP)
              │
              ▼
            getting ready: Explorer pokes READY, Defuser presses a console button
              │ both ready
              ▼
            StartSpot glows on free floor ─► Explorer stands in it
              │
              ▼
RunLogic: Intro ─► MuseumReveal shows the museum ─► LightsOut ─► Exhibit 1 … 5 ─► Defused / Exploded ─► Results ─► MainMenu
```

- `Museum/MuseumLayout.cs` places the museum **as soon as MRUK loads the room**, before the menu, so the start spot can be shown; `MuseumReveal` keeps it hidden until the run starts.
- Going back to the main menu ends the run completely: every exhibit's `OnReset`, cables home, keys back, paintings re-hung on the next run.

### 3.5 Run rules: `GameManager` and `RunLogic`

`Core/RunLogic.cs` is a plain C# class with the whole run as a state machine: `RunPhase { Connecting, Lobby, Intro, Exhibit, Defused, Exploded, Results }`, the five `ExhibitId`s in order, the timer (25/20/15 min by difficulty), penalties, pause reasons as flags (`PauseReason`: link lost, console lost, headset off, operator, Explorer menu…), and per-exhibit stats. It never touches Unity objects, so `RunLogicTests` drive it directly with fake time.

`Core/GameManager.cs` is the MonoBehaviour around it. Every frame it feeds `RunLogic` the time, the link state, the headset's presence and the console's buttons, and turns `RunLogic`'s events into:
- `BombLink` messages (mode changes, timer sync every second, penalties),
- exhibit wake-ups (`ExhibitBase.Wake`), wing lighting, the next key,
- a **checkpoint**: a `RunSnapshot` saved as JSON in `PlayerPrefs` (`Bomboo.Checkpoint`) at every exhibit change, so a crashed app can resume at the same exhibit and time (`OP,RESUME` from Bomboo Control).

Operator commands (`OP,…` from the bridge) arrive here too: skip, solve, goto (optionally `KEY`: wing left locked with its key waiting), time ±, pause/resume, restart, difficulty, and `POKE` to act for the Explorer in tests.

### 3.6 Exhibits

Each exhibit is two classes:

| Exhibit | Logic (Core, unit-tested) | Scene behaviour (Exhibits/) | Console mode |
|---|---|---|---|
| 1 The Safe | `SafeLogic` | `SafeExhibit`, `Museum/SafePainting` | `SAFE` |
| 2 The Glass Wall | `GlassWallLogic` | `GlassWallExhibit`, `BallShards` | `PULSE` |
| 3 The Alternating Sequence | `SequenceLogic` | `SequenceExhibit` | `SEQ` |
| 4 The Trials of Maat | `MaatLogic`, `QuestionBank` | `MaatExhibit` | `QUIZ` |
| 5 The Cable Defusal | `DefusalLogic`, `SocketRiddles` | `FinaleExhibit`, `Museum/HangingCable` | `CODE` |

All scene exhibits derive from `Core/ExhibitBase.cs`, with the states `Dormant → Awake → Engaged → Done`:
- **Awake**: the run reached it; its wing glows and waits for its key.
- **Engaged**: the key opened it (or `OP,GOTO` skipped the lock); `OnEngage` sends its console mode and starts play.
- **Done**: `Finish()` reports to `GameManager`, which shows the next key.

Overrides: `OnWake`, `OnEngage`, `OnBombMessage(Message)` for console input, `OnReset` for a fresh run, `OnFinished` for skips (so a skipped Safe shows open with its key). Each logic class gets its random content from the run's seed, so a resumed run has the same combination, sequences and questions.

### 3.7 Fitting the museum to the room

`Player/RoomSpace.cs` answers questions about the real room from MRUK's anchors: is this floor point inside the room, clear of furniture (with a margin), away from doors? `Museum/MuseumLayout.cs` (the largest runtime file) uses it to place, in order:

1. **The Maat bridge** on the longest strip of free floor (3.4–4.2 m), with its start platform and lock post.
2. **The Main Hall** (the bomb's pedestal) and the **start spot**, on open floor near the room's middle.
3. **Wall spots**: it walks every wall in 0.1 m steps and records each spot's free floor in front, whether furniture stands in front of it (`Empty`), and how far it is from doors and windows.
4. **The three wall wings** on the best spots, at least 1.8 m apart, falling back to 1.2 m in a crowded room. The Glass Wall and the Sequence may instead go **on furniture** (`Museum/TableMode.cs`): a table, dresser, bed or couch seat 0.3–0.9 m high with a long enough edge and clear floor in front. The Glass Wall also needs its **throw ring** (0.9 m) and a ball stand on clear floor outside it.
5. **Paintings** for the Safe, in tiers (`MuseumLayout.Build`): bare wall (`Empty`), then above low furniture (`Visible`: nothing in front reaching 0.85 m), then salon-hung pairs over in-sight paintings; tall-furniture spots only to reach the playable 3. The **cable boxes** always go on a real wall: beside their wing, else the nearest free wall, then above low furniture, then stacked on another box (0.55 m apart); if that leaves the paintings short, the plan is rebuilt with the boxes in pairs. Then the **portal windows** in what's left. The layout check logs `Layout check: n/6 painting spots, k behind tall furniture` for three seeds.

After placing, it runs a **layout check** of every floor piece (each standing spot, the ball stand, the start spot, the bomb pedestal) against walls, furniture, the bridge and each other, and logs the result plus an ASCII top-down map of the room (`adb logcat -s Unity`, lines starting `[Bomboo] Layout`).

### 3.8 Rendering

- **Passthrough** under everything; `NightMood` dims and desaturates it.
- **`Shaders/BombooLit.shader`**, used by every museum material: URP Lit plus **live depth occlusion** through Meta's `EnvironmentOcclusionURP.hlsl`. The room's walls, floor and ceiling are passed in as a box (`_RoomShell…`), and depth only occludes where the real surface is clearly inside that box. So real chairs, people and the Explorer's body hide the museum, but the room's own walls never hide the wall decorations or the Maat pit.
- **`Player/RoomOccluders.cs`** adds an invisible depth-only box per scanned furniture piece (`Resources/BombooRealOccluder.shader`), which works even where live depth is noisy.
- **Lights off** (`Museum/LightsOut.cs`): the room scan is drawn with `Resources/BombooRoomDarkness.shader`, which darkens passthrough behind it, except in "pools" of light around the exhibit in play, the paintings during the Safe, and the Explorer's feet.
- **Portal windows**: the galleries are on the "Portal Interior" layer, drawn only through a stencil mask (`Art/Shaders/PortalMask.shader`, render feature set up by `Editor/Art/PortalSetup.cs`).
- **Baked light**: each wing, the Main Hall and each gallery is baked as its own unit (spread apart for the bake, then moved back), so the bake survives being placed anywhere in a room. Lamps keep their direct light live, since they switch with the game.

### 3.9 Interaction

- **Meta Interaction SDK** rig with hands and controllers. `Player/Pokers.cs` lists the poke points (fingertips or controller tips); `Museum/PokeButton.cs` and the menus use it.
- **Grabbing**: SDK grabbables on the key, balls, paintings and cable plugs. `Player/GrabHint.cs` makes whatever is in reach blink (`Resources/BombooGrabGlow.shader`) and shows a small controller model with its grip lit.
- **Solid hands**: `Player/HandPresence.cs` follows the palm and fingertips with kinematic spheres, so balls and cables are pushed away, and restrains the visible hand at museum surfaces (glass, boxes).
- **Keys and locks**: `Museum/MuseumKey.cs` (one key in the whole game, held pointing forward, never lost: it falls onto the scanned room and can be picked up) and `Museum/KeySlot.cs` (seat, twist clockwise a quarter turn to open, wrong lock rejects and costs 15 s). `Museum/Shutter.cs` is what a lock opens: roller shutter, floor plates or the bomb's glass cover.
- **Cables**: `Museum/HangingCable.cs` is a Verlet rope pinned at the box and the plug, paid out from a reel, colliding with the room's furniture boxes and the museum's colliders, drawn as a tube rebuilt each frame.
- **Safety**: `Player/FurnitureGuard.cs` outlines real furniture within 0.6 m in amber with a warning plaque; a ring at the Explorer's feet shows where they stand; `Player/ViewFade.cs` fades the view for falls.

### 3.10 Sound

All audio is synthesised at start-up by `Core/AudioSynth.cs` (no audio files): the music states (`MusicState`), five "exploring" stages that get fuller as exhibits are solved, the UI sounds (`UiSound`) and a room ambience per wing. `Museum/MuseumAudio.cs` switches music by run phase and stage and ducks it while paused; `Core/WorldSound.cs` plays one-shots in 3D from a small pool. **Bomboo → Export Sound Previews** writes them as WAVs.

### 3.11 UI

- `UI/MainMenu.cs`: the floating menu, with brass push buttons. Pages: title → searching → getting ready → step into the circle → results.
- `UI/WristMenu.cs`: the ☰ hand menu. It's a pause panel during a game (RESUME / QUIT GAME) and a difficulty picker on the main menu.
- `UI/BridgeStatus.cs`: sends `STATE,…` once a second, which the bridge keeps for Bomboo Control and never forwards to the board.

### 3.12 Working in the Editor without hardware

**Bomboo → Link → Fake Bomb Console** replaces `BridgeClient` with `Editor/Link/FakeBridge.cs`, which behaves like the real bridge with a virtual board. The console's modes are mirrored in C# by `Net/*Console.cs` (one per firmware mode), so the Editor window shows the same LCD text the board would. Arrow keys are the buttons, `[` `]` turn the knob.

---

## 4. The link and the protocol

### 4.1 Transport

1. **Discovery**: the Quest broadcasts `BOMBOO?` on UDP 7778 every second; the bridge answers `BOMBOO!,7777` to the sender. After 5 s the Quest also tries 127.0.0.1 (for `adb reverse` over USB).
2. **TCP 7777**: one connection, line-based. A new connection replaces the old one, so an app restart or Wi-Fi drop just reconnects.
3. **Heartbeats**: the Quest sends `PING,<n>` twice a second and times the `PONG,<n>`. Silence for 2 s counts as link lost, and the run pauses. `BridgeClient` runs on background threads so it keeps going while the headset is off the head.
4. **Bridge ⇄ board**: serial at 115200, opened with **DTR and RTS off** so the Uno doesn't reset (`Serial/ArduinoPort.cs`). The bridge pings the board at 4 Hz. The firmware shows `LINK LOST` if it hears nothing for a while.

### 4.2 Lines

Text lines ending in `\n`, comma-separated fields, under 64 bytes (the Uno's serial buffer). Every Quest→board line gets a sequence prefix `#<seq>,` from the bridge; the board replies `ACK,<seq>` and ignores repeats; the bridge resends up to 3 times, 60 ms apart (`Protocol/ReliableSender.cs`, `Relay/LinkRelay.cs`). A Quest line too long to fit is refused with `BRIDGE,REJECT,TOO_LONG`. Board→Quest lines are not acknowledged.

The full message list is in [GAMEPLAY_PLAN §5](GAMEPLAY_PLAN.md#5-protocol-v2) (common messages) and each exhibit's section in §4. The main groups:

| Group | Examples | Direction |
|---|---|---|
| Link | `HELLO,BOMBOO,2,<caps>`, `PING`/`PONG`, `BRIDGE,ARDUINO,UP`, `ACK,<seq>` | both |
| Run | `MODE,<mode>`, `NAV,<icon>`, `TMR,<ms>`, `TMR,STOP`, `PEN,<s>`, `END,DEFUSED`, `BL,…`, `SND,…` | Q→A |
| Safe | `SAFE,HUNT,<level>`, `SAFE,NEAR`, `SAFE,START`, `DIAL,<d>`, `SLOT,<n>`, `SAFE,TRY,<slot>,<digit>`, `SAFE,ALARM` | both |
| Glass Wall | `PULSE,START,…`, `PULSE,SPEED,…`, `HITS,<n>`, `PULSE,STOP`, `PULSE,HIT`, `PULSE,MISS` | both |
| Sequence | `SEQ,SHOW,<colours>`, `SEQ,HIDE`, `SEQ,TURN,<who>`, `SEQ,ERR`, `SEQ,DONE`, `DIR,<U\|L\|R\|D>` | both |
| Maat | `QOPT,<row>,<i>,<text>,<side>`, `QUIZ,ROW,<n>`, `QUIZ,PICK,<i>`, `QUIZ,FALL`, `QUIZ,TIME,<s>`, `QUIZ,TOUT,<row>` | both |
| Finale | `CODE,START,…`, `CODE,OK,<n>,<hint>,<socket>`, `CODE,CLUE,…`, `CODE,IN,<n>`, `CODE,DROP,<n>` | Q→A |
| Calibration | `CAL?`, `CAL,MIN,<DIGIT\|SLOT\|TILT>`, `CAL,MAX,…`, `CAL,RESET`, `PINS?` | B⇄A |
| Buzzer mute | `MUTE,1` / `MUTE,0` (Bomboo Control's "Mute the buzzer"; `LinkRelay.Muted` re-sends it on every connect) | B→A |
| Operator | `OP,SKIP`, `OP,SOLVE`, `OP,GOTO,<n>[,KEY]`, `OP,TIME,±s`, `OP,PAUSE`, `OP,RESUME`, `OP,RESTART`, `OP,DIFF,<d>`, `OP,ENTER`, `OP,POKE,<target>` | B→Q |
| Status | `STATE,<phase>,<exhibit>,<id>,<state>,<secs>,<difficulty>,…` | Q→B (kept by the bridge) |

On the Quest, `Net/BombLink.cs` is the **only** place that builds or parses these lines. Exhibits call typed methods (`Bomb.ShowNav(NavIcon.Paw)`, `Bomb.QuizTime(120)`) and receive `Message`s in `OnBombMessage`. `Net/BoardCapabilities.cs` reads the HELLO's capability list (`LCD:RGB,POT:1,BTN:2,STRIP:10,BUZ,RAM:<free>`; without a screen it lists what it found on the I2C bus instead), and Bomboo Control warns about anything missing.

---

## 5. The laptop: BombooBridge and Bomboo Control

### 5.1 BombooBridge (`bridge/BombooBridge`, .NET 8)

| File | Role |
|---|---|
| `Relay/BridgeHost.cs` | The whole bridge: starts the TCP server, discovery and relay; answers the Quest's pings |
| `Net/QuestServer.cs`, `Net/DiscoveryResponder.cs` | TCP 7777 and UDP 7778 |
| `Relay/BoardScanner.cs` | Finds the board on any COM port by opening each and waiting for its HELLO |
| `Relay/LinkRelay.cs` | Quest ⇄ board relay with sequencing, ACK and resend, the board heartbeat, `BRIDGE,ARDUINO,UP/DOWN` |
| `Protocol/LineFramer.cs`, `ReliableSender.cs`, `Sequencing.cs` | Line framing and delivery |
| `Relay/VirtualBoard.cs` | A complete fake Arduino in C# (`--virtual`), running the same modes as the firmware |
| `Relay/Conformance.cs` | Runs `firmware/conformance.txt` against the real board or the virtual one |
| `Relay/OperatorCommand.cs`, `OperatorConsole.cs` | Typed operator commands (`skip`, `goto 3 key`, `time +60`, `lcd`, …) |
| `Relay/QuestStatus.cs` | Parses the Quest's `STATE` line for display |
| `Relay/BridgeLog.cs` | Timestamped log of every line and event, one file a day |

`Program.cs` and `Options.cs` make it a console program: `--virtual`, `--port COM11`, `--conformance <file>`, `--logs <dir>`.

### 5.2 Bomboo Control (`bridge/BombooControl`, WPF)

A single window that hosts the bridge (`BridgeService.cs` wraps `BridgeHost`) and shows three status lights (bomb console, Quest headset, game) with a banner saying the one thing to do next. Its tabs:

- **Play**: current puzzle, time, mistakes, difficulty, pause/resume, ±1 minute, back to the lobby, and a live copy of the LCD.
- **Puzzles**: jump to a puzzle, with an optional **Start at the key**; solve/skip; act for the Explorer; the on-screen console.
- **Bomb console**: port, firmware and hardware report, `Config.h` values, upload and conformance check (`FirmwareTools.cs` uses the Arduino IDE's `arduino-cli`).
- **Calibration**: live bars and set-min/set-max for each knob and the tilt sensor, saved in the board's EEPROM.
- **Log**: the live log.

`App.xaml.cs` allows a single instance (a second launch brings the first to the front). Publish it **self-contained with native libraries bundled** (see README §8). Without `IncludeNativeLibrariesForSelfExtract`, WPF fails to start with a missing-DLL error.

---

## 6. The bomb console firmware

`firmware/BombooBomb/` targets an Arduino Uno with a Grove Base Shield. It uses about 85% of flash and 80% of RAM, so strings live in flash (`F("…")`) and buffers are sized to the 16×2 LCD.

| File | Role |
|---|---|
| `BombooBomb.ino` | `setup()`, `loop()`, the serial line parser, sequence/ACK handling, dispatch to the current mode, HELLO and the bridge-only queries (`LCD?`, `CAL?`, `PINS?`) |
| `Config.h` | Pins and feature switches: `BTN_COUNT`, `HAS_STRIP`, `BUZ_ENABLED`, timings |
| `Input.h` | Debounced buttons; `Knob` (median of 5, smoothing, bands with hysteresis, 250 ms settle, ends calibrated into EEPROM); `Tilt` (MMA7660 accelerometer on I2C, the most-tilted axis mapped to 0–1023) |
| `Lcd.h` | The Grove LCD RGB Backlight over I2C (text at 0x3E, backlight at 0x62); re-detected every 2 s if missing |
| `Screen.h` | What every mode shares: the run timer in row 1, columns 11–15; the penalty flash; the backlight colour by time left; `LINK LOST` |
| `Timer.h` | The local countdown, re-synced by `TMR` lines; remembers the run's full length for the buzzer |
| `Buzzer.h` | The safe's alarm, and the clock: 1–3 pips at each minute (by thirds of the run), then every second in the last minute, faster in the last 5 and 2 s |
| `Strip.h` | The Grove LED Bar (10 segments, its own two-wire protocol on D8/D9) |
| `Icons.h` | Custom LCD glyphs: wing icons, arrows, emblems |
| `ModeSafe.h` | Radar meter during the hunt; digit (right knob) and slot (left knob); `SAFE,TRY` on ▶ |
| `ModePulse.h` | The Glass Wall: the bouncing light, the zone, `PULSE,HIT/MISS` judged locally |
| `ModeSeq.h` | The Sequence: colours to memorise, whose turn it is, direction entry with the right knob, the knob hint |
| `ModeQuiz.h` | The Maat: tilt browses the two answers, the trial's countdown, fell / time-up screens |
| `ModeCode.h` | The finale: shows and keeps each cable's riddle |

The loop never blocks: every mode has an `update(now)` called each pass, and the LCD is redrawn only when its text changes.

---

## 7. Things that must stay in step

The console's behaviour is written **four times**, on purpose, so every part can be developed and tested without the board:

| Copy | Used by |
|---|---|
| `firmware/BombooBomb/Mode*.h` | The real board |
| `bridge/BombooBridge/Relay/VirtualBoard.cs` (and `Relay/CodeConsole.cs`) | `--virtual`, Bomboo Control's on-screen console, bridge tests |
| `unity/…/Runtime/Net/*Console.cs` | The Editor's Fake Bomb Console, Unity tests |
| `firmware/conformance.txt` | The check: the real board and the virtual board must both pass it (18 checks) |

**When you change what the LCD shows or what a mode sends, change all four**, then run the conformance check against both boards. The bridge tests (`RelayTests.cs`) also assert some LCD rows.

The protocol's shape is also written in two places: `Runtime/Net/Protocol.cs` (Quest) and the bridge's `OperatorCommand.cs` (for `OP,…`).

---

## 8. Building, testing and tools

| What | How | Result |
|---|---|---|
| Unity tests | Test Runner, or `Unity -batchmode -runTests -testPlatform EditMode` | 82 tests |
| Bridge tests | `dotnet test bridge` | 70 tests |
| Board check | Bomboo Control → Check the bomb console, or `BombooBridge --port COMx --conformance firmware/conformance.txt` | 18 checks |
| Scene | `-executeMethod Bomboo.EditorTools.MuseumSceneBuilder.CreateMuseumScene` (with the GPU, for the bake; `-noBake` to skip) | `Scenes/P2_Museum.unity` |
| APK | `-executeMethod Bomboo.EditorTools.BuildTools.BuildQuestApk` | `Builds/Bomboo-dev.apk` |
| Firmware | `arduino-cli compile --fqbn arduino:avr:uno firmware/BombooBomb`, then `upload -p COMx` | |
| Screenshots | `ShowcaseCapture.Capture`, `CaptureLightsOut`, `CaptureMainMenu`; `python tools/lcd-preview/draw_lcd.py` | `docs/screenshots` |
| Performance | Launch with `--ez bomboo.perf true` (`Museum/PerfTour.cs`) | `perf.txt` on the headset |
| Soak | `tools/robustness/soak.sh 60` | `logs/soak/report.txt` |
| Release | `tools/release/make_release.sh <version>` | `dist/Bomboo-<version>.zip` |
| Plan PDF | `python tools/docs-pdf/build_pdf.py` | `docs/Bomboo_Complete_Plan.pdf` |

Debugging on the headset: `adb logcat -s Unity` shows every `[Bomboo]` line (placement, the layout check and room map, run events, link state). The bridge's log (`%LOCALAPPDATA%\Bomboo\logs`) has every protocol line with timestamps.

---

## 9. Recipes: common changes

**Change a puzzle's rules.** Edit its logic class in `Runtime/Core` and its test in `Tests/EditMode`, then the scene behaviour in `Runtime/Exhibits` if the change shows in the headset.

**Change what the console shows.** Edit the mode in `firmware/BombooBomb/Mode*.h`, then the three mirrors (§7), then `conformance.txt` and the LCD preview list in `tools/lcd-preview/draw_lcd.py`. Upload and run the check.

**Add a protocol message.**
1. Add a typed method or event to `Net/BombLink.cs` (and the constant in `Protocol.cs`).
2. Parse it in `BombooBomb.ino` and handle it in the mode.
3. Add it to `VirtualBoard.cs` and the Unity console mirror.
4. Add an exchange to `conformance.txt` and a row to GAMEPLAY_PLAN §5.

Keep each line under 58 characters, which leaves room for the `#seq,` prefix.

**Change how something looks.** Edit `Editor/MuseumPieces.cs`, `MuseumSceneBuilder.cs` or `Editor/Art/*`, rebuild the scene, and re-render the screenshots.

**Change where things go in the room.** Edit `Museum/MuseumLayout.cs`; check the layout-check lines and the room map in the headset's log, ideally in more than one room.

**Add an operator command.** Add it to `bridge/…/Relay/OperatorCommand.cs` (parse, help text, `OP,…` line), to `OperatorKind` and the parser in `Protocol.cs`, and handle it in `GameManager`. Optionally add a button in Bomboo Control's `MainWindow.xaml`.

---

## 10. Known limits

- **One room at a time.** The museum is placed from the Space Setup scan when the app starts. Moving furniture needs a rescan and an app restart.
- **Small or crowded rooms.** The layout check reports pieces it couldn't place cleanly, and a room under about 3 × 3 m of free floor may not fit the Maat bridge.
- **Live depth** needs light, and is coarse near the room's surfaces: things within about 20 cm of a wall are treated as the wall.
- **The Uno is nearly full** (85% flash, 80% RAM). Big firmware features will need trimming elsewhere, or a larger board.
- **No automated test in the headset.** Placement, occlusion, hands and feel are checked by playing; the logic, the link and the console are covered by tests.
