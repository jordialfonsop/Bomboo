# Bomboo

**A two-player escape room where a museum at night appears inside your own room, and a bomb is ticking in its Main Hall.**

One player, the **Explorer**, wears a Meta Quest 3. They see their real room through the headset's cameras (passthrough mixed reality), with a natural-history museum laid over it: display walls on the real walls, a stone bridge over a bottomless pit on the floor, arched windows looking into galleries behind the walls, and a bomb on a marble column in the middle. They walk around the room for real. There is no teleporting and no Guardian boundary.

The other player, the **Defuser**, sits at a table with the **bomb console**: an Arduino box with a small screen, a knob and buttons. It plugs into a laptop that talks to the headset over Wi-Fi. The Defuser can't see the museum, and the Explorer can't see the console, so they have to talk to each other the whole time.

Together they solve four exhibits, each of which opens a glass case holding a cable, then plug the four cables into the bomb before the timer runs out.

| | |
|---|---|
| ![The museum laid out in a room](docs/screenshots/01_overview.png) | ![The Main Hall: the bomb on its column](docs/screenshots/08_main_hall.png) |
| ![A portal window into the Hall of Giants](docs/screenshots/10_portal_hall_of_giants.png) | ![A portal window into the Hall of the Two Lands](docs/screenshots/11_portal_two_lands.png) |

*Pictures from the Unity editor. The plain grey room stands in for your real room; in the headset only the museum pieces are virtual.*

---

## Contents

1. [How it works](#1-how-it-works)
2. [What you need](#2-what-you-need)
3. [Setup (once)](#3-setup-once)
4. [Starting a game](#4-starting-a-game)
5. [How to play, start to finish](#5-how-to-play-start-to-finish)
6. [The operator console](#6-the-operator-console)
7. [Troubleshooting](#7-troubleshooting)
8. [Developing](#8-developing)

---

## 1. How it works

```
 ┌──────────────── Quest 3 (the Explorer) ────────────────┐            ┌──── Laptop ────┐   USB   ┌── Bomb console ──┐
 │ Bomboo app: passthrough + the room layout (MRUK)       │   Wi-Fi    │  BombooBridge  │ ◄─────► │ Arduino Uno      │
 │ the museum, the exhibits, the timer, all the game rules│ ◄────────► │  (relay + log) │  serial │ LCD, knob,       │
 └────────────────────────────────────────────────────────┘  TCP 7777  └────────────────┘         │ buttons, LEDs    │
                                                              UDP 7778                           └──────────────────┘
```

- **The Quest runs the whole game** as a standalone app. It reads the room you scanned in the headset's **Space Setup** (walls, doors, furniture) and fits the museum to it: each wing goes on a free stretch of real wall, the bridge on a strip of free floor, the bomb in the open, and the portal windows wherever there's wall left. Nothing is placed in front of furniture or doors.
- **The laptop runs BombooBridge**, a small .NET console program. It finds the Arduino on its own, answers the headset's search on the network, and relays messages both ways. It also has an operator console (§6) and writes a log of every session.
- **The Arduino runs the bomb console's firmware.** It draws each puzzle on the LCD, reads the knob and buttons, and judges anything timing-critical on the board itself, so Wi-Fi delay never matters.

### The look

The museum is a night-time natural-history museum: marble, brass, dark walnut and glass cases, warm lamps in a moonlit blue gloom. The real room is dimmed and desaturated so the museum's lamps stand out. Every model, texture and painting is made in code and is an original design. The lettering is **EB Garamond** (SIL Open Font License, its licence is `unity/Bomboo/Assets/Bomboo/Art/Fonts/EBGaramond-OFL.txt`).

### Repository layout

```
unity/Bomboo/      Unity 6.3 project: the Quest 3 app (Android, OpenXR, Meta XR SDK, MRUK, URP)
bridge/            BombooBridge: the .NET 8 laptop program (Quest ⇄ Arduino relay) and its tests
firmware/          Arduino sketches: BombooBomb/ (the game firmware), conformance.txt, probe/, tests/, spikes/
docs/              design plans, hardware notes, setup guide, screenshots, the Game Design Document
tools/             docs-pdf (builds the plan PDF), lcd-icons (LCD pixel art), lcd-preview (LCD screen pictures)
```

---

## 2. What you need

| Item | Notes |
|---|---|
| **Meta Quest 3** and its 2 controllers | With **Developer Mode** on (needs a Meta developer account) |
| **Windows laptop** | Runs the bridge; plugged into power |
| **Bomb console** | Arduino Uno + Seeed Grove Base Shield with a Grove LCD RGB Backlight (16×2, on an I2C port), a rotary angle sensor (A1), 2 buttons (D6, D7), 2 LEDs (D3, D5) and a buzzer (D4, muted by default). Wiring below. An LED strip and two more buttons are planned; the game adapts to what the board reports |
| USB cable | Arduino to laptop |
| **Wi-Fi the laptop and Quest share** | A laptop hotspot or a small travel router is best: shared or public Wi-Fi often blocks devices from talking to each other |
| **A room** | At least **3 × 3 m of free floor** (4 × 4 m is better), scanned in the headset's Space Setup **with its furniture**. Plus a table and chair for the Defuser |

### The bomb console's wiring

| Grove port | Module | Notes |
|---|---|---|
| **I2C** (any of the 4) | Grove **LCD RGB Backlight** 16×2 | An I2C module: it must go on an I2C port, never a D or A port. Addresses 0x3E (text) and 0x62 (backlight) |
| **A1** | **Rotary angle sensor** (the knob) | Read with `analogRead`, smoothed |
| **D6** | **Button 1** = ◀ | Active HIGH (the module has its own pull-down) |
| **D7** | **Button 2** = ▶ | Active HIGH |
| **D3** | **LED 1** | HIGH = on |
| **D5** | **LED 2** | HIGH = on |
| **D4** | **Buzzer** | Muted in the firmware (`BUZ_ENABLED 0`) |
| **A2** | *LED strip (planned)* | Set `HAS_STRIP 1` once fitted |
| *free: A0, A3, D2, D8* | *2 more buttons (planned)* | For the ▲ ▼ of a D-pad; set `BTN_COUNT 4` |

- Set the shield's **VCC switch to 5V**.
- Each Grove digital port carries two lines (Dn and Dn+1); every module above uses only one, so neighbouring ports are fine.
- **Never use the UART port (D0/D1)**: it's the USB link to the laptop.
- The board can show up on any COM port: the bridge finds it by its hello message, not by the port's number.

**No console yet?** The bridge has a **virtual bomb console** (`--virtual`) that you play from the laptop's keyboard. Everything below works with it too.

**Software (only to build from source):**
- **Unity 6000.3.29f1** with **Android Build Support** (including OpenJDK and the Android SDK & NDK), installed through Unity Hub.
- **.NET 8 SDK**, for the bridge.
- **Arduino IDE 2.x**, for the firmware.
- **Git with Git LFS**: images, textures, fonts and audio are stored with LFS.
- Optional: **Meta Quest Developer Hub**, to install the app by drag and drop.

---

## 3. Setup (once)

### 3.1 Get the code

```powershell
git lfs install
```

```powershell
git clone https://github.com/jordialfonsop/Bomboo.git
```

### 3.2 Build and install the Quest app

1. Open `unity/Bomboo` in **Unity Hub** with Unity 6000.3.29f1. The first import takes a while.
2. In the **Bomboo** menu, run **Setup → Configure Project for Quest**. It sets the Android target, OpenXR with the Meta features, passthrough and URP for the Quest. It's safe to run again.
3. Run **Setup → Create P2 Museum Scene**. It builds the museum scene and makes it the scene the app starts in.
4. Run **Build → Quest APK (dev)**. It writes `unity/Bomboo/Builds/Bomboo-dev.apk`.
5. Connect the Quest to the laptop by USB, allow USB debugging in the headset, and install the app with Meta Quest Developer Hub (drag the APK in) or with:

```powershell
adb install -r unity/Bomboo/Builds/Bomboo-dev.apk
```

The app is then in the headset's **Library → Unknown Sources** as **Bomboo**. If it asks for permission to use your **space data** (the room layout), allow it: the museum can't be placed without it.

> Don't apply the Meta Project Setup Tool's fix *"Disable hand pinch detection through OVRInput"*: it crashes Unity 6.3 on startup. **Bomboo → Setup → Apply Known Workarounds** undoes it.

### 3.3 Build the bridge

From the repository folder:

```powershell
dotnet build bridge/BombooBridge
```

The first time you run it, **Windows Firewall** asks about network access: allow it on **Private networks** (or allow TCP 7777 and UDP 7778 inbound by hand).

### 3.4 Flash the bomb console

Skip this if you play with the virtual console.

1. Check `firmware/BombooBomb/Config.h` matches your board: `BTN_COUNT` (2 or 4), `HAS_STRIP` (0 or 1). `BUZ_ENABLED 0` keeps the console silent.
2. Unplug the buzzer's Grove cable while uploading: it can sound while the board resets.
3. In Arduino IDE 2, open `firmware/BombooBomb/BombooBomb.ino`, choose **Arduino Uno** and its COM port, and **Upload**. (The Adafruit NeoPixel library is needed only with an LED strip.)
4. **Close the Arduino IDE** (its Serial Monitor locks the port), then check the board. It must end with `PASSED`:

```powershell
dotnet run --project bridge/BombooBridge -- --conformance firmware/conformance.txt
```

The LCD then shows `BOMBOO v2` / `WAITING FOR VR`.

### 3.5 Scan the room

In the headset: **Settings → Physical space → Space Setup**. Scan the walls and **mark the furniture** (tables, sofas, shelves, and so on), the doors and the windows. The game keeps the museum clear of everything you mark. Redo the scan whenever the furniture moves.

Set up the room like this:

```
   ┌──────── Explorer's area (≥ 3 × 3 m free floor, Space Setup done) ┐
   │                                                                │
   │                the museum is fitted to this room               │
   │                                                                │
   └────────────────────────────────────────────────────────────────┘
                 1–2 m gap
          ┌──────────── Defuser's table ────────────┐
          │  bomb console (facing the Defuser)      │
          │  laptop (screen turned away)            │
          └─────────────────────────────────────────┘
```

The players talk by voice, so keep them within normal speaking distance.

### 3.6 Network

- **Laptop hotspot (recommended):** Windows Settings → Network & internet → Mobile hotspot → On. Connect the Quest to it (Quest Settings → Wi-Fi).
- **Router:** connect the laptop and the Quest to the same network, and set it to **Private** on the laptop.

---

## 4. Starting a game

About five minutes.

| # | Who | Step | You should see |
|---|---|---|---|
| 1 | Operator | Laptop on and plugged in, hotspot on, Quest on the same Wi-Fi | |
| 2 | Operator | Plug the bomb console into the laptop | LCD: `BOMBOO v2` / `WAITING FOR VR` |
| 3 | Operator | Start the bridge (below) | `This laptop: 192.168.x.x` and `Arduino UP on COMx` |
| 4 | Explorer | Put on the headset, stand in the middle of the room and start **Bomboo** | The room dims to night and the museum appears around it. The bridge prints `Quest connected` |
| 5 | Explorer | Press the **menu button** on the left controller: the wrist menu shows **Laptop: OK** and **Bomb console: OK** | LCD: `BOMBOO READY?` / `PRESS > TO START` |

**Checklist before you start:**
- [ ] Headset and controllers charged; Space Setup done for this room
- [ ] Laptop plugged in, set not to sleep, hotspot on
- [ ] Bomb console plugged in; its check passed after any firmware change (§3.4)
- [ ] Arduino IDE closed; the bridge running and showing `Arduino UP on COMx`
- [ ] The wrist menu shows **Laptop: OK** and **Bomb console: OK**

Start the bridge with the real console:

```powershell
dotnet run --project bridge/BombooBridge
```

or with the virtual one (the arrow keys are the buttons, `[` and `]` turn the knob, and the console window shows the LCD):

```powershell
dotnet run --project bridge/BombooBridge -- --virtual
```

**First time?** Pick **EASY** in the wrist menu, and read the rules card below aloud to both players.

> **Explorer**, you're inside a museum at night. A bomb is ticking in the Main Hall. The museum's exhibits are in this room: walk to them for real. You can grab, throw and press things, but you can't see the bomb console.
>
> **Defuser**, you have the bomb console: a screen, a knob and buttons. You can't see the museum.
>
> The screen shows the symbol of the wing to visit next. Describe it; the Explorer finds the matching wing. Solve its exhibit together, and a glass case opens. Open all four, enter their codes, plug the cables into the bomb, and it's defused.
>
> Mistakes cost time. Keep talking!

---

## 5. How to play, start to finish

### The controls

**Explorer (in the headset).** Use the controllers or bare hands.
- **Poke** buttons and gems with a fingertip (or the controller's tip).
- **Grab** with the grip button or by pinching; let go to drop or throw.
- **Walk** for real. Exhibits react when you stand at them.
- **Wrist menu:** the menu button on the left controller opens it above your left wrist. In the lobby it picks the difficulty (**EASY**, **NORMAL**, **HARD**) and offers **RESUME RUN** after a crash. During a run it has **PAUSE**. It also shows the connection status.

**Defuser (on the bomb console).**
- **Knob:** picks a digit, an option or a direction, depending on the screen.
- **▶ (right button):** confirms.
- **◀ (left button):** goes back or recalls information, depending on the screen.
- With the planned 4-button board, **▲ ◀ ▶ ▼** work as a D-pad, and holding **▼** for 1 s shows the current wing's symbol again.

### The timer

| Difficulty | Time |
|---|---|
| Easy | 25:00 |
| Normal | 20:00 |
| Hard | 15:00 |

The timer shows on the bomb in the Main Hall and on the LCD. A wrong answer costs **15 s**, shown on both sides at once (a red flash on the LCD, a red "−15" in the museum). In the last minute the timer turns red.

![The console after a wrong answer](docs/screenshots/lcd_11_penalty.png)
 If it reaches 0:00, the bomb explodes and the run is lost.

### Step 1: The lobby

![The console in the lobby](docs/screenshots/lcd_01_lobby.png)

The bomb stands on its marble column, its timer reading `--:--`. On the wooden reading stand in front of it are two buttons: **START** and **RESUME**.

1. The Explorer picks the difficulty in the wrist menu.
2. The Defuser presses **▶**. The LCD shows `READY! WAIT VR..`.
3. The Explorer pokes **START** on the reading stand.

The lights dim, the bomb arms, and the countdown starts after a short intro.

### Step 2: Finding a wing

![The console showing the next wing's symbol](docs/screenshots/lcd_02_nav.png)

Each of the four exhibits sits in its own **wing**, with a symbol:

| # | Wing | Symbol on the LCD | Exhibit |
|---|---|---|---|
| 1 | Renaissance Art | a picture **frame** | The Safe |
| 2 | Natural History | an animal's **paw** | The Glass Wall |
| 3 | Prehistory | a **fossil** spiral | The Alternating Sequence |
| 4 | Ancient Egypt | a **pyramid** | The Trials of Maat |
| 5 | Main Hall | the **bomb** | The Cable Defusal |

The LCD shows `NEXT WING:` and the symbol. The Defuser describes it (shapes, not names: the Explorer only sees the matching medallion over each wing). The Explorer walks around the room and finds the wing whose medallion matches. Only the current wing is lit and awake; the others stay dim.

When the Explorer **steps up to the right wing**, its lamps come on and the LCD switches to that exhibit's puzzle. Each exhibit, once solved, unlocks its **display case** (next to the wing), and the LCD shows the next wing's symbol.

### Step 3: The Safe (Renaissance Art)

| | |
|---|---|
| ![The safe behind the painting](docs/screenshots/02_safe.png) | ![The console during the Safe](docs/screenshots/lcd_03_safe.png) |

A landscape painting in a gold frame hangs in the wing. **The Explorer swings it open** like a door, revealing a green safe with a dial.

- The safe needs a **4-digit combination**.
- **The Defuser turns the knob**: the safe's dial in the museum turns with it, and the digit shows on the LCD.
- When the dial is on the right digit, **a small lamp on the safe glows green**, which only the Explorer can see. The Explorer says "stop!".
- **The Defuser presses ▶** to lock the digit in. A right digit lights up; a wrong one costs 15 s.

After four digits the safe door swings open and the first display case unlocks.

### Step 4: The Glass Wall (Natural History)

| | |
|---|---|
| ![The glass wall and the red button](docs/screenshots/03_glass_wall.png) | ![The console during the Glass Wall](docs/screenshots/lcd_04_glass_wall.png) |

A red button sits on the wall behind a pane of glass, with a gap in the glass. Marble balls wait on a stand beside it.

- **The Defuser** sees a light sweeping back and forth across the LCD (or the LED strip), with a target zone marked `[ ]`. Pressing **any button while the light is inside the zone** is a HIT, and a new ball appears on the stand. A press outside the zone is a MISS (no time lost).
- **The Explorer** grabs a ball and **throws it through the gap** to hit the red button. They must throw from **behind the brass line** on the floor, about 1 m from the glass.
- Hit the button **3 times**. The sweep speeds up after each hit.
- The gap stays open for about **2 minutes** and visibly narrows near the end. If it closes, the wall resets and the hit count goes back to 0.

On the third hit the glass slides away and the second case unlocks.

### Step 5: The Alternating Sequence (Prehistory)

![The carved stone, the eye and the colour gems](docs/screenshots/04_sequence_monolith.png)

| | |
|---|---|
| ![The console while memorising](docs/screenshots/lcd_05_sequence_memorise.png) | ![The console during the turns](docs/screenshots/lcd_06_sequence_turn.png) |

A carved black stone stands in the wing, with arrow carvings, an "eye" gem and four colour gems (red, blue, green, yellow) on a ledge.

1. **Memorise.** The Explorer sees a sequence of **directions** carved on the stone (numbered 1, 2, 3…). The Defuser sees a sequence of **colours** on the LCD, also flashed by its backlight. Both read theirs aloud and memorise them. (3 of each on Easy, 4 on Normal, 5 on Hard.)
2. **Hide.** When both are ready, the Explorer pokes **the eye**. The carvings fade and the LCD hides the colours.
3. **Take turns.** The two sequences interleave: **colour 1, direction 1, colour 2, direction 2…**
   - On the Explorer's turn (the stone's lamp glows blue; the LCD says `VR TURN`), the Defuser **calls out the colour** and the Explorer **pokes that gem**.
   - On the Defuser's turn (amber; the LCD says `YOUR TURN`), the Explorer **calls out the direction** and the Defuser enters it: **turn the knob** to the arrow and press **▶** (with 4 buttons, press that arrow).

A wrong step, or acting out of turn, costs 15 s and goes back to **Memorise** with the same sequences (new ones on Hard). The full chain powers the stone down and unlocks the third case.

### Step 6: The Trials of Maat (Ancient Egypt)

![The bridge of Maat from the side](docs/screenshots/06_maat_bridge_side.png)

| | |
|---|---|
| ![The console browsing answers](docs/screenshots/lcd_07_maat_browse.png) | ![The console after picking an answer](docs/screenshots/lcd_08_maat_picked.png) |

This wing is on the floor: a bridge of **5 rows of paired sandstone tiles** over a pit that seems sunk into your floor, ending at a platform with two obelisks and the fourth display case. In each row **one tile holds and the other crumbles**.

1. A question floats over the next row on a papyrus tablet (`ROW 1 OF 5` and the question). **The Explorer reads it aloud.** They don't see the answers.
2. **The Defuser turns the knob** to go through the possible answers on the LCD. Each one shows the side it belongs to, **L** or **R**.
3. When they agree on an answer, **the Defuser presses ▶**. The LCD shows `GO LEFT!` or `GO RIGHT!`, and a faint marker lights that tile.
4. **The Explorer steps onto that tile** ("left" is the Explorer's left, facing along the bridge).
   - **Right tile:** it turns gold, and the next row's question appears.
   - **Wrong tile:** it cracks, the view fades, and a lit path leads the Explorer back to the start. Rows already crossed stay solid; the failed row gets a new question. A fall costs no time, apart from the walk back.

Reaching the far platform unlocks the fourth case.

> Please stay safe on the bridge: it's virtual, and your real floor is flat, but don't run, and keep the real furniture in mind.

### Step 7: The Cable Defusal (Main Hall, the finale)

| | |
|---|---|
| ![An open case with its cable and code plaque](docs/screenshots/09_case_plaque_cable.png) | ![The bomb's four sockets](docs/screenshots/07_bomb_sockets.png) |

| | |
|---|---|
| ![The console entering a code](docs/screenshots/lcd_09_code_entry.png) | ![The console showing a cable's socket](docs/screenshots/lcd_10_code_clue.png) |

All four display cases are open. Each one holds a **cable** with a brass plug in its wing's colour and symbol, and a brass **plaque with a 3-digit code**. The bomb has four sockets on top, numbered **I II III IV** in red, blue, green and yellow.

1. **The Explorer reads a code aloud** from any plaque, in any order.
2. **The Defuser enters it**: turn the knob to each digit and press **▶** to add it (**◀** deletes the last digit). After the third digit the console checks it.
   - **Right code:** that case releases its cable, and the LCD shows its socket for 5 s, e.g. `PAW -> III`. With nothing entered, **◀** shows the clues again.
   - **Wrong code:** −15 s.
3. **The Defuser tells the Explorer** which socket the cable goes in. **The Explorer takes the cable** from its case, carries it to the bomb and **pushes it into that socket**.
   - **Right socket:** it clicks in, and the socket's ring turns green.
   - **Wrong socket:** sparks, the cable pops back out, and −15 s.

### Step 8: The end

![The console after defusing](docs/screenshots/lcd_12_defused.png)

- **All four cables in:** the bomb is **DEFUSED**. The timer stops and turns green, and the LCD shows `*** DEFUSED ***`.
- **Time runs out:** the bomb goes **BOOM**, and the LCD shows it too.

After about 8 seconds the **results** show: the result, the time left and the number of mistakes. To play again, the Defuser presses **▶** on the console, or the Explorer picks **AGAIN** in the wrist menu. That goes back to the lobby, and a new game has new combinations, sequences, questions and codes.

**If the app crashes or is closed mid-game,** start it again: **RESUME** on the reading stand (or RESUME RUN in the wrist menu) continues from the same exhibit with the same time.

### Packing up

1. Close the app (or leave it in the lobby).
2. Stop the bridge with `quit` or Ctrl+C. The session's log stays in its `logs` folder.
3. Unplug the bomb console, and charge the headset and controllers.

---

## 6. The operator console

The bridge's window takes commands while the game runs. Type `help` for the list.

| Command | Does |
|---|---|
| `status` | Shows the Quest and Arduino connections and the log file |
| `pause` / `resume` | Pauses or resumes the run |
| `time +60` / `time -60` | Adds or removes time |
| `skip` | Completes the current exhibit (in the lobby: starts a run) |
| `enter` | Counts the Explorer as arrived at the current wing |
| `poke eye` | Acts as if the Explorer poked part of the current exhibit: `eye`, `R`, `B`, `G`, `Y`; on the bridge `L` or `R` steps on the live row's tile and `end` reaches the far platform; in the finale `P23` pushes cable 2 into socket III |
| `restart` | Back to the lobby |
| `lcd` | Shows what the LCD shows |
| `quiet` / `verbose` | Hides or shows the message traffic (it always goes to the log) |
| `quit` | Stops the bridge (or Ctrl+C) |

With `--virtual` there are also `press U`/`L`/`R`/`D`, `knob +64`/`knob -64`, and `unplug`/`plug` to test a disconnected console. Each session's log goes in a `logs` folder in the folder you started the bridge from (or `--logs DIR`).

---

## 7. Troubleshooting

| Problem | Fix |
|---|---|
| Wrist menu: **Laptop: X** | Is the bridge running? Are the Quest and laptop on the same Wi-Fi? Was the firewall allowed on Private networks? On shared Wi-Fi, switch to the laptop hotspot |
| Bridge: **Arduino not found** or **COMx busy** | Check the USB cable. Close the Arduino IDE or any other serial monitor (it locks the port). Device Manager → Ports should list the Arduino Uno |
| The museum doesn't appear, or the wrist menu says it's waiting for the room layout | Run **Space Setup** in the headset (§3.5), and make sure the app was allowed to use space data (Settings → Privacy → Permissions) |
| Pieces sit in the wrong place, or in furniture | Redo Space Setup with the furniture marked, then restart the app |
| No portal windows, or only one | They need free wall; a crowded room may not have space. That's expected |
| LCD shows `LINK LOST` | The bridge stopped or the laptop slept. Start the bridge again; the run resumes |
| Run paused: "Bomb console disconnected" | The USB cable was bumped. Re-seat it; the run resumes by itself |
| A button or the knob does nothing | Re-seat its Grove cable. Check `BTN_COUNT` in `Config.h` |
| The headset went to sleep mid-game | Put it back on; the run is paused while the headset is off |
| The Explorer feels unwell | **PAUSE** in the wrist menu (or `pause`) and take the headset off for a minute |
| Can't find a wing | Describe the symbol's shape, not its name. On a 4-button console, hold ▼ to see it again |
| The buzzer chirps when the bridge starts | The board was reset (for example after an upload). It goes quiet after about a second; if not, flash the firmware again (§3.4) |
| LED strip dark | Check its Grove cable on A2, and `HAS_STRIP 1` in `Config.h` |
| Tracking jumps or drifts | Turn on more room lights. If exhibits sit in the wrong place, redo Space Setup and restart the app |

---

## 8. Developing

**Tests:**

```powershell
dotnet test bridge
```

The Unity project's EditMode tests run from **Window → General → Test Runner**.

**The Bomboo menu in Unity:**
- **Setup → Configure Project for Quest / Configure Mixed Reality / Apply Known Workarounds:** project settings, safe to run again.
- **Setup → Create P2 Museum Scene:** rebuilds the game scene and all its art from code (`Editor/MuseumSceneBuilder.cs`, `Editor/Art/`).
- **Setup → Portal Windows and Lamps:** the layer, the URP render feature and the light settings the portal windows need (the scene builder runs it too).
- **Link → Fake Bomb Console:** an in-editor console and bridge, so Play mode works without the laptop bridge or the board.
- **Capture Showcase Pictures:** renders the pictures in `docs/screenshots`.
- **Build → Quest APK (dev).**

**Batch mode** (no editor window), for example rebuilding the scene:

```powershell
& "C:\Program Files\Unity\Hub\Editor\6000.3.29f1\Editor\Unity.exe" -batchmode -nographics -projectPath unity/Bomboo -buildTarget Android -executeMethod Bomboo.EditorTools.MuseumSceneBuilder.CreateMuseumScene -quit -logFile -
```

**Rebuilding the plan PDF** after editing the docs: `python tools/docs-pdf/build_pdf.py`.

