// Buttons (debounced edges) and the knob (smoothed, mapped to bands with hysteresis). GAMEPLAY_PLAN §4.1, §7.
#pragma once
#include "Config.h"

enum Button : uint8_t { BTN_U, BTN_L, BTN_R, BTN_D, BTN_NONE };
const char BUTTON_CHAR[4] = { 'U', 'L', 'R', 'D' };

namespace Buttons {

const uint8_t PINS[4] = { PIN_BTN_UP, PIN_BTN_LEFT, PIN_BTN_RIGHT, PIN_BTN_DOWN };
const uint8_t DEBOUNCE_MS = 20;

bool present[4] = { BTN_COUNT >= 4, true, true, BTN_COUNT >= 4 };
bool down[4];
bool raw[4];
unsigned long changedAt[4];
unsigned long downAt[4];

void begin() {
  for (uint8_t i = 0; i < 4; i++) if (present[i]) pinMode(PINS[i], INPUT);
}

bool isDown(Button b) { return down[b]; }
unsigned long heldMs(Button b) { return down[b] ? millis() - downAt[b] : 0; }

/// Calls onEdge(button, pressed) for every debounced change.
template <typename F>
void update(F onEdge) {
  unsigned long now = millis();
  for (uint8_t i = 0; i < 4; i++) {
    if (!present[i]) continue;
    bool r = digitalRead(PINS[i]) == HIGH;
    if (r != raw[i]) { raw[i] = r; changedAt[i] = now; }
    if (r != down[i] && now - changedAt[i] >= DEBOUNCE_MS) {
      down[i] = r;
      if (r) downAt[i] = now;
      onEdge((Button)i, r);
    }
  }
}

}  // namespace Buttons

namespace Dial {

float smooth = -1;
unsigned long lastSample = 0;
int8_t band = -1;
uint8_t bands = 10;

void begin() { smooth = analogRead(PIN_POT); }

/// 0-1023, exponentially smoothed (alpha 0.3, sampled every 10 ms).
int value() { return (int)(smooth + 0.5f); }

/// Sets how many bands the knob is split into (10 digits, n options, 4 directions). Resets the band.
void setBands(uint8_t n) { bands = n < 1 ? 1 : n; band = -1; }

/// Sets the band from the knob's position now, without hysteresis (when a mode starts using the knob).
void sync() {
  float width = 1024.0f / bands;
  int8_t b = (int8_t)(smooth / width);
  band = b >= bands ? bands - 1 : b;
}

/// Updates the smoothing; returns true when the band under the knob changed.
bool update() {
  unsigned long now = millis();
  if (now - lastSample < 10) return false;
  lastSample = now;
  smooth += 0.3f * (analogRead(PIN_POT) - smooth);
  float width = 1024.0f / bands;
  int8_t b = (int8_t)(smooth / width);
  if (b >= bands) b = bands - 1;
  if (band < 0) { band = b; return true; }
  if (b == band) return false;
  // Hysteresis: only leave the band 12 counts past its edge, so a value never flickers.
  float lo = band * width - 12, hi = (band + 1) * width + 12;
  if (smooth > lo && smooth < hi) return false;
  band = b;
  return true;
}

}  // namespace Dial
