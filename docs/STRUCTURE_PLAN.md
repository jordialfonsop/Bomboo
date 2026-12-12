# Bomboo — Part 1: Structural Plan

Everything the game needs **before** any exhibit can work: the platform and build, the link between the headset and the Arduino, passthrough and the room layout, the physical room and how the museum is placed in it, scene flow, pause and recovery, and the tools to develop and run it.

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
| Engine | Unity 6 LTS, URP, **OpenXR plugin + Meta XR SDK** (Core + Interaction SDK) | Interaction SDK gives grab-and-throw, poke and snap-to-socket out of the box |
| Headset ⇄ Arduino | **Laptop bridge over Wi-Fi** (TCP). The Arduino stays on the laptop's USB | The Quest can't reach the laptop's serial port. A plain text relay keeps the bridge tiny and the protocol the same end to end |
| Bridge language | **C# / .NET 8** console app | Same language as Unity, `System.IO.Ports` works, a single small `.exe`. (Python with pyserial is a fine alternative if you prefer it) |
| Discovery | The Quest **broadcasts** `BOMBOO?` on UDP :7778; the bridge replies with its IP. Manual IP entry as a fallback | Sending a broadcast needs no Android multicast lock; receiving one would |
| Serial integrity | Every PC→Arduino line carries a **sequence number**; the Arduino replies `ACK`; the bridge resends after 60 ms (3 tries) | The LED strip library disables interrupts while it writes, so the Uno can drop incoming bytes (§4.3) |
| Reality | **Passthrough mixed reality** on the Quest 3's **room layout** (Space Setup: walls, floor, furniture), loaded with **Meta MR Utility Kit**. The boundary (Guardian) is suppressed and never used | The exhibits are placed onto the Explorer's real room |
| Movement | **Real walking only.** No teleport, no artificial turning, no smooth locomotion (§5.2) | The game happens in the real room; moving the player artificially would pull the exhibits off the walls and floor they sit on |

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

1. **Finds the Arduino** by opening each COM port at 115200 with **DTR off** (no reset, no buzzer chirp), asking `HELLO?` and waiting for `HELLO,BOMBOO,…`. Remembers the last good port (`%LOCALAPPDATA%\Bomboo`) and tries it first. A port that's slow to open (Bluetooth serial) is skipped, not waited on.
2. **Serves one Quest** on TCP :7777, and answers discovery on UDP :7778. A new connection replaces an old one (for app restarts).
3. **Relays lines**: Quest → Arduino with `#seq,` added and ACK/resend, one line in flight at a time; Arduino → Quest unchanged. It answers the Quest's heartbeat itself (`PING[,n]` → `PONG[,n]`). A Quest line longer than 58 characters (it wouldn't fit the board's 64 bytes with `#seq,`) is refused with `BRIDGE,REJECT,TOO_LONG`. Lines that arrive while the Arduino is down are dropped: the Quest re-sends its state when the board says `HELLO`.
4. **Health**: pings the Arduino at 4 Hz; nothing heard for 1 s means it's down. Tells the Quest `BRIDGE,ARDUINO,UP,<port>` followed by the board's `HELLO` (also on every Quest connect), or `BRIDGE,ARDUINO,DOWN`. Re-scans the ports every 2 s while the Arduino is missing.
5. **Logs** every line with a timestamp to `logs/bridge-<date>.log` (`--logs DIR` to move it), for debugging and replay. Heartbeats are left out; ACKs and the framed `#seq` lines are in the file but not the console.
6. **Operator commands** typed in the console: `status`, `skip`, `time +60`, `pause`, `resume`, `restart`, `lcd`. The game ones are sent to the Quest as `OP,SKIP`, `OP,TIME,±s`, `OP,PAUSE`, `OP,RESUME`, `OP,RESTART`, and the Quest stays the authority. `lcd` asks the board `LCD?` (bridge-only; the answer isn't passed to the Quest).
7. **`--virtual` mode**: a fake Arduino in the console for working without the board.
   - Keys: arrows = the 4 buttons, `[` `]` = the knob.
   - It prints the 16×2 LCD and the LED strip as text.
   - It speaks the link protocol like the firmware (HELLO, PING, `#seq`/ACK with duplicates ignored, `LCD?`) and announces the full GDD profile plus `VIRTUAL`.
   - `unplug` / `plug` simulate the USB cable, for testing pause and recovery.
   - It gets the same mode logic as the firmware (Part 2 §4) when firmware v2 is written in P3; until then the buttons send raw `BTN` edges and the LCD shows the mode, icon, timer and knob.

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
| App crashed or restarted | — | **Checkpoint resume:** the Quest saves the seed, the exhibits completed and the time left after every change (`PlayerPrefs`). On launch the main menu's getting-ready page offers RESUME |
| Arduino reset | `HELLO` arrives unexpectedly | The Quest re-sends the current mode and state (each exhibit can restore its LCD from state) |

All pauses freeze the timer on both sides. The operator can also `pause` and `resume` from the bridge console.

---

## 5. Tracking, locomotion and interaction

### 5.1 Passthrough and the room layout
- **Passthrough** is on for the whole run: the Explorer sees their real room, with the virtual exhibits placed in it.
- **Room layout:** the Quest 3's **Space Setup** (walls, floor, ceiling, furniture) is loaded at start with **MR Utility Kit** (`MRUK`, scene permission requested on first launch). It's done once per room, in the headset's settings; the lobby refuses to start without it and says so.
- **The Guardian plays no part.** The app declares boundary suppression (Meta's *boundary visibility* support) and hides it while passthrough is on; nothing reads its size.
- **Floor:** the room layout's floor anchor gives the floor height and the floor rectangle (`RoomFloor`): long side along x. **Minimum 3 × 3 m of floor, 4 × 4 m recommended.** Below that the lobby shows a warning with the measured size.
- **Real floor, walls and furniture** become invisible colliders (MRUK `EffectMesh`, mesh hidden): thrown spheres bounce off them. Hiding virtual objects behind real ones (occlusion) is a P2 item, with a depth-only shader tested on the device or Meta's Depth API.
- **Tracking origin:** floor level. The room layout's anchors already sit in the real room, so there's no recentering step.

### 5.2 Movement: real walking only

The Explorer moves by walking and turning their body, nothing else.

| | |
|---|---|
| Walking | 1:1, around the real room |
| Turning | The player's body |
| Teleport, snap/smooth turn, smooth locomotion | **None.** The thumbsticks don't move the player. (Meta's interaction rig ships them; `RigSetup` switches every locomotion component off) |

- **Safety:** the Explorer sees the real room the whole time, so walls and furniture are visible. Virtual pieces that stand on the floor (the bridge tiles, the bomb pedestal) are placed on **free floor**, away from furniture.
- **Falling** (Exhibit 4): **nothing moves the player.** Tile cracks and drops → 0.3 s fade to black with a falling sound → fade back in with a **lit path over the chasm** → the Explorer **walks back** to the start platform on it → the bridge resets.
- **Feet aren't tracked:** standing on a tile means the **head** is over it for **0.25 s** (*default*, tuned in S5), so leaning over to look isn't a step.

### 5.3 Interaction (Meta Interaction SDK)

| Need | Interactor | Exhibit |
|---|---|---|
| Swing a painting open | Grab + one-axis hinge constraint | 1 |
| Throw spheres | Grab with **throw** (velocity from tracked history, tuned in spike S4) | 2 |
| Tap colour stones | **Poke** (controller tip or finger) | 3 |
| Step onto tiles | Walk onto a tile (head over it for 0.25 s) | 4 |
| Pick up and plug cables | Grab + **snap interactor** at the bomb's sockets | 5 |
| Press menu buttons | Poke / ray | Lobby, results, settings |

- **Controllers** are the default, because throwing needs them.
- **Hand tracking** is a stretch goal: poke and grab work with hands, but throwing is weaker.

---

## 6. The physical room

```
   ┌────────────────────── Real room ───────────────────────────┐
   │                                                            │
   │   ┌──────── Explorer's room area ────────┐                 │
   │   │  at least 3 x 3 m of free floor      │                 │
   │   │  (4 x 4 better), scanned in          │                 │
   │   │  Space Setup with its furniture      │                 │
   │   └──────────────────────────────────────┘                 │
   │            1-2 m gap                                       │
   │   ┌────────── Defuser's table ───────────┐                 │
   │   │  bomb console (facing the Defuser)   │                 │
   │   │  laptop + bridge (screen turned away)│                 │
   │   └──────────────────────────────────────┘                 │
   │   Wi-Fi: laptop hotspot or travel router nearby            │
   └────────────────────────────────────────────────────────────┘
```

- **Run Space Setup** in the room before the first session (Settings → Physical space → Space Setup), and again if the furniture moves. The museum is placed from it.
- The Explorer's part of the room should have **free floor** for the Egypt bridge along one wall; the game picks the long wall with less furniture.
- If the Defuser's table is inside the scanned room, scan it as furniture, so nothing virtual is put over it.
- The Defuser sits **facing the Explorer**, close enough to talk at normal volume (the game relies on voice). The Arduino box faces the Defuser.
- Keep the laptop's screen **turned away from the Explorer**. It shows only the bridge console anyway.
- **Optional:** cast the headset view (Meta app → Cast) to a TV for spectators. The Defuser shouldn't see it, or it spoils the communication.

---

## 7. Placing the museum in the room

The museum is **overlaid on the real room**. **All exhibits are visible from the start** (GDD), but they only **wake up in order**. Each wing takes **one real wall** (or the floor along it), so the Defuser's icon turns into a direction to face. *(The mapping below is the default; the theme dressing per wall is open, see VISUALS_PLAN.)*

```
                         wall N: 2  NATURAL HISTORY
                         (glass panel with the 25 cm gap, 0.4 m off the wall)
            ┌──────────────────────── real room ────────────────────────┐
   wall W:  │  (x) throw spot, 2 m from the panel                        │  wall E:
   1 RENAIS-│                                                            │  3 PREHISTORY
   SANCE    │                * BOMB *  pedestal on free floor            │  monolith with the
   painting │                                                            │  colour stones
   + safe   │ start ▒ ▒ ▒ ▒ ▒  chasm opens in the floor for Exhibit 4  end │
            └────────────────────────────────────────────────────────────┘
                         wall S: 4  ANCIENT EGYPT (bridge along it)
   display cases c1-c4: one beside each wing's exhibit, on or against that wall
```

| Piece | Where | Notes |
|---|---|---|
| Wing exhibits 1–3 | Against a real wall (painting and safe, glass panel, monolith) | Fixed real-world sizes; the wall is picked by direction from the room centre, skipping walls blocked by furniture |
| Egypt bridge | Free floor along one long wall: ≈ 1.6 m deep, the room's length | Start and end platforms (0.5 m), 5 rows of 2 tiles (0.5 m wide, 0.7 m apart). Row spacing = (length − 1 m) / 5: **0.4 m in a 3 m room, 0.6 m in 4 m** |
| Bomb pedestal + sockets | Free floor near the room centre | Rises out of the floor for the finale |
| Display cases | One beside each wing | So "the case by the dinosaur" is findable |

**Rules for the layout**
- **Built at runtime from the room layout** (`MuseumLayout`, with `RoomSpace` for the free-floor checks), never from the boundary. Props keep their sizes; only their placement adapts. Spike S5's `RoomFitLayout` is the prototype.
- **Avoid furniture:** nothing virtual that the Explorer walks on or around overlaps a furniture volume. P2 replaces the floor's bounding rectangle with the largest free rectangle inside the floor outline.
- **The chasm only exists during Exhibit 4**, then closes again. In the spike and the P4 greybox it's a flat black patch on the floor (shown from when Exhibit 4 becomes current until it's solved); a proper hole (the real floor hiding the chasm's sides) needs the P2 occlusion work.
- **The end of the bridge is only reachable over it:** a railing closes the end platform off, and the crossing only counts from the start platform.
- **No duplicated icons** in the museum: the LCD icon must be the only route signage (the GDD's navigation loop). Wing names are not shown until the wing is completed.

---

## 8. Scene and code structure

**One scene** (`Museum.unity`), plus `Sandbox_Exhibit.unity` for testing a single exhibit, and `Spikes.unity`.

```
Assets/Bomboo/
  Runtime/
    Core/        GameManager, RunLogic (states, timer, penalties, pause, checkpoint), RunTypes (SeededRandom, rules), ExhibitBase, PlaceholderExhibit
    Net/         BridgeClient, Discovery, Protocol (encode/decode), BombLink (typed API over the protocol)
    Exhibits/    ExhibitBase, ExhibitRegistry, Safe/, GlassWall/, Monolith/, MaatBridge/, Finale/
    Museum/      MuseumLayout (places wings and Main Hall in the room), WingController (dormant/awake/engaged/done), MainHallDisplay, PokeButton, NightMood, DisplayCase
    Player/      RigSetup (passthrough, boundary suppressed, locomotion off), RoomFloor, RoomSpace, FallAndWalkBack
    UI/          WristMenu, Banners, LobbyPanel, ResultsPanel, ConnectionPanel
    Audio/       SoundBank, MusicStates
  Editor/        ExhibitSandboxWindow, Link/FakeBridge + Fake Bomb Console window, BuildTools, MuseumSceneBuilder, SpikeSceneBuilder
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
| Wrist menu | Quest (left controller ☰) | Room size, connection info, "Resume run?", and a hidden debug page (hold both thumbsticks 2 s): skip exhibit, add time, show solutions |
| Run log | Quest → `Application.persistentDataPath/logs` | One CSV row per exhibit: time taken, errors, falls, misses. Pull it with `adb pull` |
| Bridge log | Laptop `logs/` | Every line in both directions, timestamped |

---

## 10. Structural spikes (do these first)

| # | Spike | Pass |
|---|---|---|
| S1 | **Standalone MR APK**: passthrough, boundary suppressed, the room layout loaded through MR Utility Kit, the rig with locomotion off | Installs, runs at **90 Hz** steady with passthrough, controllers tracked, the room's floor and furniture read correctly |
| S2 | **Quest ⇄ bridge over your Wi-Fi**: discovery, connect, 1,000 PINGs | Found automatically, round trip < 30 ms median and < 80 ms at the 99th percentile, reconnects after toggling Wi-Fi |
| S3 | **Bridge ⇄ Arduino**: DTR-off connect, HELLO, ACK/resend | No reset and no chirp on connect; 10,000 lines with zero lost or duplicated |
| S4 | **Throwing feel**: spheres through a 25 cm gap at 2 m | Testers land at least 1 in 3 throws after a minute of practice |
| S5 | **Bridge in the real room**: walk the tiles over a chasm cut into the floor, fall, walk back on the lit path | 5 testers, nobody uncomfortable, nobody feels a fall was unfair (head-position detection) |
| S6 | **LED strip + serial** *(when the strip arrives)*: the pulse animation running at 60 fps while the PC sends 20 lines/s | No lost commands (ACKs all arrive); pulse looks smooth |
