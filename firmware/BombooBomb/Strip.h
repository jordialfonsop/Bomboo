// The Grove LED Bar v2.0 (HARDWARE.md §1): 10 single-colour segments, green through to red, driven by a MY9221.
// Port D8: data on D8 (yellow), clock on D9 (white). The MY9221 takes a bit on every clock edge; 13 words of
// 16 bits make a frame (a command word, then 12 channels, of which the bar uses 10), and four data pulses with the
// clock still latch it. No library needed.
// What it shows comes from what the board already knows, so the Quest needs no extra messages:
//   - the Glass Wall (PULSE): the timing bar: the zone's segments dimly lit, the moving light bright; after a
//     press the whole bar lights for a hit or goes dark for a miss. The game is still judged on the LCD's 16
//     cells; a segment is drawn as zone only when every cell it stands for is in the zone.
//   - in play: the time left, as a gauge that empties from 10 segments to 0; under 60 s the lit segments pulse.
//   - a penalty: the whole bar blinks for a second. Paused or link lost: every segment dim.
//   - defused: the whole bar on; exploded: the whole bar flashing. Lobby: a slow breath.
// A frame is sent when it changes (at most every 20 ms) and every 500 ms anyway; one takes about 1.3 ms.
#pragma once
#include "Config.h"

#if HAS_STRIP
#if PIN_STRIP < 8 || PIN_STRIP > 13 || PIN_STRIP_CLK < 8 || PIN_STRIP_CLK > 13
#error "Strip.h drives PORTB: PIN_STRIP and PIN_STRIP_CLK must be D8-D13"
#endif

namespace Strip {

const uint8_t DATA = _BV(PIN_STRIP - 8), CLK = _BV(PIN_STRIP_CLK - 8);
const uint8_t FULL = STRIP_MAX_BRIGHTNESS, DIM = STRIP_MAX_BRIGHTNESS / 8;

uint8_t level[STRIP_LEDS];      // 0-255 per segment
uint8_t sent[STRIP_LEDS];
bool everSent = false;
unsigned long lastShow = 0;
long peakMs = 0;                // the most time seen on the clock this run: the gauge's full mark

void send16(uint16_t d) {
  for (uint8_t i = 0; i < 16; i++) {
    if (d & 0x8000) PORTB |= DATA; else PORTB &= ~DATA;
    delayMicroseconds(2);       // the module's inputs are slow: keep each edge 2 µs apart (like Seeed's library)
    PINB = CLK;                 // toggle the clock: the MY9221 reads a bit on each edge
    delayMicroseconds(2);
    d <<= 1;
  }
}

void show() {
  send16(0x0000);               // command: 8-bit greyscale
  for (uint8_t i = 0; i < STRIP_LEDS; i++) send16(level[i]);
  for (uint8_t i = STRIP_LEDS; i < 12; i++) send16(0);
  PORTB &= ~DATA;               // latch: data low a while, then four data pulses with the clock still
  delayMicroseconds(240);
  for (uint8_t i = 0; i < 4; i++) {
    PORTB |= DATA; delayMicroseconds(2);
    PORTB &= ~DATA; delayMicroseconds(2);
  }
  memcpy(sent, level, sizeof level);
  everSent = true;
}

void fill(uint8_t v) { memset(level, v, sizeof level); }

/// At power-up: one quick walk along the bar (about 0.4 s), so it's easy to see it works.
void begin() {
  digitalWrite(PIN_STRIP, LOW); pinMode(PIN_STRIP, OUTPUT);
  digitalWrite(PIN_STRIP_CLK, LOW); pinMode(PIN_STRIP_CLK, OUTPUT);
  for (uint8_t k = 0; k <= STRIP_LEDS; k++) {
    fill(0);
    if (k < STRIP_LEDS) level[k] = FULL;
    show();
    delay(40);
  }
}

/// The LCD cells a segment stands for: [first, last].
void cellsOf(uint8_t seg, uint8_t &first, uint8_t &last) {
  first = (uint8_t)((uint16_t)seg * Pulse::TRACK / STRIP_LEDS);
  last = (uint8_t)(((uint16_t)(seg + 1) * Pulse::TRACK - 1) / STRIP_LEDS);
}

/// 0-255-0 over `period` ms.
uint8_t breath(unsigned long now, uint16_t period) {
  uint16_t t = (uint16_t)((now % period) * 510UL / period);
  return t < 256 ? (uint8_t)t : (uint8_t)(510 - t);
}

void update() {
  unsigned long now = millis();
  Mode m = Screen::mode;
  bool blink = now % 400 < 200;

  if (m == M_CONNECTING || m == M_LOBBY) peakMs = 0;
  else if (Timer::valid && Timer::msLeft > peakMs) peakMs = Timer::msLeft;

  if (Screen::linkLost || m == M_PAUSE) {
    fill(DIM);
  } else if (now < Screen::penaltyUntil) {
    fill(blink ? FULL : 0);
  } else if (m == M_END) {
    fill(Screen::defused || now % 300 < 150 ? FULL : 0);
  } else if (m == M_CONNECTING) {
    fill(0);
    level[0] = DIM;
  } else if (m == M_LOBBY) {
    fill((uint8_t)((uint16_t)DIM * 2 * breath(now, 3000) / 255));
  } else if (m == M_PULSE && Pulse::configured) {
    if (now < Pulse::flashUntil) {
      fill(Pulse::flashHit ? FULL : 0);
    } else {
      int8_t cell = Pulse::shown >= 0 ? Pulse::shown : Pulse::position();
      for (uint8_t i = 0; i < STRIP_LEDS; i++) {
        uint8_t first, last;
        cellsOf(i, first, last);
        if (cell >= first && cell <= last) level[i] = FULL;                                // the light
        else if (Pulse::inZone(first) && Pulse::inZone(last)) level[i] = DIM;              // the zone
        else level[i] = 0;
      }
    }
  } else {
    // In play: the time left as a gauge.
    uint8_t lit = STRIP_LEDS;
    if (Timer::valid && peakMs > 0) {
      lit = (uint8_t)(((long long)Timer::msLeft * STRIP_LEDS + peakMs - 1) / peakMs);
      if (lit > STRIP_LEDS) lit = STRIP_LEDS;
    }
    uint8_t v = FULL;
    if (Timer::hurry() && Timer::running) v = (uint8_t)(DIM + (uint16_t)(FULL - DIM) * breath(now, 1000) / 255);
    for (uint8_t i = 0; i < STRIP_LEDS; i++) level[i] = i < lit ? v : 0;
  }

  if (everSent && (now - lastShow < 20 || (!memcmp(level, sent, sizeof level) && now - lastShow < 500))) return;
  lastShow = now;
  show();
}

}  // namespace Strip
#endif
