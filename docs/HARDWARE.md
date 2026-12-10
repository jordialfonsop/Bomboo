# Bomboo — Hardware & Connectivity

This document is the single source of truth for **what is physically connected** and **how every link in the chain is set up, checked and recovered**: headset ⇄ PC ⇄ Arduino ⇄ modules.

Update it whenever a module is added, moved or removed. Then update `Config.h`, the capability list and the `Grove-Current` device profile to match (§6).

---

## 1. What's connected

Probed on **10 Dec 2026** with `firmware/probe/BombooProbe`: an I2C scan, a report on every pin, and live recording while each input was pressed. The user confirmed the parts that can't be read.

**Board:** Arduino **Uno** (USB VID 2A03, PID 0043) with a **Seeed Grove Base Shield**.
- It showed up as **COM11**, but the COM number can change. The game finds the board by its `HELLO`, not by the port name (§4).

**Software on this PC:** Arduino IDE 2 (with its built-in `arduino-cli` 1.5.1), and the `arduino:avr` 1.8.6 core. No libraries are installed yet.

| Grove port | Pin | Module | Evidence | How to drive it |
|---|---|---|---|---|
| D3 | D3 | **LED 1** | Reads LOW with the pull-up on; confirmed by the user | `OUTPUT`, HIGH = on. Use `digitalWrite` only (see §3, tone vs PWM) |
| D4 | D4 | **Grove Buzzer v1.2** | Made noise while D4 was left floating; confirmed by the user. Unplugged during the probe | `OUTPUT`, **LOW = silent**, HIGH = sound. Set it LOW **first thing** in `setup()` |
| D5 | D5 | **LED 2** | Same as LED 1 | `OUTPUT`, HIGH = on. Supports PWM (fading) |
| D6 | D6 | **Button 1** | Idle LOW, HIGH while pressed (live recording) | `INPUT` (the module has its own pull-down), **active HIGH** |
| D7 | D7 | **Button 2** | Idle LOW, HIGH while pressed (live recording) | `INPUT`, **active HIGH** |
| A1 | A1 | **Rotary angle sensor** (potentiometer) | Swept the full range, 17 → 1019 | `analogRead`, smoothed |
| I2C | A4/A5 | **Grove LCD RGB Backlight** (16×2) | Moved from port D2 to an I2C port by the user; re-scan found **0x3E** (text controller) and **0x62** (RGB backlight chip, v4). 0x70 and 0x03 are extra addresses of the same backlight chip | Plain `Wire` (see `firmware/tests/test_lcd`), or Seeed's `rgb_lcd` library. Text, 8 custom glyphs, backlight colour. Backlight registers: red 0x04, green 0x03, blue 0x02 |

> The LCD was first plugged into **D2**, where it can't work: it's an I2C module, so it must go on an **I2C** port. That's why the first probe found no display.

**Free ports:** D2, D8, A0, A2, A3, and the three other I2C ports.

**Never use:** the UART port (D0/D1). That's the USB serial link to the PC.

### Grove shield rules
- **Each digital port carries two lines**, Dn (yellow) and Dn+1 (white). Single-signal modules (buttons, LEDs, buzzer, potentiometer) only use Dn, so neighbouring ports are fine.
  - **A two-signal module** (one that uses both lines) must go on a port whose Dn+1 is free. For example, port D8 uses D8 and D9.
- **Analog ports A0–A3** also work as digital pins, so a Grove button can go on A0, A2 or A3 too.
- **I2C ports** are all wired to the same SDA/SCL bus (the Uno's A4/A5 signals, which have no Grove port of their own). Plug I2C modules, like the LCD, into any of them, **never into a D or A port**.
- Set the shield's **VCC switch to 5V**. The Grove LCD and most modules expect 5 V.

---

## 2. What the game needs vs what you have

| Game need (GAME_DESIGN) | You have | Gap / suggestion |
|---|---|---|
| A display for Hands (16×2 LCD) | **Grove LCD RGB Backlight** on I2C | ✓ Custom characters work as planned, and the **RGB backlight** flashes red on a strike and green on a defuse |
| Buttons | **2** (D6, D7) | The framework runs on 2: the knob picks the mode and button 2 confirms. If your puzzles need more, add Grove buttons on **D2, D8, A0, A2 or A3** |
| A continuous input | Potentiometer on A1 | ✓ |
| Sound | Grove buzzer on D4 | ✓ Whether it can play **pitches** (`tone()`) or only beep is checked in bring-up step 5 (§7) |
| Status lights | 2 LEDs (D3, D5) | ✓ Strike lights. "Solved" can use the LCD backlight colour once there's an LCD |

**Capabilities this board reports** (§6):
```
HELLO,BOMBOO,1,BTN:2,POT:1,LED:2,BUZ,LCD:RGB        (BUZ:TONE instead of BUZ if pitches work)
```

Every part the game needs is now on the board, so Hands can play entirely on the real box (`device: "serial"`).

---

## 3. Electrical gotchas

| Gotcha | Why | Rule |
|---|---|---|
| **Buzzer sounds during reset** | For about 1 s after every reset (bootloader), all pins float, and the Grove buzzer sounds on a floating input | Unity opens the port with **DTR off**, so connecting doesn't reset the board (§4). Keep the buzzer **unplugged while uploading**. The firmware sets D4 LOW as its very first instruction |
| **Opening the serial port resets the Uno** | The Uno resets when the DTR line toggles | `SerialBombDevice` uses `DtrEnable = false`. If the board *does* reset (e.g. after an upload), wait for `HELLO` (up to 3 s) before sending anything |
| **`tone()` breaks PWM on D3 (and D11)** | `tone()` uses Timer2, which also drives PWM on those pins | LED 1 (D3) is **on/off only**. Use LED 2 (D5) for fades |
| **Buttons are active HIGH** | Grove buttons have their own pull-down resistor | Use `pinMode(INPUT)`, and pressed = HIGH. (The puzzle protocol hides this: it just sends `BTN,1,1` for "down") |
| **The Arduino IDE serial monitor holds the port** | Only one program can open a COM port at a time | Close the IDE's serial monitor before starting the game. The game shows "COM busy" if it's open |
| **A floating input reads noise** | An unplugged Grove port reads random values | Inputs come from the capability list, so the firmware only reads pins that are configured |

---

## 4. The connectivity chain

```
Quest 3 ⇄ Link (USB-C) ⇄ PC: Unity ⇄ USB serial 115200 ⇄ Uno firmware ⇄ Grove shield ⇄ modules
   [1]                        [2]                            [3]                [4]
```

| # | Link | Set up by | Health check | When it fails |
|---|---|---|---|---|
| 1 | **Quest ⇄ PC** | The Meta Horizon Link app, with the developer features on (SETUP_GUIDE §2.1) | Spikes S1/S2. At runtime, Unity watches the headset's tracking state and whether it's being worn | The round **pauses**, and Eyes sees a banner |
| 2 | **PC ⇄ Uno (USB serial)** | `SerialBombDevice`:<br>1. List the COM ports.<br>2. Open each at 115200 with **DTR off**.<br>3. Send `PING`.<br>4. Accept the port that answers `HELLO,BOMBOO,…`, and remember it in `config.json` as a hint. | `PING` at 4 Hz, so a `PONG` arrives at least every 2 s | Unity **pauses** the round and shows `Bomb disconnected`; the firmware shows `LINK LOST` (or blinks LED 1 if there's no LCD). Unity re-scans every 2 s and resumes on `HELLO` |
| 3 | **Firmware ⇄ Unity contract** | The protocol (TECHNICAL_PLAN §5) and the **capability list** in `HELLO` | On connect, Unity compares the capabilities with the `Grove-Current` profile and shows any difference in the F1 panel. `conformance.txt` passes on both the virtual and real bomb | A missing part (e.g. an unplugged cable) is drawn on the PC screen (**hybrid**, §5), or puzzles that need it are skipped |
| 4 | **Uno ⇄ modules** | `Config.h` pin map (§6) | **Self-test**: hold both buttons while the board powers up. Each LED blinks, then the buzzer chirps (only if `SELFTEST_SOUND` is 1), then button presses and dial movement are echoed over serial | Fix the wiring, then re-run the probe (`firmware/probe`) |

---

## 5. Hybrid mode (fallback: real parts + virtual parts)

The PC screen draws any part the board **doesn't** report.

- **Normally not needed:** the board now has every part, so `serial` is the default.
- **Use it when a part is missing or broken**, e.g. the LCD cable is unplugged or a module is being tested elsewhere. The game draws that part on the PC screen, facing Hands, and play continues.
- **New parts you're still designing** can also be tried this way: virtual first, real once the module arrives.
- This works because the virtual and real bombs use the same protocol and capability names (TECHNICAL_PLAN §3.3).

| `config.json` `device` | Inputs from | Outputs to |
|---|---|---|
| `virtual` | The PC screen | The PC screen and speakers |
| `serial` **(default)** | The board | The board only. Puzzles needing missing parts are skipped |
| `hybrid` | The board, plus the PC screen for anything the board lacks | The board, plus the PC screen for anything the board lacks |

---

## 6. Firmware configuration (single source: `firmware/BombooBomb/Config.h`)

```cpp
// Grove kit as probed on 2026-12-10. Change only together with HARDWARE.md §1.
#define PIN_BUZZER    4    // Grove Buzzer v1.2: HIGH = sound. Set LOW first thing in setup()
#define PIN_LED1      3    // Grove LED, digitalWrite only (tone() uses Timer2 = D3 PWM)
#define PIN_LED2      5    // Grove LED, PWM ok
#define PIN_BTN1      6    // Grove Button, active HIGH, INPUT
#define PIN_BTN2      7    // Grove Button, active HIGH, INPUT
#define PIN_POT       A1   // Grove Rotary Angle Sensor
#define HAS_LCD       1    // Grove LCD RGB Backlight on an I2C port (0x3E text, 0x62 backlight)
#define BUZ_TONE      0    // 1 if bring-up step 5 shows the buzzer plays pitches
#define SELFTEST_SOUND 0   // 0 = self-test stays silent
// HELLO is built from these flags: BTN:2,POT:1,LED:2,BUZ[:TONE],LCD:RGB
```

Unity's matching profile is `DeviceProfile` **`Grove-Current`**: 2 buttons labelled **B1/B2**, 1 knob, 2 LEDs, a buzzer, and the RGB LCD.

---

## 7. Bring-up checklist (now, quietest steps first)

Each step has its own small sketch in `firmware/tests/`.

| # | Step | Sound? | Pass |
|---|---|---|---|
| 1 | Probe: I2C scan + pin report + live recording | Silent | ✅ Done (§1) |
| 2 | `test_leds`: LED 1 and LED 2 blink in turn | Silent | Both light up |
| 3 | `test_inputs`: echo B1/B2 and the knob over serial | Silent | ✅ Already seen in the probe recording |
| 4 | `test_buzzer_beep`: **one** 100 ms beep. Only when noise is OK | 1 beep | You hear one short beep and then silence |
| 5 | `test_buzzer_tone`: 3 short notes (C, E, G), only when noise is OK | 3 notes | Different pitches → `BUZ_TONE 1`. Same pitch → beeps only |
| 6 | **Serial link (spike S5):** the Unity test scene finds the board by `HELLO` with DTR off | Silent | Round trip under 30 ms, **no reset** and no chirp on connect |
| 7 | Firmware v1 + `conformance.txt` | Silent (unless a sound test) | Passes the same script as the virtual bomb |
| 8 | Grove LCD: I2C scan | Silent | ✅ Done: 0x3E (text) and 0x62 (backlight) found |
| 9 | `test_lcd`: text on both rows, 8 custom glyphs, then the backlight cycles red, green, blue, amber | Silent | ✅ Done (10 Dec 2026): text, all 8 glyphs and all 4 colours confirmed by eye |

---

## 8. Expansion budget

| Port | Now | Can take |
|---|---|---|
| D2 | free | Button, LED, switch, sensor |
| D3 | LED 1 | — |
| D4 | Buzzer | — |
| D5 | LED 2 | — |
| D6 | Button 1 | — |
| D7 | Button 2 | — |
| D8 | free | Button, LED, a two-signal module (also uses D9) |
| A0, A2, A3 | free | Analog sensors (light, sound, a second knob), or buttons |
| I2C ×4 | 1 used: **LCD** | 3 more I2C modules (each needs its own address) |
| UART | reserved | Never use (USB serial) |

So there's room for **five more single-signal modules plus three more I2C modules**. If your puzzles need more, the next step is a Grove I/O expander on I2C, or an Arduino Mega.
