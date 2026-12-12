# Bomboo — Hardware & Connectivity

This document is the single source of truth for **what is physically connected** and **how every link in the chain is set up, checked and recovered**: Quest (standalone) ⇄ Wi-Fi ⇄ laptop bridge ⇄ Arduino ⇄ modules.

Update it whenever a module is added, moved or removed. Then update `Config.h` and the capability list to match (§6).

---

## 1. What's connected

Probed on **10 Dec 2026** with `firmware/probe/BombooProbe`: an I2C scan, a report on every pin, and live recording while each input was pressed. The user confirmed the parts that can't be read.

**Board:** Arduino **Uno** (USB VID 2A03, PID 0043) with a **Seeed Grove Base Shield**.
- It showed up as **COM11**, but the COM number can change. The laptop bridge finds the board by its `HELLO`, not by the port name (§4).

**Software on this PC:** Arduino IDE 2 (with its built-in `arduino-cli` 1.5.1), and the `arduino:avr` 1.8.6 core. No libraries are installed yet (the LED strip will need Adafruit NeoPixel).

| Grove port | Pin | Module | Evidence | How to drive it |
|---|---|---|---|---|
| D3 | D3 | **LED 1** | Reads LOW with the pull-up on; confirmed by the owner | `OUTPUT`, HIGH = on. Use `digitalWrite` only (see §3, tone vs PWM) |
| D4 | D4 | **Grove Buzzer v1.2** | Made noise while D4 was left floating; confirmed by the owner | `OUTPUT`, **LOW = silent**, HIGH = sound. Set it LOW **first thing** in `setup()`. Muted in the firmware |
| D5 | D5 | **LED 2** | Same as LED 1 | `OUTPUT`, HIGH = on. Supports PWM (fading) |
| D6 | D6 | **Button 1** = ◀ | Idle LOW, HIGH while pressed (live recording, and again 12 Dec) | `INPUT` (the module has its own pull-down), **active HIGH** |
| D7 | D7 | **Button 2** = ▶ | Same | `INPUT`, **active HIGH** |
| D8 | D8 + D9 | **Grove LED Bar v2.0** (10 single-colour segments, green to red, MY9221 driver) | Confirmed by the owner 12 Dec 2026; seen working with the firmware's demo | Data on D8 (yellow), clock on D9 (white). `Strip.h` drives it directly, no library. It can't be detected (it only receives), and at power-up it shows random segments until the first frame |
| A0 | **A1** | **Right knob** (rotary angle sensor) | 12 Dec: with only it turning, pin A1 swept 0 → 1023 and pin A0 stayed undriven (noise). Its module puts the signal on the port's 2nd line | The Safe's digit, the Sequence's direction. `PIN_KNOB_DIGIT A1` |
| A3 | A3 | **Left knob** (rotary angle sensor) | 12 Dec: swept 0 → 1023 on pin A3 | The Safe's slot. `PIN_KNOB_SLOT A3` |
| I2C | A4/A5 | **Grove 3-Axis Digital Accelerometer** (MMA7660FC, address **0x4C**) | 12 Dec: answers at 0x4C; flat it reads X 0, Y 0, Z 21 (1 g) | The Trials of Maat's tilt control (`Tilt` in `Input.h`). Only tilt counts: the more-tilted of X and Y. Its ends are calibrated in Bomboo Control (±45° until then) |
| I2C | A4/A5 | **Grove LCD RGB Backlight** (16×2) | Moved from port D2 to an I2C port by the user; re-scan found **0x3E** (text controller) and **0x62** (RGB backlight chip, v4). 0x70 and 0x03 are extra addresses of the same backlight chip | Plain `Wire` (see `firmware/tests/test_lcd`), or Seeed's `rgb_lcd` library. Text, 8 custom glyphs, backlight colour. Backlight registers: red 0x04, green 0x03, blue 0x02 |

> **Why the knobs and the tilt sensor sit where they do (12 Dec 2026).** The left knob was first in port A1, next to the right knob in port A0. Ports A0 and A1 share pin A1, and the right knob's signal is on that shared line, so both knobs fed one pin and every turn moved both readings; the left knob moved to port A3. The 3-axis sensor was first in port A2, where an I2C module only shows its two idle lines at full voltage; it moved to an I2C port.

> The LCD was first plugged into **D2**, where it can't work: it's an I2C module, so it must go on an **I2C** port. That's why the first probe found no display.
>
> **12 Dec 2026:** with the LCD on an I2C port, firmware v2 still reported no screen: it set the LCD up only once, at power-on, and gave up if any of its six set-up commands went unanswered. It now checks the LCD answers, waits for it, retries at start-up and then every 2 s while there's no screen (so a cable plugged in or re-seated later works), notices when it stops answering, and sends HELLO again when the screen comes or goes. Without a screen, HELLO lists what answers on the I2C bus (`I2C:3E+62`, or `I2C:-` for nothing), which Bomboo Control turns into a specific hint. It also drives the v5 board's backlight chip (0x30) as well as v4's (0x62); a screen whose backlight chip doesn't answer reports `LCD:TEXT`.

**Free ports:** D2, A3, and the three other I2C ports.

> **12 Dec 2026, the wiring above was confirmed by the owner.** The plan had assumed the knob on A1, no LED strip and a parts order for one; in fact the console already had the LED Bar on D8, two knobs (A0, A1) and a potentiometer on A2. The firmware now reads the potentiometer on A2 and drives the LED Bar. The board can tell you what its analog ports read: send `PINS?` and it answers `PINS,A0:<0-1023>,A1:..,A2:..,A3:..` (a port with nothing on it follows the one read before it).

**Never use:** the UART port (D0/D1). That's the USB serial link to the PC.

### Grove shield rules
- **Each digital port carries two lines**, Dn (yellow) and Dn+1 (white). Single-signal modules (buttons, LEDs, buzzer, potentiometer) only use Dn, so neighbouring ports are fine.
  - **A two-signal module** (one that uses both lines) must go on a port whose Dn+1 is free. For example, port D8 uses D8 and D9.
- **Analog ports A0–A3** also work as digital pins, so a Grove button can go on A0, A2 or A3 too.
- **I2C ports** are all wired to the same SDA/SCL bus (the Uno's A4/A5 signals, which have no Grove port of their own). Plug I2C modules, like the LCD, into any of them, **never into a D or A port**.
- Set the shield's **VCC switch to 5V**. The Grove LCD and most modules expect 5 V.

---

## 2. What the GDD needs vs what you have

| GDD needs (§3 of the GDD) | You have | What the game does |
|---|---|---|
| 16×2 LCD | ✅ Grove LCD RGB Backlight | — The RGB backlight is a bonus (GAMEPLAY_PLAN §6) |
| 1 potentiometer | ✅ Two knobs (ports A0 and A3) and a 3-axis tilt sensor (I2C) | The Safe uses both knobs (digit + slot), the Sequence the right knob, the Trials of Maat the tilt |
| **4 push buttons** | ⚠️ **2** (D6, D7) | The 2-button fallback: ◀ ▶ plus the knob (STRUCTURE_PLAN §3.4). Two more Grove Buttons on D2 and A3 would make the D-pad (`BTN_COUNT 4`); nothing needs them |
| **Addressable LED strip** | ✅ in part: a **Grove LED Bar** (10 segments, one colour each) on D8 | The Glass Wall's timing bar runs on it as well as the LCD, and in play it shows the time left. It can't show colours, so "whose turn" and the state colours stay on the LCD backlight |
| — (not in the GDD) | Grove buzzer on D4 | Muted (`BUZ_ENABLED 0`) |

**Nothing needs ordering.**

### What the LED Bar shows

| When | The bar |
|---|---|
| Power-up | One quick walk along the 10 segments |
| Lobby | A slow, dim breath |
| In play (wings, puzzles) | The time left, as a gauge that empties from 10 segments; under 60 s the lit segments pulse |
| The Glass Wall | The timing bar: the zone dim, the moving light bright; a press lights the whole bar for a hit, darkens it for a miss |
| A penalty | The whole bar blinks for a second |
| Paused, or the link is lost | Every segment dim |
| Defused / exploded | The whole bar on / flashing |

The board reports it as `STRIP:10` in its `HELLO`:
```
HELLO,BOMBOO,2,LCD:RGB,POT:1,BTN:2,STRIP:10,RAM:677
```

---

## 3. Electrical gotchas

| Gotcha | Why | Rule |
|---|---|---|
| **Buzzer sounds during reset** | For about 1 s after a reset (bootloader), pins float, and the Grove buzzer sounds | The bridge opens the port with **DTR off**, so connecting doesn't reset the board. Unplug the buzzer while uploading. The firmware sets D4 LOW first thing |
| **Opening the serial port resets the Uno** | DTR toggling resets it | `DtrEnable = false` in the bridge. After an upload, wait for `HELLO` (up to 3 s) |
| **The LED Bar is slow to listen** | Its inputs can't follow fast edges: clocked at full speed it reads every bit as 1 (the whole bar on) | `Strip.h` keeps each edge 2 µs apart, as Seeed's library does; a frame takes about 1.3 ms, with interrupts on, so the serial link loses nothing |
| **`tone()` breaks PWM on D3** | Timer2 | LED 1 (D3) on/off only |
| **Buttons are active HIGH** | Grove buttons have their own pull-down | `pinMode(INPUT)`, pressed = HIGH |
| **One program per COM port** | Windows locks the port | Close the Arduino IDE's Serial Monitor before starting the bridge. The bridge says "COM busy" if it's held |
| **I2C modules only on I2C ports** | The LCD didn't work on D2 | Never plug an I2C module into a D or A port |

---

## 4. The connectivity chain

```
Quest 3 app ⇄ Wi-Fi (TCP 7777, UDP 7778) ⇄ laptop: BombooBridge ⇄ USB serial 115200 ⇄ Uno firmware ⇄ Grove shield ⇄ modules
     [1]                                         [2]                       [3]                          [4]
```

| # | Link | Set up by | Health check | When it fails |
|---|---|---|---|---|
| 1 | **Quest ⇄ laptop** | The Quest broadcasts `BOMBOO?` on UDP 7778; the bridge answers; TCP connect on 7777 (STRUCTURE_PLAN §3) | `PING`/`PONG` at 2 Hz | Run **pauses**; the Explorer sees "Lost the laptop"; auto-reconnect |
| 2 | **Bridge ⇄ Uno** | The bridge opens each COM port at 115200 with **DTR off** and accepts the one answering `HELLO,BOMBOO,…` | `PING` at 4 Hz | `BRIDGE,ARDUINO,DOWN` → run pauses; the bridge re-scans every 2 s |
| 3 | **Protocol contract** | Protocol v2 (GAMEPLAY_PLAN §5) and the capabilities in `HELLO` | `conformance.txt` passes on the bridge's virtual Arduino and the real board; the Quest compares capabilities with the GDD profile | Missing parts → the exhibit fallbacks + a warning in the connection panel |
| 4 | **Uno ⇄ modules** | `Config.h` (§6) | **Self-test**: hold ◀+▶ at power-up: LEDs blink, the LED Bar walks, inputs are echoed over serial, the buzzer chirps only if `SELFTEST_SOUND` is 1 | Fix the cable, then re-run the probe (`firmware/probe`) |

---

## 5. Network setup (laptop)

- Laptop and Quest on **the same network** with client-to-client traffic allowed. A **laptop hotspot** or a small travel router is the most reliable choice; public or campus Wi-Fi often blocks it.
- **Windows Firewall:** allow `BombooBridge.exe` on private networks (TCP 7777 inbound, UDP 7778 inbound). Mark the network as **Private**.
- Keep the laptop **plugged in** with sleep disabled during a session: USB power saving can drop the Arduino.

---

## 6. Firmware configuration (`firmware/BombooBomb/Config.h`)

```cpp
// Grove kit probed on 2026-12-10, wiring confirmed by the owner on 2026-12-12. Change only together with HARDWARE.md.
#define PIN_BUZZER    4    // Grove Buzzer v1.2: HIGH = sound. Set LOW first thing in setup()
#define PIN_LED1      3    // digitalWrite only (tone() uses Timer2 = D3 PWM)
#define PIN_LED2      5
#define PIN_BTN_LEFT  6    // ◀  active HIGH
#define PIN_BTN_RIGHT 7    // ▶  active HIGH
#define PIN_BTN_UP    2    // ▲  only with BTN_COUNT 4
#define PIN_BTN_DOWN  A0   // ▼  only with BTN_COUNT 4
#define PIN_KNOB_DIGIT A1  // right knob (in port A0; its signal is on the port's 2nd line)
#define PIN_KNOB_SLOT A3   // left knob (port A3)
// The tilt sensor is on I2C (0x4C), read by Tilt in Input.h
#define PIN_STRIP     8    // Grove LED Bar data (D8-D13 only)
#define PIN_STRIP_CLK 9    // its clock
#define BTN_COUNT     2
#define HAS_STRIP     1    // the LED Bar
#define STRIP_LEDS    10
#define STRIP_MAX_BRIGHTNESS 200  // of 255
#define BUZ_ENABLED   0    // the buzzer stays silent (no noise); 1 = feedback sounds
// HELLO is built from these flags.
```

---

## 7. Bring-up checklist (quietest steps first)

Each step has its own small sketch in `firmware/tests/`.

| # | Step | Sound? | Pass |
|---|---|---|---|
| 1 | Probe: I2C scan + pin report + live recording | Silent | ✅ Done (§1) |
| 2 | Grove LCD: I2C scan | Silent | ✅ Done: 0x3E + 0x62 |
| 3 | `test_lcd`: text, 8 custom glyphs, backlight colours | Silent | ✅ Done (10 Dec 2026), confirmed by eye |
| 4 | `test_leds`: LED 1 and LED 2 blink in turn | Silent | Both light up |
| 5 | `test_buzzer_tone`: one beep, then 3 notes, **only when noise is OK** | Yes | Different pitches → `BUZ_TONE 1` |
| 6 | **Bridge ⇄ Arduino (spike S3)** | Silent | Found by `HELLO`, no reset or chirp, 10,000 lines without loss |
| 7 | *(optional parts)* Buttons ▲▼ on D2 and A3: run the probe, press each | Silent | Both go HIGH when pressed → `BTN_COUNT 4` |
| 8 | LED Bar on D8 | Silent | ✅ Done (12 Dec 2026): the demo's walk, breath, gauge, timing bar and full bar all seen; conformance still passes |
| 9 | Firmware v2 + `conformance.txt` | Silent | Passes the same script as the bridge's virtual Arduino |

---

## 8. Expansion budget

| Port | Use |
|---|---|
| D2 | **Free** (a ▲ button) |
| D3, D5 | LEDs 1–2 |
| D4 | Buzzer |
| D6, D7 | ◀ ▶ buttons |
| D8 (+ D9) | LED Bar |
| A0 port | Right knob (signal on pin A1) |
| A1, A2 ports | **Free**, but they share pins A1 (the right knob) and A3 (the left knob): only modules that use the port's first line only |
| A3 port | Left knob |
| I2C ×4 | 2 used (LCD, tilt sensor), 2 free |
| UART | Reserved (USB serial) |
