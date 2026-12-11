// Exhibit 2, the Glass Wall (GAMEPLAY_PLAN §4.2), LCD fallback (no strip yet): a light ping-pongs along a
// 16-cell bar on row 0; the zone is drawn [ ]. Any button judges the cell the light is drawn on (what the
// Defuser sees): PULSE,HIT inside the zone, PULSE,MISS outside, then 400 ms of lockout. The backlight flashes
// green or red for a moment. Row 1 is "HITS 1/3 GAP1:42", the gap counted down here from HITS.
//   --[ ]--#--------
//   HITS 1/3 GAP1:42
// Mirrored by bridge/BombooBridge/Relay/VirtualBoard.cs and Runtime/Net/PulseConsole.cs (the Editor's fake bridge).
#pragma once
#include "Config.h"
#include "Input.h"
#include "Lcd.h"

namespace Pulse {

const uint8_t TRACK = 16;
const uint16_t LOCKOUT_MS = 400;
const uint16_t FLASH_MS = 250;
const char LIGHT = (char)0xFF;      // the HD44780's full block

bool configured = false, running = false;
uint16_t sweepMs = 1600;
uint8_t zoneStart = 6, zoneLen = 3;
float phase = 0;                    // 0-2: out and back
unsigned long phaseAt = 0;
int8_t shown = -1;                  // the cell the light was last drawn on
uint8_t hits = 0;
int gapS = 0;
unsigned long gapAt = 0;
unsigned long lastPress = 0;
bool everPressed = false;
unsigned long flashUntil = 0;
bool flashHit = false;

int clampInt(int v, int lo, int hi) { return v < lo ? lo : v > hi ? hi : v; }

/// MODE,PULSE: wait for PULSE,START.
void reset() { configured = running = false; hits = 0; gapS = 0; shown = -1; flashUntil = 0; }

void advance() {
  unsigned long now = millis();
  if (running) {
    phase += (float)(now - phaseAt) / sweepMs;
    while (phase >= 2.0f) phase -= 2.0f;
  }
  phaseAt = now;
}

/// PULSE,START,<sweep_ms>,<zone_start>,<zone_len>
void start(int sweep, int zs, int zl) {
  sweepMs = clampInt(sweep, 200, 10000);
  zoneStart = clampInt(zs, 0, TRACK - 1);
  zoneLen = clampInt(zl, 1, TRACK - zoneStart);
  configured = running = true;
  phase = 0;
  phaseAt = millis();
  shown = -1;
}

void speed(int sweep) { advance(); sweepMs = clampInt(sweep, 200, 10000); }
void stop() { advance(); running = false; }
void setHits(int n, int gap) { hits = n; gapS = gap; gapAt = millis(); }

int gapLeft() {
  long s = gapS - (long)((millis() - gapAt) / 1000);
  return s < 0 ? 0 : (int)s;
}

int8_t position() {
  advance();
  float p = phase < 1.0f ? phase : 2.0f - phase;
  return (int8_t)(p * (TRACK - 1) + 0.5f);
}

bool inZone(int8_t c) { return c >= zoneStart && c < zoneStart + zoneLen; }

void onButton(Button b, bool pressed) {
  if (!pressed || !running) return;
  unsigned long now = millis();
  if (everPressed && now - lastPress < LOCKOUT_MS) return;
  everPressed = true;
  lastPress = now;
  int8_t at = shown >= 0 ? shown : position();
  flashHit = inZone(at);
  flashUntil = now + FLASH_MS;
  Serial.println(flashHit ? F("PULSE,HIT") : F("PULSE,MISS"));
}

/// Overrides the backlight for a moment after a press.
void flash(uint8_t &r, uint8_t &g, uint8_t &b) {
  if (millis() >= flashUntil) return;
  if (flashHit) { r = 0; g = 255; b = 0; } else { r = 255; g = 0; b = 0; }
}

void draw() {
  if (running) {
    char bar[TRACK + 1];
    for (uint8_t c = 0; c < TRACK; c++) {
      if (!inZone(c)) bar[c] = '-';
      else if (zoneLen == 1) bar[c] = '|';
      else if (c == zoneStart) bar[c] = '[';
      else if (c == zoneStart + zoneLen - 1) bar[c] = ']';
      else bar[c] = ' ';
    }
    shown = position();
    bar[shown] = LIGHT;
    bar[TRACK] = 0;
    Lcd::text(0, 0, bar);
  } else if (hits >= 3) {
    Lcd::textP(0, 0, F("GLASS IS OPEN!"));
  } else {
    Lcd::textP(0, 0, F("GAP CLOSED. WAIT"));
  }
  char row[17];
  int g = gapLeft();
  snprintf(row, sizeof row, "HITS %d/3 GAP%d:%02d", hits, g / 60, g % 60);
  Lcd::text(0, 1, row);
}

}  // namespace Pulse
