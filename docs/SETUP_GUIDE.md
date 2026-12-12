# Bomboo — Setup Guide

How to set up and run Bomboo: the Quest 3 runs the game **standalone**, and the Arduino bomb console plugs into a **laptop** that relays it to the headset over Wi-Fi. This describes the finished v1.0 (IMPLEMENTATION_PLAN, P8); update it whenever a step changes during development.

---

## 1. What you need

| Item | Notes |
|---|---|
| Meta Quest 3 + 2 controllers | Charged, Developer Mode on, `Bomboo-<version>.apk` installed |
| Laptop (Windows 10 or 11) | Runs **Bomboo Control**, from the release zip `Bomboo-<version>.zip`. Plugged into power |
| The **bomb console** | Arduino Uno + Grove shield: LCD, 2 knobs, a tilt sensor, 2 buttons, LED Bar, buzzer |
| USB cable for the Arduino (1–2 m) | Into the laptop |
| Wi-Fi | **Laptop hotspot** or a small travel router. Shared Wi-Fi often blocks devices from talking to each other |
| Room | At least **3 × 3 m of free floor** (4 × 4 m is better), scanned once with the Quest's **Space Setup** (walls and furniture). Plus a table and chair for the Defuser |
| Spares | Grove cables, a spare USB cable, controller batteries |

---

## 2. One-time setup

### 2.1 Laptop
1. Download `Bomboo-<version>.zip` from the GitHub repository's **Releases** page and unzip it to a folder of its own, e.g. `C:\Games\Bomboo`. It holds `Bomboo Control.exe`, `BombooBridge.exe`, the APK, the `firmware` folder and `Bomboo guide.pdf`. Keep them together: Bomboo Control finds the firmware next to it. Nothing else needs installing (both exes carry their own .NET).
2. Open `Bomboo Control.exe` once. If Windows warns about an unknown publisher, choose **More info → Run anyway**. When **Windows Firewall** asks, allow it on **Private networks**. (Manually: allow TCP 7777 and UDP 7778 inbound.)
3. Set the power plan so the laptop **doesn't sleep** while plugged in.
4. If the Arduino IDE is installed, **close its Serial Monitor** before every session: it locks the port.

### 2.2 Headset
1. In the **Meta Horizon** phone app, turn on **Developer Mode** (needs a free Meta developer account).
2. Connect the headset to the laptop by USB, allow **USB debugging**, and install the game with **Meta Quest Developer Hub** (drag `Bomboo-<version>.apk` onto the headset), or run `adb install -r Bomboo-<version>.apk`.
3. The game appears under **Library → Unknown Sources**. On its first start, allow it to use **space data**.

### 2.3 Arduino firmware (only for a new board or after changes)
A board that shows `BOMBOO v2` when plugged in already has it: skip this.

1. Install **Arduino IDE 2.x** with the **Arduino AVR Boards**. No libraries are needed.
2. Check `firmware/BombooBomb/Config.h` matches the modules on the shield (HARDWARE §1, §6).
3. **Unplug the buzzer's Grove cable** (port D4); it sounds while the board resets during an upload.
4. In Bomboo Control's **Bomb console** tab, pick the board's port and press **Upload firmware…** (it uses the IDE's `arduino-cli`). Or open `firmware/BombooBomb/BombooBomb.ino` in the IDE, choose **Arduino Uno** and its COM port, **Upload**, and close the IDE. Plug the buzzer back in.
5. Press **Check the bomb console** in the same tab. It must end with `PASSED`. (Without the app: `BombooBridge.exe --conformance firmware/conformance.txt`.) The LCD shows `BOMBOO v2 / WAITING FOR VR` until the game starts.
6. The firmware is **silent**: `BUZ_ENABLED 0` in `Config.h` mutes the buzzer completely. Set it to 1 only when sound is wanted.

### 2.4 Network
- **Laptop hotspot (recommended):** Windows Settings → Network → Mobile hotspot → On. Connect the Quest to it (Quest Settings → Wi-Fi).
- **Router:** connect both the laptop and the Quest to it. Mark the network as **Private** on the laptop.

---

## 3. Room layout

```
   ┌──────── Explorer's area (≥ 3 × 3 m free floor, Space Setup done) ┐
   │                                                                │
   │                       ◎  start spot                            │
   │                                                                │
   └────────────────────────────────────────────────────────────────┘
                 1–2 m gap
          ┌──────────── Defuser's table ────────────┐
          │  bomb console (facing the Defuser)      │
          │  laptop (screen turned away)            │
          └─────────────────────────────────────────┘
```

- Players talk by voice, so keep them within normal speaking distance.
- The Defuser faces the Explorer and can see them.
- In the headset, run **Space Setup** for this room (Settings → Physical space → Space Setup) and include the furniture. The game places the museum from it and hides the Guardian; redo the scan if the furniture moves.

---

## 4. Starting a session (about 5 minutes)

| # | Step | You should see |
|---|---|---|
| 1 | Laptop on, hotspot on, Quest connected to it | — |
| 2 | Plug the bomb console into the laptop | LCD: `BOMBOO v2` / `WAITING FOR VR`; strip: dim amber |
| 3 | Open **Bomboo Control** | The **bomb console** light turns green |
| 4 | Explorer puts on the headset, stands on the start spot, launches **Bomboo** | The **Quest** light turns green; the banner says *Ready to play!*. In the headset: **Laptop ✓ · Bomb console ✓** |
| 5 | Explorer holds the **Meta button** to recenter | The start marker is under their feet, facing the bomb |
| 6 | Explorer pokes **START** on the main menu | The menu finds the laptop and the bomb console and shows the getting-ready page |
| 7 | Explorer pokes **READY** (after picking the difficulty); Defuser presses any button | Both ticked: the menu goes, the museum appears, the intro starts, the LCD shows the first wing's icon |

**First time?** Play **Easy**, and read the rules card (§5) aloud first.

---

## 5. Rules card (read this to the players)

> **Explorer**, you're inside a museum at night. A bomb is ticking in the Main Hall. The museum's exhibits are in this room: walk to them for real. You can grab and throw, but you can't see the bomb console.
>
> **Defuser**, you have the bomb console: a screen, two knobs, a tilt sensor, two buttons and a light bar. You can't see the museum.
>
> The screen shows a symbol for the wing to visit next. Describe it; the Explorer finds the matching wing. Solve its exhibit together, and a glass case in the Main Hall opens. Open all four, enter the codes, plug the cables into the bomb, and it's defused.
>
> Mistakes cost time. Keep talking!

---

## 6. During play (operator)

**Bomboo Control** shows where the game is and has buttons for everything an operator needs: pause and resume, ±1 minute, back to the lobby, the difficulty and the headset's volume (Play tab); jumping to, solving or skipping a puzzle and acting for the Explorer (Puzzles tab); the board's details, check and firmware upload (Bomb console tab). After a crash its banner offers **Resume the interrupted game**.

Without the app, `BombooBridge.exe` does the same job in a console window and accepts these commands:

| Command | Does |
|---|---|
| `status` | Quest and Arduino connections, messages delivered and resent, the log file |
| `pause` / `resume` | Pause the run |
| `time +60` / `time -60` | Adjust the timer |
| `skip` | Complete the current exhibit (for demos or if something breaks); in the lobby, start a run |
| `enter` | Count the Explorer as in the current wing (if they can't reach it, or tracking is off) |
| `poke eye` | Act as if the Explorer poked part of the current exhibit (testing: `eye`, `R`, `B`, `G`, `Y`; on the Maat bridge `L`/`R` steps on the live row's tile, `end` reaches the far platform; in the finale `P23` pushes cable 2 into socket III) |
| `restart` | Back to the lobby |
| `goto 3` | A fresh run straight at puzzle 3 (1–5), for testing |
| `solve` | Solve the current puzzle as if the players had |
| `diff easy` | The difficulty for the next run (`easy`, `normal`, `hard`) |
| `volume 40` | The headset's sound, 0–100 % (0 mutes it) |
| `lcd` | Shows what the LCD shows |
| `quiet` / `verbose` | Hide or show the protocol lines (they're always in the log file) |
| `quit` | Stop the bridge (or Ctrl+C) |

---

## 7. Ending a session

1. Results show in VR and on the LCD. Pick **Lobby** to play again, or close the app.
2. Close Bomboo Control (its logs are in `%LOCALAPPDATA%\Bomboo\logs`).
3. Unplug the bomb console. Charge the headset and controllers.

---

## 8. Troubleshooting

| Problem | Fix |
|---|---|
| Connection panel: **Laptop ✗** | Quest and laptop on the same network? Bomboo Control open? Firewall allowed (§2.1)? On shared Wi-Fi, switch to the laptop hotspot. Or type the laptop's IP (shown on Bomboo Control's Quest card) in the wrist menu |
| Bridge: **Arduino not found** | Check the USB cable. Close the Arduino IDE (it locks the port). Device Manager → Ports should list **Arduino Uno (COMx)** |
| Bridge: **COMx busy** | Another program has the port: close the Arduino IDE, Cura, or any serial monitor |
| LCD shows `LINK LOST` | Bomboo Control was closed or the laptop slept. Open it again; the run resumes |
| Run paused: "Bomb console disconnected" | USB cable bumped. Re-seat it; the run resumes on its own |
| Buzzer chirps when the bridge starts | The board was reset (e.g. after an upload). It goes quiet after ~1 s. If it keeps sounding, re-upload the firmware (§2.3) |
| A button or the knob doesn't react | Re-seat its Grove cable; run the self-test (◀ + ▶ at power-up) |
| LED Bar dark, stuck, or all on | Check its Grove cable is on **D8**, and `HAS_STRIP 1` in `Config.h` |
| The app crashed or was closed | Relaunch it, then **Resume the interrupted game** in Bomboo Control (or RESUME on the main menu): same exhibit, same time |
| Explorer feels unwell | Pause (wrist menu or `pause`) and take the headset off for a minute. There's no artificial movement, so it's usually the fall fade: say so before Exhibit 4 |
| Tracking jumps or drifts | Improve the room lighting. If exhibits sit in the wrong place, redo Space Setup and relaunch |
| Can't find a wing | The Defuser re-shows the icon (hold ▼). Describe shapes, not names |

---

## 9. Pre-session checklist

- [ ] Headset and controllers charged; Space Setup done for this room
- [ ] Laptop plugged in, sleep disabled, hotspot on
- [ ] Bomb console plugged in; self-test passed after any firmware change
- [ ] Arduino IDE closed; Bomboo Control open, its bomb console light green
- [ ] Quest shows **Laptop ✓ · Bomb console ✓**
