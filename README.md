# Bomboo

**A two-player escape room where a museum at night appears inside your own room, and a bomb is ticking in its Main Hall.**

One player, the **Explorer**, wears a Meta Quest 3. They see their real room through the headset's cameras (passthrough mixed reality), with a natural-history museum laid over it: display walls on the real walls, a stone bridge over a bottomless pit on the floor, arched windows looking into galleries behind the walls, and a bomb on a marble column in the middle. They walk around the room for real. There is no teleporting and no Guardian boundary.

The other player, the **Defuser**, sits at a table with the **bomb console**: an Arduino box with a small screen, a knob and buttons. It plugs into a laptop that talks to the headset over Wi-Fi. The Defuser can't see the museum, and the Explorer can't see the console, so they have to talk to each other the whole time.

Together they solve four exhibits, each of which gives the key to the next, then bring four cables from the walls and plug each into the right socket on the bomb before the timer runs out.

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
6. [Bomboo Control, the operator's app](#6-bomboo-control-the-operators-app)
7. [Troubleshooting](#7-troubleshooting)
8. [Developing](#8-developing)

---

## 1. How it works

```
 ┌──────────────── Quest 3 (the Explorer) ────────────────┐            ┌──── Laptop ────┐   USB   ┌── Bomb console ──┐
 │ Bomboo app: passthrough + the room layout (MRUK)       │   Wi-Fi    │ Bomboo Control │ ◄─────► │ Arduino Uno      │
 │ the museum, the exhibits, the timer, all the game rules│ ◄────────► │ (bridge + log) │  serial │ LCD, knob,       │
 └────────────────────────────────────────────────────────┘  TCP 7777  └────────────────┘         │ buttons, LEDs    │
                                                              UDP 7778                           └──────────────────┘
```

- **The Quest runs the whole game** as a standalone app. It reads the room you scanned in the headset's **Space Setup** (walls, doors, furniture) and fits the museum to it: each wing goes on a free stretch of real wall, the bridge on a strip of free floor, the bomb in the open, and the portal windows wherever there's wall left. Nothing is placed in front of furniture or doors, and real things hide the museum behind them: each scanned piece of furniture gets an invisible depth box, and the headset's live depth sensor hides the museum behind anything else standing in the room, chairs, people and the Explorer's own body included (the room's own walls and floor are left out of that, so wall pieces always show). Two exhibits, the Glass Wall and the Sequence, can also stand **on a table, dresser, bed or couch** when there's one with room in front of it, which keeps the floor clearer. Before a game starts, a layout check makes sure no floor piece touches a wall, furniture, the bridge or another piece.
- **The laptop runs Bomboo Control**, a Windows app with the bridge inside it. The bridge finds the Arduino on its own, answers the headset's search on the network, relays messages both ways and writes a log of every session. The app shows whether the bomb console, the headset and the game are working, says what to do when they aren't, and has the operator's tools (§6). The bridge also runs on its own as **BombooBridge**, a console program.
- **The Arduino runs the bomb console's firmware.** It draws each puzzle on the LCD, reads the knob and buttons, and judges anything timing-critical on the board itself, so Wi-Fi delay never matters.

### The look

The museum is a night-time natural-history museum: marble, brass, dark walnut and glass cases, warm lamps in a moonlit blue gloom. The real room is dimmed and desaturated so the museum's lamps stand out, and during a game **the lights go off**: the real room goes dark apart from a soft pool of light on the exhibit in play (and a dim glow around the Explorer's feet, to walk safely), so the lit exhibit is also where to go. The museum's light is **baked**: each exhibit, the Main Hall and each portal gallery gets its soft bounce light, contact shadows and the glow of its light strips, and the galleries their lamps' full light and shadows. The lamps' direct light stays live, as they switch with the game. Each exhibit stands in a damask-lined niche over a walnut dado, with a museum runner rug in front (and a larger rug under the bomb). Every model, texture and painting is made in code and is an original design. The lettering is **EB Garamond** (SIL Open Font License, its licence is `unity/Bomboo/Assets/Bomboo/Art/Fonts/EBGaramond-OFL.txt`). The headset renders the museum at the Quest 3 panel's own resolution (2100 × 2200 per eye, 4× anti-aliasing) and holds 90 fps throughout.

The sound is made in code too: a quiet theme on celesta, pad and plucked bass that changes with the game (lobby, exploring, the last minute, defused, exploded) and **grows with the run**, getting fuller and busier with each exhibit solved, and a soft room sound at each wing that only carries a few metres. Its loudness is the headset's own volume, set on the Quest itself.

Small things keep the Explorer safe and oriented: a faint gold ring on the floor marks where they stand, and when they come within 0.6 m of a piece of real furniture its outline lights amber with a small "REAL FURNITURE — mind your step" plaque above it.

### Repository layout

```
unity/Bomboo/      Unity 6.3 project: the Quest 3 app (Android, OpenXR, Meta XR SDK, MRUK, URP)
bridge/            BombooControl (the operator's Windows app), BombooBridge (the Quest ⇄ Arduino relay) and its tests
firmware/          Arduino sketches: BombooBomb/ (the game firmware), conformance.txt, probe/, tests/, spikes/
docs/              design plans, hardware notes, setup guide, screenshots, the Game Design Document
tools/             docs-pdf (builds the plan PDF), lcd-icons (LCD pixel art), lcd-preview (LCD screen pictures), release, robustness
```

How the code fits together, file by file, is in **[docs/TECHNICAL.md](docs/TECHNICAL.md)**.

---

## 2. What you need

| Item | Notes |
|---|---|
| **Meta Quest 3** and its 2 controllers | With **Developer Mode** on (needs a Meta developer account) |
| **Windows laptop** | Runs Bomboo Control; plugged into power |
| **Bomb console** | Arduino Uno + Seeed Grove Base Shield with a Grove LCD RGB Backlight (16×2, on an I2C port), two rotary knobs (ports A0 and A3), a 3-axis accelerometer for tilt (on an I2C port), 2 buttons (D6, D7), a Grove LED Bar (D8), 2 LEDs (D3, D5) and a buzzer (D4). Wiring below. The game adapts to what the board reports |
| USB cable | Arduino to laptop |
| **Wi-Fi the laptop and Quest share** | A laptop hotspot or a small travel router is best: shared or public Wi-Fi often blocks devices from talking to each other |
| **A room** | At least **3 × 3 m of free floor** (4 × 4 m is better), scanned in the headset's Space Setup **with its furniture**. Plus a table and chair for the Defuser |

### The bomb console's wiring

| Grove port | Module | Notes |
|---|---|---|
| **I2C** (any of the 4) | Grove **LCD RGB Backlight** 16×2 | An I2C module: it must go on an I2C port, never a D or A port. Addresses 0x3E (text) and 0x62 (backlight) |
| **I2C** (any free one) | Grove **3-Axis Digital Accelerometer** (MMA7660, address 0x4C) | The **tilt** control for the Trials of Maat. An I2C module: on an analog port it reads nothing. Only its tilt is used |
| **A0** | **Right knob** (rotary angle sensor) | The Safe's digit, the Sequence's direction. Its module puts the signal on the port's 2nd line, so the firmware reads pin **A1** |
| **A3** | **Left knob** (rotary angle sensor) | The Safe's slot. Not in port A1: ports A0 and A1 share pin A1, so two knobs there mix into one reading |
| **D8** | **Grove LED Bar** (10 segments) | Data on D8, clock on D9. The timing bar in the Glass Wall, the time left in play |
| **D6** | **Button 1** = ◀ | Active HIGH (the module has its own pull-down) |
| **D7** | **Button 2** = ▶ | Active HIGH |
| **D3** | **LED 1** | HIGH = on |
| **D5** | **LED 2** | HIGH = on |
| **D4** | **Buzzer** | The bomb's clock beeps and the safe's alarm. `BUZ_ENABLED 0` in `Config.h` silences it |
| *free: D2, A2 port* | *(optional) 2 more buttons* | For the ▲ ▼ of a D-pad; set `BTN_COUNT 4` and their pins in `Config.h`. Nothing needs them |

- Set the shield's **VCC switch to 5V**.
- Each Grove digital port carries two lines (Dn and Dn+1); every module above uses only one, so neighbouring ports are fine.
- **Never use the UART port (D0/D1)**: it's the USB link to the laptop.
- The board can show up on any COM port: the bridge finds it by its hello message, not by the port's number.

**No console yet?** Bomboo Control has an **on-screen bomb console** (Puzzles tab) with the buttons, the knob and the screen. Everything below works with it too.

**Software (only to build from source):**
- **Unity 6000.3.29f1** with **Android Build Support** (including OpenJDK and the Android SDK & NDK), installed through Unity Hub.
- **.NET 8 SDK**, to rebuild Bomboo Control or the bridge (just playing needs only the .NET 8 Desktop Runtime).
- **Arduino IDE 2.x**, for the firmware.
- **Git with Git LFS**: images, textures, fonts and audio are stored with LFS.
- Optional: **Meta Quest Developer Hub**, to install the app by drag and drop.

---

## 3. Setup (once)

### 3.1 Get Bomboo

**The release (the simple way).** Download `Bomboo-<version>.zip` from the repository's **Releases** page on GitHub and unzip it to a folder of its own, for example `C:\Games\Bomboo`. Nothing else needs installing on the laptop. It holds:

| File | What it is |
|---|---|
| `Bomboo Control.exe` | The operator's app, the only thing to open on the laptop (§3.3) |
| `Bomboo-<version>.apk` | The Quest app (§3.2) |
| `firmware\` | The bomb console's firmware and its check, used by Bomboo Control |
| `BombooBridge.exe` | The same bridge in a console window, for when the app can't be used (§6) |
| `Bomboo guide.pdf` | This README |

Keep the files together: Bomboo Control finds the firmware next to it.

**From source (to change the game).** Install Git with Git LFS, then:

```powershell
git lfs install
```

```powershell
git clone https://github.com/jordialfonsop/Bomboo.git
```

Build the Quest app:

1. Open `unity/Bomboo` in **Unity Hub** with Unity 6000.3.29f1. The first import takes a while.
2. In the **Bomboo** menu, run **Setup → Configure Project for Quest**. It sets the Android target, OpenXR with the Meta features, passthrough and URP for the Quest. It's safe to run again.
3. Run **Setup → Create P2 Museum Scene**. It builds the museum scene and makes it the scene the app starts in.
4. Run **Build → Quest APK (dev)**. It writes `unity/Bomboo/Builds/Bomboo-dev.apk`.

> Don't apply the Meta Project Setup Tool's fix *"Disable hand pinch detection through OVRInput"*: it crashes Unity 6.3 on startup. **Bomboo → Setup → Apply Known Workarounds** undoes it.

`Bomboo Control.exe` in the repository's top folder is the same app as in the release, and needs nothing installed. §8 explains how to make it again, and how to make a release zip.

### 3.2 Install the Quest app

1. Turn on **Developer Mode** for the headset in the **Meta Horizon** phone app (Menu → Devices → the headset → Headset settings → Developer Mode). It needs a Meta developer account, which is free.
2. Connect the Quest to the laptop by USB, and in the headset allow **USB debugging** for this computer.
3. Install the APK with **Meta Quest Developer Hub** (free from Meta: open it, pick the headset, and drag the APK onto it). Or, with Android's `adb`:

```powershell
adb install -r Bomboo-1.0.0.apk
```

The app is then in the headset's **Library → Unknown Sources** as **Bomboo**. The first time it starts it asks for permission to use your **space data** (the room layout): allow it, the museum can't be placed without it.

### 3.3 Bomboo Control

**`Bomboo Control.exe`** is the only thing to open on the laptop. Pin it to the taskbar or make a desktop shortcut to it, but leave the exe itself next to the `firmware` folder.

The first time you open it, **Windows Firewall** asks about network access: allow it on **Private networks** (or allow TCP 7777 and UDP 7778 inbound by hand). Windows may also warn that the app is from an unknown publisher (it isn't signed): choose **More info → Run anyway**.

**Mute the buzzer** (top right, always visible) silences the bomb console's buzzer at once; its lights still flash. It stays muted, even after the console reconnects or Bomboo Control restarts, until you untick it.

### 3.4 Flash the bomb console

Skip this if you play with the on-screen console, or if the board already shows `BOMBOO v2` when plugged in. **Arduino IDE 2** must be installed, with the **Arduino AVR Boards** (Tools → Board → Boards Manager): Bomboo Control uses its `arduino-cli` to upload.

1. Check `firmware/BombooBomb/Config.h` matches your board: `BTN_COUNT` (2 or 4), `HAS_STRIP` (0 or 1). `BUZ_ENABLED 0` silences the buzzer. Bomboo Control's **Bomb console** tab shows these values.
2. Unplug the buzzer's Grove cable while uploading: it can sound while the board resets.
3. Plug the board in, open Bomboo Control, go to the **Bomb console** tab, pick its port and press **Upload firmware…**. (Or upload `firmware/BombooBomb/BombooBomb.ino` from Arduino IDE 2 as an **Arduino Uno**, then close the IDE: its Serial Monitor locks the port. The Adafruit NeoPixel library is needed only with an LED strip.)
4. Press **Check the bomb console**. It talks to the board directly, goes through every screen and answer, and must end with `PASSED: all 18 checks`.

The LCD then shows `BOMBOO v2` / `WAITING FOR VR`.

### 3.5 Scan the room

In the headset: **Settings → Physical space → Space Setup**. Scan the walls and **mark the furniture** (tables, sofas, shelves, and so on), the doors and the windows. The game keeps the museum clear of everything you mark, and marked furniture hides the virtual pieces behind it. Redo the scan whenever the furniture moves.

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
| 3 | Operator | Open **Bomboo Control.exe** (the repository's top folder) | The **Bomb console** light turns green |
| 4 | Explorer | Put on the headset, stand in the middle of the room and start **Bomboo** | The room dims to night and the museum appears around it. The **Quest headset** and **Game** lights turn green |
| 5 | Operator | Read the banner across Bomboo Control | **Ready to play!** and the LCD shows `BOMBOO READY?` / `PRESS > TO START` |

When a light isn't green, its card and the banner say what to do (plug the console in, start the app on the same Wi-Fi, run Space Setup, …).

**Checklist before you start:**
- [ ] Headset and controllers charged; Space Setup done for this room
- [ ] Laptop plugged in, set not to sleep, hotspot on
- [ ] Bomb console plugged in; its check passed after any firmware change (§3.4)
- [ ] Arduino IDE closed; Bomboo Control open with all three lights green and **Ready to play!**

**First time?** Pick **Easy** in Bomboo Control (or the hand menu), and read the rules card below aloud to both players.

> **Explorer**, you're inside a museum at night. A bomb is ticking in the Main Hall. The museum's exhibits are in this room: walk to them for real. You can grab, throw and press things, but you can't see the bomb console.
>
> **Defuser**, you have the bomb console: a screen, two knobs, a tilt sensor and two buttons. You can't see the museum.
>
> First help the Explorer find the painting that hides the safe: the radar on your screen fills up as they get closer. Then the screen shows the symbol of the wing to open next; describe it, and the Explorer opens that wing with the key. Solve all four exhibits, then read the Explorer the riddle for each cable they grab: it describes the symbol on its socket.
>
> The bomb beeps as each minute passes, more often as time runs down, and ticks through the last minute. Mistakes cost time. Keep talking!

---

## 5. How to play, start to finish

### The controls

**Explorer (in the headset).** Use the controllers or bare hands.
- **Poke** buttons and gems with a fingertip (or the controller's tip).
- **Grab** with the grip button or by pinching; let go to drop or throw.
- **Walk** for real. Exhibits react when you stand at them.
- **Hand menu:** the menu button (☰) on the left controller, or the left hand's menu pinch, opens a small panel in front of you; poke its buttons with either hand, and press ☰ again to close it. On the main menu it shows **DIFFICULTY** (**EASY**, **NORMAL**, **HARD**, the chosen one in brackets) and **QUIT**. During a game it pauses the game and shows **PAUSED** with **RESUME** and **QUIT GAME** (back to the main menu).

**Defuser (on the bomb console).**
- **Right knob:** picks a digit (the Safe) or a direction (the Sequence). Its lowest point is the smallest value, its highest the largest.
- **Left knob:** picks which of the Safe's 4 slots the digit goes in.
- **Tilt sensor:** tilt it one way or the other to pick an answer in the Trials of Maat.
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

The console's buzzer keeps time too. Each time a minute passes it beeps: once in the first third of the run, twice in the second, three times in the last (the thirds follow each difficulty's full time). Through the last minute it beeps every second, faster in the last 5 s and faster still in the last 2. It's quiet while the game is paused.

![The console after a wrong answer](docs/screenshots/lcd_11_penalty.png)
 If it reaches 0:00, the bomb explodes and the run is lost.

### Step 1: The main menu and getting ready

| | |
|---|---|
| ![The main menu's title page](docs/screenshots/00_main_menu.png) | ![Getting ready: who is ready, as icons](docs/screenshots/00b_menu_ready.png) |

When the app starts, the Explorer sees only their room and the **main menu** floating in front of them: the title, **START** and **QUIT**. The museum isn't there yet. The buttons are raised brass keys that glow as a finger comes near; **push one in with a fingertip** (or the controller's tip) and it clicks at the bottom of its travel. If you turn away, the menu comes back in front of you after a moment.

1. The Explorer pokes **START**. The menu looks for the laptop and the bomb console: a laptop icon and a console icon, each with a ring while it's missing and a green tick once found, and one line saying what to do. If both are already there it goes straight on. **BACK** returns to the title.
2. On the getting-ready page, a headset icon (**YOU**) and a console icon (**DEFUSER**) show who is ready, each with a ring or a green tick. The Explorer can change the difficulty (the button cycles **EASY**, **NORMAL**, **HARD**) and then pokes **READY**.
3. The Defuser presses any button on the bomb console. The LCD shows `READY! WAIT VR..` until the Explorer is ready too.
4. The menu shows a circle icon: **the Explorer walks into the glowing circle** on the floor and faces the way its arrow points. The circle is on the free floor nearest the middle of the room, clear of every exhibit and the furniture. The game starts once they've stood in it for a moment, so everyone starts from the same place, with the Main Hall and the bomb straight ahead.

![The console in the lobby](docs/screenshots/lcd_01_lobby.png)

The menu has its own sounds (a soft click for each button, a chime as each player gets their tick) over the slow lobby theme. Then **the museum appears around the Explorer** with a rising chord. A breaker clunks and **the lights go off**. The first exhibit, the Safe, is open straight away. Every other exhibit is **locked away**: each other wall wing behind a steel roller shutter, the Egyptian bridge under steel hatches, and the bomb under a glass cover. The first **key** is inside the safe. At the end of the game the lights come back on, the menu returns, and the museum goes until the next one. **QUIT** closes the app.

![The museum with the lights off](docs/screenshots/13_lights_out.png)

### Hands, keys and locks

- **Hands.** The Explorer sees their own **hands**, not controllers: skin-toned human hands whose fingers follow the buttons and triggers. The hands are solid, so they bump the balls and the cables.
- **Grabbing.** Reach for anything you can pick up and it **blinks with a warm glow**. A small controller (4 cm) appears next to your hand with its **grip button lit**: squeeze it to grab, let go to drop or throw.
- **The key.** It lies on a surface, glowing. Grab it and it sits in your hand **pointing forward**, like a key about to go into a door; look around and **every keyhole lights up gold**. The keyhole to use is the one on the wing whose **symbol the Defuser has on the LCD**; each shutter shows the same symbol, drawn in the LCD's own pixels. Bring the key's tip to that keyhole: it slides in and a **gold clockwise arrow** lights round the keyhole. **Keep holding and twist your wrist clockwise**: the key turns with a soft click every few degrees, and at a quarter turn the lock opens, the shutter rolls up and the wing's lights come on. Let go before that and it turns back, still in the lock; pull your hand away and it comes out with you. **The wrong keyhole** won't take it (it jiggles and pops back out, red) and costs 15 s. Drop the key anywhere and it falls onto the real floor or table below (the scanned room is solid to it), where you can pick it up again; it's never lost. Your hand stays on your real hand while you hold it.
- **The next key.** Each exhibit, once solved, gives a key for the next: the Safe has the first one on its shelf inside, the Glass Wall drops one into a tray, the Prehistory case opens to show one on its cushion, and the Maat bridge has one on a small altar just past its last row. Take it and open the next wing.

### Step 2: Finding a wing

![A locked wing: the shutter with the console's symbol and its keyhole](docs/screenshots/14_locked_wing.png)

![The Maat bridge locked in its steel box, the pyramid symbol on each half](docs/screenshots/15_locked_maat.png)

![The console showing the next wing's symbol](docs/screenshots/lcd_02_nav.png)

Each of the four exhibits sits in its own **wing**, with a symbol:

| # | Wing | Symbol on the LCD | Exhibit |
|---|---|---|---|
| 1 | Renaissance Art (no alcove: its paintings hang round the room) | none: it's open from the start | The Safe |
| 2 | Natural History | an animal's **paw** | The Glass Wall |
| 3 | Prehistory | a **fossil** spiral | The Alternating Sequence |
| 4 | Ancient Egypt | a **pyramid** | The Trials of Maat |
| 5 | Main Hall | the **bomb** | The Cable Defusal |

The Safe's wing is open from the start, so the LCD goes straight to the Safe's search. After that, the LCD shows `NEXT WING:` and the symbol. The Defuser describes it (shapes, not names). The Explorer finds the shutter showing the same symbol and opens it with the key. The LCD then switches to that exhibit's puzzle.

### Step 3: The Safe (Renaissance Art)

| | |
|---|---|
| ![The digital safe found behind a painting](docs/screenshots/02_safe.png) | ![The console's radar while hunting](docs/screenshots/lcd_03b_safe_radar.png) ![The console during the Safe](docs/screenshots/lcd_03_safe.png) |

The Safe has no alcove of its own: it's just **paintings hung round the room** (4 on Easy, 5 on Normal, 6 on Hard), in different places each game, and only one has the safe behind it. They're all gilt-framed with carved corners and a damask mount, in different shapes and pictures, and each stands in its own pool of light while the Safe is being played. They prefer bare wall, may hang above low furniture such as a couch or desk, and on a crowded wall hang salon-style, one over another. Never behind anything tall, never on a locked wing's shutter or its rails, never on a cable box, and every room gets them.

1. **Find it.** The LCD shows a silent **radar**, `RADAR  far>near` over a meter that fills as the Explorer's head gets closer to the right painting. It makes no sound, so only the Defuser knows; they guide the Explorer ("warmer… colder…").
2. **Take the painting down.** The Explorer **grabs the painting** and lifts it off its hook (put it on the floor, or hang it back). Behind the right one is a steel **digital safe** with a display and no buttons.
3. **Enter the code from the console.** The safe needs a **4-digit combination**, one slot at a time in any order. The LCD shows `SAFE   SLOT 2/4` over the digit and the slots, like `[7]  3___`.
   - **The left knob** chooses the slot (min = slot 1, max = slot 4) and **the right knob** its digit (min = 0, max = 9). The safe's display follows them, the chosen slot blinking.
   - When the slot shows its right digit, **that digit turns green and underlined on the safe's display, its status lamp glows green** and it gives a soft tick. Only the Explorer can see it. The Explorer says "stop!" and **the Defuser presses ▶**. A right digit stays; a wrong one costs 15 s.
4. **Don't touch the safe.** It's alarmed: if the Explorer touches it (a hand or finger on or in front of its door), a siren sounds, the safe's red beacon flashes, the console beeps and shows `DON'T TOUCH IT!` on red, and it costs 15 s.

After four digits the display reads `OPEN`, the door swings open, and **the key is inside**.

### Step 4: The Glass Wall (Natural History)

| | |
|---|---|
| ![The glass case and the nest on top](docs/screenshots/03_glass_wall.png) | ![The console during the Glass Wall](docs/screenshots/lcd_04_glass_wall.png) |

A tall glass case stands in the wing (or on a table) with the **key inside it**, and on top a **nest** of twigs slides left and right on a brass rail. Marble balls appear on a **ball stand** on the floor nearby, always on clear floor outside the throw ring.

- **The Defuser** sees a light sweeping back and forth across the LCD and the LED Bar, with a target zone marked `[ ]`. Pressing **any button while the light is inside the zone** is a HIT, and a new ball appears on the stand. A press outside the zone is a MISS (no time lost).
- **The Explorer** grabs a ball and **lobs it into the nest**, like a basketball shot, from **any side**, as long as they let go of it **outside the glowing amber ring** of dashes round the case (90 cm from it). A ball thrown from inside the ring doesn't count, and the case says "Throw from outside the ring!". The nest moves faster on harder difficulties (a sweep every 6 s on Easy, 4 s on Normal, 2.8 s on Hard). A ball that misses **breaks** where it lands with a crack: its marble pieces scatter and roll on the floor, lie there about 5 s, then shrink away.
- Each ball in the nest rolls into the **glass tube** at the back. **3 balls** in the tube: its gate opens, the balls drop into the case, knock the key off its perch, and the key slides out into the **tray** at the front.
- The nest's opening stays wide for about **2 minutes** and narrows near the end. If it closes, a glass dome covers it, the balls in the tube vanish and the count goes back to 0.

### Step 5: The Alternating Sequence (Prehistory)

![The carved stone, the eye and the colour gems](docs/screenshots/04_sequence_monolith.png)

| | |
|---|---|
| ![The console while memorising](docs/screenshots/lcd_05_sequence_memorise.png) | ![The console during the turns](docs/screenshots/lcd_06_sequence_turn.png) ![The console's knob hint](docs/screenshots/lcd_06b_sequence_hint.png) |

A carved black stone stands in the wing (or, smaller, on a table), with arrow carvings, an "eye" gem and four colour gems (red, blue, green, yellow) on a ledge.

1. **Memorise.** The Explorer sees a sequence of **directions** carved on the stone (numbered 1, 2, 3…). The Defuser sees a sequence of **colours** on the LCD, also flashed by its backlight. Both read theirs aloud and memorise them. The stone shows only as many carvings as the difficulty needs: **3 of each on Easy, 4 on Normal, 5 on Hard**. The row of progress jewels under the carvings has one jewel per step, so 8 on Normal (4 each) and 10 on Hard.
2. **Hide.** When both are ready, the Explorer pokes **the eye**. The carvings fade and the LCD hides the colours.
3. **Take turns.** The two sequences interleave: **colour 1, direction 1, colour 2, direction 2…** Whose turn it is is always clear on both sides:
   - **Explorer's turn:** a blue `YOUR TURN` sign glows over the stone and the gems light up; the LCD says `VR'S TURN` / `WAIT...` on a blue backlight. The Defuser **calls out the colour** and the Explorer **pokes that gem**. The console's buttons do nothing.
   - **Defuser's turn:** an amber `DEFUSER'S TURN` sign, the gems go dim and do nothing; the LCD says `YOUR TURN`. The Explorer **calls out the direction** and the Defuser enters it: **turn the right knob** to the arrow and press **▶**. For 2 s of every 5 the LCD's top row reminds them: `RIGHT KNOB  >=OK`.

Acting out of turn is simply ignored. A wrong step costs 15 s and goes back to **Memorise** with the same sequences (new ones on Hard). The full chain powers the stone down, the case beside it opens, and the key is inside.

### Step 6: The Trials of Maat (Ancient Egypt)

![The bridge of Maat from the side](docs/screenshots/06_maat_bridge_side.png)

| | |
|---|---|
| ![The console browsing answers](docs/screenshots/lcd_07_maat_browse.png) | ![The console when the time runs out](docs/screenshots/lcd_08_maat_timeup.png) |

This wing is on the floor, shut under **steel floor plates** (two halves, with the pyramid symbol on each). Its keyhole is on the sandstone post touching the front of the start platform, facing it, with a large pyramid icon tilted up on top so it reads from standing height. Turned, the plates slide apart. Opened, it's a bridge of **5 rows of paired sandstone tiles** over a pit that seems sunk into your floor, with narrow stone strips between the rows, kept apart from the tiles by a gap. In each row **one tile holds and the other crumbles**.

1. **Stand on the start platform** (it pulses blue). The trial begins only then, and so does its **2-minute countdown**, shown over the question and on the LCD (`T1:59`), red in the last 20 s.
2. A question floats over the next row on a papyrus tablet (`ROW 1 OF 5` and the question). **The Explorer reads it aloud.** They don't see the answers, and nothing in the headset marks a tile.
3. **The Defuser tilts the console** to see the **two answers** on the LCD, one per tile, each with its side, **L** or **R**: tilted left shows the left tile's answer, tilted right the right one's.
4. When they agree, the Defuser tells the Explorer its side, and **the Explorer steps onto that tile** ("left" is the Explorer's left, facing along the bridge).
   - **Right tile:** it turns gold, and the next row's question appears.
   - **Wrong tile:** the floor gives way with a crash, the view flashes red, and `YOU FELL!` shows; the LCD says `FELL! RESTART`. **The whole bridge starts again from row 1, with 5 new questions** drawn at random from a pool of over 120, so you can't learn the answers. A fall costs no time, apart from the walk back.
   - **The 2 minutes run out:** `TIME'S UP!`, the LCD shows `TIME UP! RESTART`, and the trial starts again from row 1 with new questions, as after a fall. Each new attempt gets a fresh 2:00.

Crossing row 5 finishes the trial straight away: there's no walk to the far side. The pit, tiles and strips fade away, and the key lies on the floor ahead of the last row.

> Please stay safe on the bridge: it's virtual, and your real floor is flat, but don't run, and keep the real furniture in mind.

### Step 7: The Cable Defusal (Main Hall, the finale)

| | |
|---|---|
| ![A cable box on the wall, open, with its cable](docs/screenshots/09_cable_box.png) | ![The bomb's four sockets](docs/screenshots/07_bomb_sockets.png) |

| | |
|---|---|
| ![The console showing a cable's socket](docs/screenshots/lcd_10_code_clue.png) | |

The last key opens the **glass cover** over the bomb (its keyhole is on the brass post beside it). As it lifts, **four steel boxes on the walls spring open**, one beside each wing, in different places each game (always on a real wall; on a crowded wall two share a spot, one over the other), and each holds a **black cable**, its plug standing inside on a reel. The cables all look the same: nothing on them says where they go. The bomb has four sockets on top, each marked with a **symbol** (a moon, a sun, a key, a fish…), 4 drawn at random each game from 12.

1. **The Explorer takes a cable** out of its box and carries it towards the bomb. It reels out behind them like a real cable, drops to the floor and runs along it, and bumps into the room's walls and furniture and the museum's pieces (the bomb, its pedestal and lectern, the ball stand), along its whole length. Plugged in, the plug stays seated in its socket and the cable runs from it over the pedestal's edge down to the floor. **Let go of it anywhere but a socket** and it glides back into its box, reeling in.
2. The moment it's grabbed, **the LCD shows a riddle** about the symbol on its socket, e.g. `TEETH BUT I` / `NEVER BITE` (the key). Each symbol has two riddles, picked at random. Any button shows the riddles found so far again. The Explorer can hold one cable at a time.
3. **The Defuser reads the riddle out**, they work out the symbol together, and **the Explorer pushes the plug into that socket**.
   - **Right socket:** it clicks in, and the socket's ring turns green.
   - **Wrong socket:** sparks and −15 s. The cable stays in your hand; pull it away and try another socket. Dropped into a wrong socket, it pops out and glides home to its box.

### Step 8: The end

![The console after defusing](docs/screenshots/lcd_12_defused.png)

- **All four cables in:** the bomb is **DEFUSED**. The timer stops and turns green, and the LCD shows `*** DEFUSED ***`.
- **Time runs out:** the bomb goes **BOOM**, and the LCD shows it too.

After about 8 seconds a **results panel** appears in front of the Explorer: congratulations (or the bomb went off), the time left, the time played, the puzzles solved, the mistakes and the difficulty, with a **MAIN MENU** button. To play again, the Explorer pushes **MAIN MENU**, or the Defuser presses **▶** on the console.

![The results panel](docs/screenshots/00e_menu_results.png) That goes back to the lobby, and a new game has new combinations, sequences, questions and codes.

Going back to the main menu ends the game completely: the next one starts with a fresh museum.

**If the app crashes or is closed mid-game,** start it again and press **Resume the interrupted game** in Bomboo Control: it continues from the same exhibit with the same time.

### Packing up

1. Close the app (or leave it in the lobby).
2. Close Bomboo Control. The session's log stays in `%LOCALAPPDATA%\Bomboo\logs`.
3. Unplug the bomb console, and charge the headset and controllers.

---

## 6. Bomboo Control, the operator's app

![Bomboo Control](docs/screenshots/bomboo_control.png)

Keep it open while you play: closing it stops the bridge, and the game pauses until it's back. Across the top are three lights, for the **bomb console**, the **Quest headset** and the **game**, and under them a banner with the one thing to do next. A green light means that part works; an amber or red one says what's wrong under it. If a game was interrupted (the app crashed or was closed), the banner offers **Resume the interrupted game**.

- **Play:** the five puzzles with the current one lit, the time left, the mistakes and the difficulty for the next game. **Pause**/**Resume**, **+1 minute**, **−1 minute** and **Back to the lobby**. On the right, a copy of what the bomb console's screen shows.
- **Puzzles** (for testing): **Jump to a puzzle** starts a fresh game straight at one of the five, with full time and that puzzle's wing already open, ready to play (no key needed). Tick **Start at the key** first to leave the wing locked instead, with its key waiting where the puzzle before leaves it, to try the key and lock too. **Solve it** and **Skip it** finish the current puzzle and open the next one's wing straight away, so it can be played at once. **Act for the Explorer** has that puzzle's actions: lift the safe's painting or touch the safe, throw a ball into the nest, poke the eye or a colour gem, stand on the Maat's start or step on a tile, plug a cable into a socket. **Use an on-screen bomb console** swaps the real board for one in the window, with ◀ ▲ ▼ ▶ and a knob slider.
- **Bomb console:** the port, firmware, hardware and message statistics, and the firmware's settings from `Config.h`. **Check the bomb console** and **Upload firmware…** (§3.4).
- **Calibration:** each control of the bomb console (right knob, left knob, tilt sensor) with a live bar. Move it to its lowest point and press **Set min here**, then to its highest and press **Set max here**. The ends are saved on the board, so every session and every laptop uses the same ones and play never changes them. **Reset** forgets them. Do it once for a new board, or if a control stops reaching its first or last value. Uncalibrated, a knob learns its ends from use and the tilt sensor uses ±45°.
- **Log:** every message and event, live. **Open the log folder** shows the saved logs (`%LOCALAPPDATA%\Bomboo\logs`, one file a day).

### Without the app

`BombooBridge` is the same bridge as a console program, for when there's no Windows desktop:

```powershell
dotnet run --project bridge/BombooBridge
```

Add `-- --virtual` for the virtual console (the arrow keys are the buttons, `[` and `]` turn the knob), or `-- --conformance firmware/conformance.txt` to check the board. It takes commands while the game runs; type `help` for the list.

| Command | Does |
|---|---|
| `status` | Shows the Quest and Arduino connections and the log file |
| `pause` / `resume` | Pauses or resumes the run |
| `time +60` / `time -60` | Adds or removes time |
| `skip` | Completes the current exhibit (in the lobby: starts a run) |
| `solve` | Solves the current exhibit as if the players had |
| `goto 3` | Starts a fresh run straight at exhibit 1–5 |
| `diff easy` | Difficulty for the next run: `easy`, `normal` or `hard` |
| `enter` | Does the Explorer's next step: stands in the start circle, or opens the current wing with the key |
| `poke eye` | Acts as if the Explorer poked part of the current exhibit: `reveal` takes down the safe's painting and `touch` touches the safe; `hit` lobs a ball into the glass case's nest; `eye`, `R`, `B`, `G`, `Y` on the carved stone; on the bridge `start` stands on the start platform and `L` or `R` steps on the live row's tile; in the finale `G2` grabs cable 2 and `P23` pushes it into socket III |
| `restart` | Back to the lobby |
| `lcd` | Shows what the LCD shows |
| `quiet` / `verbose` | Hides or shows the message traffic (it always goes to the log) |
| `quit` | Stops the bridge (or Ctrl+C) |

With `--virtual` there are also `press U`/`L`/`R`/`D`, `knob +64`/`knob -64`, and `unplug`/`plug` to test a disconnected console. Each session's log goes in a `logs` folder in the folder you started the bridge from (or `--logs DIR`).

---

## 7. Troubleshooting

| Problem | Fix |
|---|---|
| The main menu keeps looking for the **laptop** | Is Bomboo Control open? Are the Quest and laptop on the same Wi-Fi (the app's top right shows the laptop's address)? Was the firewall allowed on Private networks? On shared Wi-Fi, switch to the laptop hotspot |
| Bomboo Control: **Can't listen on TCP 7777**, or opening it just brings another copy to the front | Another Bomboo Control or the BombooBridge console window is already open on this laptop. Use that one, or close it and press **Retry** |
| Bomb console light red: **Not found** | Check the USB cable. Close the Arduino IDE or any other serial monitor (it locks the port). Device Manager → Ports should list the Arduino Uno |
| Bomb console light amber: **The screen isn't detected** | The board can't reach the LCD on the I2C bus, and the hint under the light says what it found there instead. Plug the LCD's Grove cable into an I2C port (not a D or A port), push it fully home at both ends, and set the shield's VCC switch to 5V. The board looks for the screen every 2 s, so it appears without a restart. (Firmware from before 12 Dec 2026 only looked once, at power-on: update it from the **Bomb console** tab.) | cable |
| The museum doesn't appear, or the menu says it's waiting for the room layout | Run **Space Setup** in the headset (§3.5), and make sure the app was allowed to use space data (Settings → Privacy → Permissions) |
| Pieces sit in the wrong place, or in furniture | Redo Space Setup with the furniture marked, then restart the app. The headset's log (`adb logcat -s Unity`) has the layout check and a top-down map of the room |
| A real chair or person doesn't hide the museum | Live depth needs light: turn on more room lights. Things closer than about 20 cm to a wall count as the wall |
| No portal windows, or only one | They need free wall; a crowded room may not have space. That's expected |
| LCD shows `LINK LOST` | Bomboo Control was closed or the laptop slept. Open it again; the run resumes |
| Run paused: "Bomb console disconnected" | The USB cable was bumped. Re-seat it; the run resumes by itself |
| A button or the knob does nothing | Re-seat its Grove cable. Check `BTN_COUNT` in `Config.h` |
| The headset went to sleep mid-game | Put it back on; the run is paused while the headset is off |
| The Explorer feels unwell | **Pause** in Bomboo Control or with the hand menu (☰), and take the headset off for a minute |
| Can't find a wing | Describe the symbol's shape, not its name. On a 4-button console, hold ▼ to see it again |
| The buzzer chirps when the bridge starts | The board was reset (for example after an upload). It goes quiet after about a second; if not, flash the firmware again (§3.4) |
| LED Bar dark, stuck, or all on | Check its Grove cable is on **D8**, and `HAS_STRIP 1` in `Config.h`. Random segments before the game starts are normal: it shows them at power-up until the board sends its first frame |
| Tracking jumps or drifts | Turn on more room lights. If exhibits sit in the wrong place, redo Space Setup and restart the app |

---

## 8. Developing

**Tests:**

```powershell
dotnet test bridge
```

The bridge tests cover Bomboo Control's bridge too. To work on the app, open `bridge/BombooBridge.sln` (BombooBridge, its tests and BombooControl) or run `dotnet run --project bridge/BombooControl`. Then make `Bomboo Control.exe` in the top folder again, from the repository folder (self-contained, with its native libraries bundled, or it won't open):

```powershell
dotnet publish bridge/BombooControl -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true -p:EnableCompressionInSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -p:DebugType=none -o bridge/publish
```

```powershell
Copy-Item bridge/publish/BombooControl.exe "Bomboo Control.exe"
```

The Unity project's EditMode tests run from **Window → General → Test Runner**.

**The Bomboo menu in Unity:**
- **Setup → Configure Project for Quest / Configure Mixed Reality / Apply Known Workarounds:** project settings, safe to run again.
- **Setup → Create P2 Museum Scene:** rebuilds the game scene and all its art from code (`Editor/MuseumSceneBuilder.cs`, `Editor/Art/`).
- **Setup → Portal Windows and Lamps:** the layer, the URP render feature and the light settings the portal windows need (the scene builder runs it too).
- **Link → Fake Bomb Console:** an in-editor console and bridge, so Play mode works without the laptop bridge or the board.
- **Capture Showcase Pictures:** renders the pictures in `docs/screenshots` (`ShowcaseCapture.Capture`, `CaptureLightsOut` and `CaptureMainMenu` in batch mode). The LCD pictures come from `python tools/lcd-preview/draw_lcd.py`.
- **Build → Quest APK (dev)** and **Build → Quest APK (release)** (§ "Making a release").
- **Export Sound Previews:** saves the music and room sounds as WAV files in `unity/Bomboo/Builds/Sounds`, to listen to on the laptop. They're made in code by `Runtime/Core/AudioSynth.cs`.

**Robustness check.** `tools/robustness/soak.sh` plays one long run on the Quest against the console bridge's virtual console, and over and over unplugs the console for 8 s, kills the bridge for 12 s (as if the Wi-Fi dropped) and kills the Quest app, checking each time that the game paused, its timer stood still and it carried on (after a crash, through the saved run). Close Bomboo Control first (it uses the same ports), build the bridge, then from Git Bash:

```bash
ADB=/path/to/adb tools/robustness/soak.sh 60
```

Each check is a line in `logs/soak/report.txt`.

**Performance check on the Quest.** Launch the app with the perf flag and leave the headset where it is (no one needs to wear it):

```powershell
adb shell am start -n com.bomboo.game/com.unity3d.player.UnityPlayerGameActivity --ez bomboo.perf true
```

In the lobby, once the room is placed, the app moves its view to each exhibit, the Main Hall, each portal window and around the room for about a minute. It logs the frame rate, the CPU time, the draw calls and triangles in view, and writes them to `/sdcard/Android/data/com.bomboo.game/files/perf.txt`. The GPU time per view is in the headset's own log (`adb logcat -s VrApi`, the `App=` value). Measured with the first art pass: 90 fps in every view, at most 5.9 ms of GPU time out of the 11.1 ms a 90 Hz frame allows.

**Making a release.** From Git Bash, with Unity closed:

```bash
tools/release/make_release.sh 1.0.0
```

It runs the bridge tests, builds the release APK (`Bomboo-1.0.0.apk`, the version saved in the project), publishes Bomboo Control and the console bridge as self-contained exes (no .NET needed on the laptop), renders this README to `Bomboo guide.pdf`, and zips them with the firmware into `dist/Bomboo-1.0.0.zip`, ready to attach to a GitHub release. The APK is signed with Unity's debug key, which is all a sideloaded install needs. To sign with your own key, make one once with Java's `keytool` (it asks for the passwords; keep the file and the passwords safe, outside the repository):

```powershell
keytool -genkeypair -v -keystore C:\Keys\bomboo.keystore -alias bomboo -keyalg RSA -keysize 2048 -validity 10000
```

then set `BOMBOO_KEYSTORE` (the file's path), `BOMBOO_KEYSTORE_PASS` and `BOMBOO_KEY_PASS` before running the script. The build clears them from the project settings afterwards. A headset with the debug-signed app must uninstall it before installing one signed with your key (and the other way round), which also forgets the saved volume and any interrupted game.

**Batch mode** (no editor window), for example rebuilding the scene:

```powershell
& "C:\Program Files\Unity\Hub\Editor\6000.3.29f1\Editor\Unity.exe" -batchmode -projectPath unity/Bomboo -buildTarget Android -executeMethod Bomboo.EditorTools.MuseumSceneBuilder.CreateMuseumScene -quit -logFile -
```

Rebuilding the scene also **bakes its light** (about a minute on the GPU), so leave out `-nographics`, which turns the GPU off. Add `-noBake` to skip the bake, or rebake an open scene with **Bomboo → Setup → Bake Museum Lighting**.

**Rebuilding the plan PDF** after editing the docs: `python tools/docs-pdf/build_pdf.py`.

