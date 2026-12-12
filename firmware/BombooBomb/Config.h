// Bomboo bomb console: hardware configuration (HARDWARE.md §6).
// Grove kit probed on 2026-12-10, wiring confirmed by the owner on 2026-12-12. Change only together with HARDWARE.md.
#pragma once
#include <Arduino.h>

#define FIRMWARE_VERSION "2"

#define PIN_BUZZER    4    // Grove Buzzer v1.2: HIGH = sound. Set LOW first thing in setup()
#define PIN_LED1      3    // digitalWrite only (tone() uses Timer2 = D3 PWM)
#define PIN_LED2      5
#define PIN_BTN_LEFT  6    // ◀  active HIGH (the module has its own pull-down)
#define PIN_BTN_RIGHT 7    // ▶  active HIGH
#define PIN_BTN_UP    2    // ▲  only with BTN_COUNT 4 (no such buttons fitted)
#define PIN_BTN_DOWN  A3   // ▼  only with BTN_COUNT 4
#define PIN_POT       A2   // the knob the game reads (a second knob on A0 is fitted but unused)
#define PIN_STRIP     8    // Grove LED Bar data, port D8 (must be D8-D13: Strip.h drives PORTB)
#define PIN_STRIP_CLK 9    // its clock: the same port's second line

#define BTN_COUNT     2    // the buttons on D6 and D7
#define HAS_STRIP     1    // Grove LED Bar v2.0 on D8 (reported as STRIP:<segments>)
#define STRIP_LEDS    10
#define STRIP_MAX_BRIGHTNESS 200  // of 255

// The buzzer stays silent: the owner asked for no noise. SND messages are accepted and ignored,
// and HELLO leaves BUZ out so the Quest knows. Set to 1 only when sound is wanted.
#define BUZ_ENABLED   0

#define LCD_ADDR      0x3E
#define RGB_ADDR      0x62
#define RGB_ADDR_V5   0x30      // the backlight chip on v5 boards
#define LCD_RETRY_MS  2000      // with no LCD, look for it again this often (so it can be plugged in later)

#define LINE_MAX      63          // protocol: lines < 64 bytes
#define LINK_TIMEOUT_MS 2000      // no line from the bridge for this long -> LINK LOST (the bridge pings at 4 Hz)
#define PENALTY_SHOW_MS 1000
#define RENDER_EVERY_MS 50
#define LCD_CHARS_PER_LOOP 6      // I2C writes per loop, so serial lines (and their ACKs) are never held up
