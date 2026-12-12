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
| D3 | D3 | **LED 1** | Reads LOW with the pull-up on; confirmed by the user | `OUTPUT`, HIGH = on. Use `digitalWrite` only (see §3, tone vs PWM) |
| D4 | D4 | **Grove Buzzer v1.2** | Made noise while D4 was left floating; confirmed by the user. Unplugged during the probe | `OUTPUT`, **LOW = silent**, HIGH = sound. Set it LOW **first thing** in `setup()` |
| D5 | D5 | **LED 2** | Same as LED 1 | `OUTPUT`, HIGH = on. Supports PWM (fading) |
| D6 | D6 | **Button 1** | Idle LOW, HIGH while pressed (live recording) | `INPUT` (the module has its own pull-down), **active HIGH** |
| D7 | D7 | **Button 2** | Idle LOW, HIGH while pressed (live recording) | `INPUT`, **active HIGH** |
| A1 | A1 | **Rotary angle sensor** (potentiometer) | Swept the full range, 17 → 1019 | `analogRead`, smoothed |
| I2C | A4/A5 | **Grove LCD RGB Backlight** (16×2) | Moved from port D2 to an I2C port by the user; re-scan found **0x3E** (text controller) and **0x62** (RGB backlight chip, v4). 0x70 and 0x03 are extra addresses of the same backlight chip | Plain `Wire` (see `firmware/tests/test_lcd`), or Seeed's `rgb_lcd` library. Text, 8 custom glyphs, backlight colour. Backlight registers: red 0x04, green 0x03, blue 0x02 |

> The LCD was first plugged into **D2**, where it can't work: it's an I2C module, so it must go on an **I2C** port. That's why the first probe found no display.
>
> **12 Dec 2026:** with the LCD on an I2C port, firmware v2 still reported no screen: it set the LCD up only once, at power-on, and gave up if any of its six set-up commands went unanswered. It now checks the LCD answers, waits for it, retries at start-up and then every 2 s while there's no screen (so a cable plugged in or re-seated later works), notices when it stops answering, and sends HELLO again when the screen comes or goes. Without a screen, HELLO lists what answers on the I2C bus (`I2C:3E+62`, or `I2C:-` for nothing), which Bomboo Control turns into a specific hint. It also drives the v5 board's backlight chip (0x30) as well as v4's (0x62); a screen whose backlight chip doesn't answer reports `LCD:TEXT`.

**Free ports:** D2, D8, A0, A2, A3, and the three other I2C ports.

**Never use:** the UART port (D0/D1). That's the USB serial link to the PC.

### Grove shield rules
- **Each digital port carries two lines**, Dn (yellow) and Dn+1 (white). Single-signal modules (buttons, LEDs, buzzer, potentiometer) only use Dn, so neighbouring ports are fine.
  - **A two-signal module** (one that uses both lines) must go on a port whose Dn+1 is free. For example, port D8 uses D8 and D9.
- **Analog ports A0–A3** also work as digital pins, so a Grove button can go on A0, A2 or A3 too.
- **I2C ports** are all wired to the same SDA/SCL bus (the Uno's A4/A5 signals, which have no Grove port of their own). Plug I2C modules, like the LCD, into any of them, **never into a D or A port**.
- Set the shield's **VCC switch to 5V**. The Grove LCD and most modules expect 5 V.

---

## 2. What the GDD needs vs what you have

| GDD needs (§3 of the GDD) | You have | Action |
|---|---|---|
| 16×2 LCD | ✅ Grove LCD RGB Backlight | — The RGB backlight is a bonus (GAMEPLAY_PLAN §6) |
| 1 potentiometer | ✅ Rotary angle sensor on A1 | — |
| **4 push buttons** | ⚠️ **2** (D6, D7) | **Buy 2 Grove Buttons** → ports **D2** and **D8** |
| **Addressable LED strip** | ❌ (2 single LEDs on D3, D5) | **Buy a Grove WS2813 RGB LED Strip, 30 LEDs / 1 m** → port **A2** |
| — (not in the GDD) | Grove buzzer on D4 | Used for feedback sounds |

**Shopping list:** 2 × Grove Button, 1 × Grove WS2813 RGB LED Strip (30 LEDs, 1 m), and a few spare Grove cables. Until they arrive, every exhibit runs on its fallback (STRUCTURE_PLAN §3.4).

### Planned layout once the parts arrive

| Grove port | Pin | Module | Role |
|---|---|---|---|
| D2 | D2 | Button (new) | **▲ UP** |
| D3 | D3 | LED 1 | Status (turn indicator when there's no strip) |
| D4 | D4 | Buzzer | Feedback sounds |
| D5 | D5 | LED 2 | Status |
| D6 | D6 | Button 1 | **◀ LEFT** (also "delete" in code entry) |
| D7 | D7 | Button 2 | **▶ RIGHT** (confirm / submit) |
| D8 | D8 | Button (new) | **▼ DOWN** (hold = show the NAV icon again) |
| A1 | A1 | Knob | Digits, options, directions (fallback) |
| A2 | A2 | **LED strip** data | Timing bar, turn colours, status |
| I2C | A4/A5 | LCD RGB | Everything on screen |

Mount the 4 buttons as a **D-pad** (▲ on top, ◀ ▶ either side, ▼ below) with arrow labels, and the knob to the side.

**Capabilities after the upgrade:**
```
HELLO,BOMBOO,2,LCD:RGB,POT:1,BTN:4,STRIP:30,LED:2,BUZ
```
Today the board reports `BTN:2` and no `STRIP`, which turns the fallbacks on.

---

## 3. Electrical gotchas

| Gotcha | Why | Rule |
|---|---|---|
| **Buzzer sounds during reset** | For about 1 s after a reset (bootloader), pins float, and the Grove buzzer sounds | The bridge opens the port with **DTR off**, so connecting doesn't reset the board. Unplug the buzzer while uploading. The firmware sets D4 LOW first thing |
| **Opening the serial port resets the Uno** | DTR toggling resets it | `DtrEnable = false` in the bridge. After an upload, wait for `HELLO` (up to 3 s) |
| **The LED strip can make the Uno lose incoming serial bytes** | Writing to WS2812/WS2813 LEDs disables interrupts for ~30 µs per LED (≈ 0.9 ms for 30); bytes arriving then can be dropped | **ACK + resend** on every PC→Arduino line (GAMEPLAY_PLAN §5); refresh the strip at most 60 times a second, and only when it changed |
| **Strip power** | Each LED draws up to 60 mA at full white; 30 LEDs = 1.8 A, but USB gives ≤ 500 mA | Firmware caps brightness at **25 %** and limits the total to **≤ 300 mA** (it scales down any frame that would exceed it). Never full white. For a longer or brighter strip, use a separate 5 V supply with a shared GND |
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
| 4 | **Uno ⇄ modules** | `Config.h` (§6) | **Self-test**: hold ◀+▶ at power-up: LEDs blink, the strip runs a rainbow at low brightness, inputs are echoed over serial, the buzzer chirps only if `SELFTEST_SOUND` is 1 | Fix the cable, then re-run the probe (`firmware/probe`) |

---

## 5. Network setup (laptop)

- Laptop and Quest on **the same network** with client-to-client traffic allowed. A **laptop hotspot** or a small travel router is the most reliable choice; public or campus Wi-Fi often blocks it.
- **Windows Firewall:** allow `BombooBridge.exe` on private networks (TCP 7777 inbound, UDP 7778 inbound). Mark the network as **Private**.
- Keep the laptop **plugged in** with sleep disabled during a session: USB power saving can drop the Arduino.

---

## 6. Firmware configuration (`firmware/BombooBomb/Config.h`)

```cpp
// Grove kit probed on 2026-12-10 + the planned upgrade (§2). Change only together with HARDWARE.md.
#define PIN_BUZZER    4    // Grove Buzzer v1.2: HIGH = sound. Set LOW first thing in setup()
#define PIN_LED1      3    // digitalWrite only (tone() uses Timer2 = D3 PWM)
#define PIN_LED2      5
#define PIN_BTN_LEFT  6    // ◀  active HIGH
#define PIN_BTN_RIGHT 7    // ▶  active HIGH
#define PIN_BTN_UP    2    // ▲  new button
#define PIN_BTN_DOWN  8    // ▼  new button
#define PIN_POT       A1
#define PIN_STRIP     A2   // WS2813 data
#define BTN_COUNT     2    // 4 once the new buttons are plugged in
#define HAS_STRIP     0    // 1 once the strip is plugged in
#define STRIP_LEDS    30
#define STRIP_MAX_BRIGHTNESS 64   // 25 %
#define STRIP_MAX_MA  300
#define BUZ_TONE      0    // 1 if bring-up step 5 shows the buzzer plays pitches
#define SELFTEST_SOUND 0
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
| 7 | *(new parts)* Buttons ▲▼: run the probe, press each | Silent | D2 and D8 go HIGH when pressed → `BTN_COUNT 4` |
| 8 | *(new parts)* `test_strip`: rainbow at 25 %, then the pulse pattern, while the PC sends 20 lines/s (spike S6) | Silent | Smooth animation, every line ACKed, current within budget → `HAS_STRIP 1` |
| 9 | Firmware v2 + `conformance.txt` | Silent | Passes the same script as the bridge's virtual Arduino |

---

## 8. Expansion budget (after the upgrade)

| Port | Use |
|---|---|
| D2 | ▲ button |
| D3, D5 | LEDs 1–2 |
| D4 | Buzzer |
| D6, D7 | ◀ ▶ buttons |
| D8 | ▼ button |
| A1 | Knob |
| A2 | LED strip |
| **A0, A3** | **Free** (one sensor or button each) |
| I2C ×4 | 1 used (LCD), 3 free |
| UART | Reserved (USB serial) |
