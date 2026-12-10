# Bomboo — Part 1: Structural Plan

Everything the game needs **before** any exhibit can work: the platform and build, the link between the headset and the Arduino, tracking, locomotion, the physical room and the virtual museum layout, scene flow, pause and recovery, and the tools to develop and run it.

**Design source:** `docs/Game Design Document_Bomboo.pdf` (the GDD). Part 2 (GAMEPLAY_PLAN) covers the mechanics, Part 3 (VISUALS_PLAN) the visuals, and the IMPLEMENTATION_PLAN puts all three on one timeline.

---

## 1. Architecture

```
 ┌──────────────── Quest 3 (standalone APK) ────────────────┐
 │ Unity 6 - URP - OpenXR + Meta XR SDK                     │
 │ GameManager (authority: state, timer, validation)        │
 │ Exhibits 1-5 - museum scene - XR rig - UI - audio        │
 │ BridgeClient (TCP)                                       │
 └──────────────────────────────────────────────────────────┘
                            │
                            │ Wi-Fi: TCP 7777 (+ UDP 7778 discovery)
                            ▼
 ┌───────── Laptop: BombooBridge (.NET 8 console) ──────────┐
 │ TCP server <-> serial relay, ACK/resend to Arduino       │
 │ health + logs - operator commands - virtual Arduino      │
 └──────────────────────────────────────────────────────────┘
                            │
                            │ USB serial 115200
                            ▼
 ┌──────── Arduino Uno + Grove shield (firmware v2) ────────┐
 │ LCD 16x2 RGB - knob - 4 buttons - LED strip - buzzer     │
 │ Local display, input, time-critical judging (Exh. 2)     │
 └──────────────────────────────────────────────────────────┘
```

### Who owns what

| Layer | Owns | Never does |
|---|---|---|
| **Quest app** | The **game state and the timer's true value**. Generates every puzzle from a seed, validates every answer, decides progress, win and loss | Talk to the serial port directly |
| **Bridge (laptop)** | The serial port, delivery to the Arduino (ACK + resend), connection health, logs, operator commands | Game logic. It relays lines; it doesn't interpret them (except its own `BRIDGE,…` messages) |
| **Arduino** | Everything **local and immediate**: drawing the LCD, reading the knob and buttons, the LED strip animations, the countdown display, and judging the **timing press in Exhibit 2** (a Wi-Fi round trip is too slow and jittery for that) | Decide whether an answer is right (it doesn't know the solutions, except the Exhibit 2 target zone it's given) |

### Key decisions

| Topic | Decision | Why |
|---|---|---|
| Platform | **Quest 3 standalone** (Android APK). The Editor over Quest Link is used only for fast iteration | GDD + your setup. No PC tether during play |
| Engine | Unity 6 LTS, URP, **OpenXR plugin + Meta XR SDK** (Core + Interaction SDK) | Interaction SDK gives grab-and-throw, poke, snap-to-socket and teleport out of the box |
| Headset ⇄ Arduino | **Laptop bridge over Wi-Fi** (TCP). The Arduino stays on the laptop's USB | The Quest can't reach the laptop's serial port. A plain text relay keeps the bridge tiny and the protocol the same end to end |
| Bridge language | **C# / .NET 8** console app | Same language as Unity, `System.IO.Ports` works, a single small `.exe`. (Python with pyserial is a fine alternative if you prefer it) |
| Discovery | The Quest **broadcasts** `BOMBOO?` on UDP :7778; the bridge replies with its IP. Manual IP entry as a fallback | Sending a broadcast needs no Android multicast lock; receiving one would |
| Serial integrity | Every PC→Arduino line carries a **sequence number**; the Arduino replies `ACK`; the bridge resends after 60 ms (3 tries) | The LED strip library disables interrupts while it writes, so the Uno can drop incoming bytes (§4.3) |
| Tracking | Quest inside-out tracking only: head, controllers (hands optional). **No QR, no passthrough** | The museum is fully virtual |
| Movement | **Teleport + snap turn** by default, plus real walking inside each exhibit's 2 × 2 m zone. Smooth locomotion as an option | Comfort for first-time players; the museum is bigger than any room |

---

## 2. Platform and build

| Setting | Value |
|---|---|
| Unity | 6 LTS, **Universal 3D** template, URP |
| Build target | **Android**, IL2CPP, **ARM64** only, minimum API per Meta's current requirement |
| XR | XR Plug-in Management → **OpenXR**, with the **Meta Quest** feature group. Meta XR Core SDK + Interaction SDK (+ the Project Setup Tool fixes) |
| Rendering | Single Pass Instanced, MSAA 4×, linear colour, **fixed foveated rendering** on, HDR off, post-processing off (budget in VISUALS_PLAN §8) |
| Frame rate | Target **90 Hz**, with 72 Hz as the fallback if a scene can't hold 90 |
| Permissions | `INTERNET` (Player Settings → Internet Access: Require). No other permissions |
| Input | Unity Input System. Meta controllers; hand tracking optional (§5.3) |
| Deploy | Meta Quest Developer Hub or `adb install -r Bomboo.apk`. Developer Mode on the headset |

**Development loop:** iterate in the Editor through **Quest Link** (fast, with the bridge on `localhost`). Build and install the APK **at least twice a week**, because only the standalone build tells the truth about performance and Wi-Fi.

---

## 3. Link: Quest ⇄ laptop ⇄ Arduino

### 3.1 BombooBridge (laptop)

```
BombooBridge.exe [--port COMx | --virtual] [--tcp 7777]
```

1. **Finds the Arduino** by opening each COM port at 115200 with **DTR off** (no reset, no buzzer chirp) and waiting for `HELLO,BOMBOO,…`. Remembers the last good port.
2. **Serves one Quest** on TCP :7777, and answers discovery on UDP :7778. A new connection replaces an old one (for app restarts).
3. **Relays lines**: Quest → Arduino with `#seq,` added and ACK/resend; Arduino → Quest unchanged.
4. **Health**: pings the Arduino at 4 Hz, and tells the Quest `BRIDGE,ARDUINO,UP,<port>` / `BRIDGE,ARDUINO,DOWN`. Re-scans the ports every 2 s while the Arduino is missing.
5. **Logs** every line with a timestamp to `logs/bridge-<date>.log`, for debugging and replay.
6. **Operator commands** typed in the console: `status`, `skip`, `time +60`, `pause`, `resume`, `restart`, `lcd`. They're sent to the Quest as `OP,…` messages, and the Quest stays the authority.
7. **`--virtual` mode**: a fake Arduino in the console for working without the board.
   - Keys: arrows = the 4 buttons, `[` `]` = the knob.
   - It prints the 16×2 LCD and the LED strip as text.
   - It runs the same mode logic as the firmware (Part 2 §4).

### 3.2 BridgeClient (Quest)

- `TcpClient` on a background thread; lines go through a `ConcurrentQueue` and are handled on the main thread.
- **Connect flow**:
  1. Broadcast `BOMBOO?` every second.
  2. Connect to the first reply.
  3. Wait for `BRIDGE,ARDUINO,UP` and the Arduino's `HELLO`.
  4. Compare its capabilities with the expected profile (§3.4).
- **Heartbeat** with the bridge: `PING`/`PONG` at 2 Hz. No `PONG` for 2 s means disconnected; reconnect automatically.
- **The settings panel** (wrist menu) shows the bridge IP, round-trip time, the Arduino port and its capabilities, and has a manual IP field.

### 3.3 Network requirements

- The Quest and the laptop must be on **the same network, with client-to-client traffic allowed**. Many event, hotel and university Wi-Fi networks block it ("client isolation").
- **Recommended:** a small travel router, or the **laptop's own hotspot**, used only for the game.
- **Windows Firewall:** allow `BombooBridge.exe` on private networks (TCP 7777, UDP 7778). The setup guide covers this.
- **Expected latency:** 5–30 ms one way on a good network. Fine for everything except Exhibit 2's timing press, which is judged on the Arduino.
- **Tethered fallback for development:** connect the Quest by USB and run `adb reverse tcp:7777 tcp:7777`, then connect to `127.0.0.1`.

### 3.4 Capability check

On connect, the Quest compares the Arduino's `HELLO` with the profile the GDD needs:

| Capability | GDD needs | Board today | Fallback until it's fitted |
|---|---|---|---|
| `LCD:RGB` | 16×2 LCD | ✅ | — |
| `POT:1` | knob | ✅ | — |
| `BTN:4` | 4 buttons (directions, confirm, timing) | ⚠️ **2** (D6, D7) | Directions: the knob picks ↑←→↓ on the LCD, and B2 confirms. Timing and confirm: B1/B2 |
| `STRIP:<n>` | addressable LED strip | ❌ | The timing bar runs on LCD row 0 (16 cells, slower sweep), and LED 1/LED 2 show status |
| `BUZ` | (not in GDD) | ✅ | Used for feedback (Part 2 §6) |

Missing parts never block play: each exhibit has a **variant** for them, and the operator sees a warning. Buying **2 Grove buttons and a Grove WS2813 LED strip** removes every fallback (HARDWARE §2).

---

## 4. Disconnects, pause and recovery

| Event | Detected by | What happens |
|---|---|---|
| Arduino unplugged | Bridge (no PONG) → `BRIDGE,ARDUINO,DOWN` | Quest **pauses** the timer, and the Explorer sees "Bomb console disconnected". It resumes on the next `HELLO` |
| Bridge or Wi-Fi lost | Quest heartbeat | Pause, and the Explorer sees "Lost the laptop". The Arduino shows `LINK LOST` after 2 s with no PING |
| Headset taken off | `OVRManager.HMDUnmounted` / OpenXR focus lost | Pause. The LCD shows `PAUSED` |
| App crashed or restarted | — | **Checkpoint resume:** the Quest saves the seed, the exhibits completed and the time left after every change (`PlayerPrefs`). On launch it offers "Resume run?" |
| Arduino reset | `HELLO` arrives unexpectedly | The Quest re-sends the current mode and state (each exhibit can restore its LCD from state) |

All pauses freeze the timer on both sides. The operator can also `pause` and `resume` from the bridge console.

---

## 5. Tracking, locomotion and interaction

### 5.1 Tracking and calibration
- **Inside-out tracking** only. Set the Guardian to **room-scale** with a clear play area.
- **Floor level:** use the Guardian floor. "Reset floor" in the settings panel.
- **Start alignment:** the lobby shows a glowing **start marker** in the Main Hall. The Explorer stands in the **middle of their real play area** and holds the Meta button to recenter. The game then places the rig so the marker is under their feet, facing the bomb.

### 5.2 Locomotion (comfort first)

| Mechanic | Default | Options |
|---|---|---|
| Teleport | Thumbstick forward → arc → release | Valid targets: floor in walkable areas only (a NavMesh-baked teleport layer) |
| Turning | Snap turn 30° | 15°/45°, or smooth turn |
| Smooth locomotion | Off | On, with a comfort vignette |
| Real walking | Always | Within each exhibit's **2 × 2 m interaction zone** |

- **Teleport anchors:** each exhibit has a marked spot placed so its whole interaction fits within arm's reach plus the 2 × 2 m zone.
- **Wall safety:** if the head goes inside geometry (walking through a virtual wall), the view **fades to black** until the player steps back.
- **Exhibit 4 bridge:** teleporting there is limited to **the two tiles of the next row**. With a long real play area (≥ 3.5 m), a "walk the bridge" option turns that limit off.
- **Falling** (Exhibit 4): no camera drop. Instead: tile crack → 0.3 s fade to black with a falling sound → respawn at the bridge start → fade in. This avoids motion sickness.

### 5.3 Interaction (Meta Interaction SDK)

| Need | Interactor | Exhibit |
|---|---|---|
| Swing a painting open | Grab + one-axis hinge constraint | 1 |
| Throw spheres | Grab with **throw** (velocity from tracked history, tuned in spike S4) | 2 |
| Tap colour stones | **Poke** (controller tip or finger) | 3 |
| Step onto tiles | Teleport onto a tile | 4 |
| Pick up and plug cables | Grab + **snap interactor** at the bomb's sockets | 5 |
| Press menu buttons | Poke / ray | Lobby, results, settings |

- **Controllers** are the default, because throwing needs them.
- **Hand tracking** is a stretch goal: poke and grab work with hands, but throwing is weaker.

---

## 6. The physical room

```
   ┌────────────────────── Real room ───────────────────────────┐
   │                                                            │
   │   ┌──────── Explorer's play area ────────┐                 │
   │   │  at least 2 x 2 m (2.5 x 2.5 better) │                 │
   │   │            (o) start spot            │                 │
   │   │          Guardian boundary           │                 │
   │   └──────────────────────────────────────┘                 │
   │            1-2 m gap (outside the Guardian)                │
   │   ┌────────── Defuser's table ───────────┐                 │
   │   │  bomb console (facing the Defuser)   │                 │
   │   │  laptop + bridge (screen turned away)│                 │
   │   └──────────────────────────────────────┘                 │
   │   Wi-Fi: laptop hotspot or travel router nearby            │
   └────────────────────────────────────────────────────────────┘
```

- The Defuser's table is **outside the Guardian**, close enough to talk at normal volume (the game relies on voice).
- The Defuser sits **facing the play area**, so they can watch the Explorer and stop them if needed. The Arduino box faces the Defuser.
- Keep the laptop's screen **turned away from the Explorer**. It shows only the bridge console anyway.
- **Optional:** cast the headset view (Meta app → Cast) to a TV for spectators. The Defuser shouldn't see it, or it spoils the communication.

---

## 7. The virtual museum layout

One open-plan room. **All wings are visible from the start** (GDD), but exhibits only **wake up in order**.

```
                    ┌─────────────────────────┐
                    │  1  RENAISSANCE ART     │
                    │  safe behind painting   │
                    │       (A) anchor        │
      ┌─────────────┼─────────────────────────┼─────────────┐
      │ 3 PREHISTORY│        MAIN HALL        │ 2 NATURAL   │
      │  monolith   │  [c1]            [c2]   │   HISTORY   │
      │ (A) anchor  │        * BOMB *         │ glass wall  │
      │             │  [c3]            [c4]   │ (A) anchor  │
      │             │        (o) start        │             │
      └─────────────┼─────────────────────────┼─────────────┘
                    │  4  ANCIENT EGYPT       │
                    │  bridge of Maat:        │
                    │  start =5 rows= end     │
                    └─────────────────────────┘
   (A) teleport anchor   [c1-c4] display cases   (o) start marker
```

| Area | Approx. size | Must contain |
|---|---|---|
| Main Hall | 12 × 12 m | Start marker, 4 glass display cases (one per wing), central bomb pedestal with 4 sockets, sightlines into all wings |
| Each wing | 8 × 8 m | The exhibit set-piece, a teleport anchor, theme dressing, a **dormant / active / done** lighting setup |
| Egypt bridge | ~2.5 × 9 m over a chasm | Start platform, 5 rows of 2 tiles (≈ 1.2 m apart), end platform, the question board above the next row |

**Rules for the layout**
- Every set-piece is in clear **line of sight** from the Main Hall, so "the wing with the dinosaur" is findable from the Defuser's description.
- **No duplicated icons** in the museum: the LCD icon must be the only route signage (the GDD's navigation loop). Wing names are not shown in VR until the wing is completed.
- Walkable floor only where the teleport arc should land; railings and plinths block the rest.
- **Occlusion:** partition walls and archways between wings, so occlusion culling can hide 2–3 wings at a time (VISUALS_PLAN §8).

---

## 8. Scene and code structure

**One scene** (`Museum.unity`), plus `Sandbox_Exhibit.unity` for testing a single exhibit, and `Spikes.unity`.

```
Assets/Bomboo/
  Runtime/
    Core/        GameManager, GameState, RunTimer, SeededRandom, Checkpoint, Settings, Penalties
    Net/         BridgeClient, Discovery, Protocol (encode/decode), BombLink (typed API over the protocol)
    Exhibits/    ExhibitBase, ExhibitRegistry, Safe/, GlassWall/, Monolith/, MaatBridge/, Finale/
    Museum/      WingController (dormant/active/done), DisplayCase, BombPedestal, NavIconIds
    Player/      RigSetup, Locomotion, ComfortSettings, HeadInWallFade, FallRespawn
    UI/          WristMenu, Banners, LobbyPanel, ResultsPanel, ConnectionPanel
    Audio/       SoundBank, MusicStates
  Editor/        ExhibitSandboxWindow, FakeBridge (in-Editor virtual Arduino), BuildTools
  Tests/         EditMode (logic, protocol), PlayMode (full run with FakeBridge)
bridge/BombooBridge/   .NET 8 console app (+ tests)
firmware/BombooBomb/   Arduino sketch v2 (+ firmware/tests/)
```

- **`BombLink`** is the only thing exhibits use to talk to the Arduino, e.g. `ShowNav(Icon.Paw)`, `StartSafe(digits)`, `OnDial += …`. Exhibits never format protocol text themselves.
- **`FakeBridge`** in the Editor implements the same interface with keyboard input, so every exhibit can be built and tested without the laptop or the board.

---

## 9. Operator and debugging tools

| Tool | Where | What |
|---|---|---|
| Bridge console | Laptop | Connection status, the live protocol log, `skip`, `time ±`, `pause`, `restart`, and `lcd` (shows what the LCD shows) |
| Wrist menu | Quest (left controller ☰) | Comfort settings, connection info, recenter, "Resume run?", and a hidden debug page (hold both thumbsticks 2 s): skip exhibit, add time, show solutions |
| Run log | Quest → `Application.persistentDataPath/logs` | One CSV row per exhibit: time taken, errors, falls, misses. Pull it with `adb pull` |
| Bridge log | Laptop `logs/` | Every line in both directions, timestamped |

---

## 10. Structural spikes (do these first)

| # | Spike | Pass |
|---|---|---|
| S1 | **Standalone APK**: an empty URP scene with the rig, teleport and a few test props | Installs, runs at **90 Hz** steady, controllers tracked |
| S2 | **Quest ⇄ bridge over your Wi-Fi**: discovery, connect, 1,000 PINGs | Found automatically, round trip < 30 ms median and < 80 ms at the 99th percentile, reconnects after toggling Wi-Fi |
| S3 | **Bridge ⇄ Arduino**: DTR-off connect, HELLO, ACK/resend | No reset and no chirp on connect; 10,000 lines with zero lost or duplicated |
| S4 | **Throwing feel**: spheres through a 25 cm gap at 2 m | Testers land at least 1 in 3 throws after a minute of practice |
| S5 | **Bridge comfort**: teleport onto tiles, fall and respawn | 5 testers, nobody uncomfortable |
| S6 | **LED strip + serial** *(when the strip arrives)*: the pulse animation running at 60 fps while the PC sends 20 lines/s | No lost commands (ACKs all arrive); pulse looks smooth |
