// Buttons (debounced edges), the two knobs and the potentiometer (smoothed, mapped to bands with hysteresis).
// GAMEPLAY_PLAN §4.1, §7. Which control each exhibit reads: HARDWARE.md §1.
#pragma once
#include "Config.h"
#include <EEPROM.h>
#include <Wire.h>

/// The Trials of Maat's tilt sensor: a Grove 3-Axis Digital Accelerometer (MMA7660FC, I2C 0x4C) in an I2C port.
/// Only its tilt counts: the axis tilted most (X or Y, whichever way it's held) gives a signed tilt, and
/// -1 g..+1 g (±90°) maps to 0-1023. The Knob that reads it uses ±TILT_RANGE (about ±45°) as its ends until it's
/// calibrated. Shaking or turning it flat changes nothing.
namespace Tilt {
const uint8_t ADDR = 0x4C;
const int8_t TILT_RANGE = 15;   // counts: the sensor gives 21.3 per g, so 15 ≈ sin 45°
const int8_t ONE_G = 21;
int raw(int t) { return (int)((long)(t + ONE_G) * 1023 / (2 * ONE_G)); }
bool present = false;

bool write(uint8_t reg, uint8_t v) {
  Wire.beginTransmission(ADDR); Wire.write(reg); Wire.write(v);
  return Wire.endTransmission() == 0;
}

void begin() {
  // Standby, 120 samples/s, active.
  present = write(0x07, 0x00) && write(0x08, 0x00) && write(0x07, 0x01);
}

/// An axis as a signed count (6-bit two's complement); bit 6 set means the sample was being updated: read again.
int8_t axis(uint8_t raw) { raw &= 0x3F; return raw & 0x20 ? (int8_t)(raw | 0xC0) : (int8_t)raw; }

/// 0-1023 from the tilt; the middle (512) when level or when the sensor doesn't answer.
int read() {
  if (!present) { begin(); if (!present) return 512; }
  for (uint8_t tries = 0; tries < 3; tries++) {
    Wire.beginTransmission(ADDR); Wire.write(0x00);
    if (Wire.endTransmission(false) != 0) { present = false; return 512; }
    if (Wire.requestFrom(ADDR, (uint8_t)2) != 2) { present = false; return 512; }
    uint8_t rx = Wire.read(), ry = Wire.read();
    if ((rx | ry) & 0x40) continue;   // alert bit: mid-update
    int8_t x = axis(rx), y = axis(ry);
    int t = abs(x) >= abs(y) ? x : y;
    if (t < -ONE_G) t = -ONE_G;
    if (t > ONE_G) t = ONE_G;
    return raw(t);
  }
  return 512;
}
}  // namespace Tilt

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

/// An analog control (a rotary knob, or the tilt sensor): smoothed, mapped from its own two ends to 0-1023, split
/// into bands with hysteresis. Its ends are either calibrated (set from Bomboo Control's Calibration tab with
/// CAL,MIN / CAL,MAX, kept in EEPROM and never changed by play) or, until then, learned from where it rests.
struct Knob {
  const char *name;
  uint8_t slot;              // its EEPROM record
  uint8_t pin;
  float smooth = -1;
  unsigned long lastSample = 0;
  int8_t band = -1;
  uint8_t bands = 10;
  int recent[5] = {0, 0, 0, 0, 0};
  uint8_t next = 0, filled = 0;
  int8_t pending = -1;
  unsigned long pendingSince = 0;
  static const uint16_t HOLD_MS = 250;
  // The ends (raw readings). lo may be above hi: a control turned the other way round.
  int lo = -1, hi = -1;
  int defLo = -1, defHi = -1;   // the ends when nothing is saved (the tilt sensor's ±45°)
  bool fixed = false;           // calibrated: never learned over
  int anchor = -1;
  unsigned long anchorSince = 0, lastSave = 0;
  bool unsaved = false;
  static const uint16_t REST_MS = 300, MIN_SPAN = 100;
  static const uint8_t EE_LEARNED = 0xB8, EE_FIXED = 0xC4;

  int (*source)() = nullptr;   // a reading other than analogRead (the tilt sensor); never learned

  Knob(const char *n, uint8_t s, uint8_t p) : name(n), slot(s), pin(p) {}
  Knob(const char *n, uint8_t s, int (*src)(), int dLo, int dHi) : name(n), slot(s), pin(0xFF), defLo(dLo), defHi(dHi), source(src) {}

  int eeAddr() const { return 16 + slot * 6; }

  void begin() {
    smooth = read();
    lo = defLo; hi = defHi;
    int a = eeAddr();
    uint8_t magic = EEPROM.read(a);
    if (magic == EE_FIXED || (magic == EE_LEARNED && !source)) {
      int l, h; EEPROM.get(a + 1, l); EEPROM.get(a + 3, h);
      if (l >= -1 && l <= 1023 && h >= -1 && h <= 1023) { lo = l; hi = h; fixed = magic == EE_FIXED; }
    }
  }

  void save(uint8_t magic) {
    int a = eeAddr();
    EEPROM.update(a, magic); EEPROM.put(a + 1, lo); EEPROM.put(a + 3, hi);
  }

  /// Calibration: the control is at its min (or max) now; that reading becomes the end, saved and fixed.
  void setEnd(bool max) {
    int v = value();
    if (max) hi = v; else lo = v;
    fixed = true; unsaved = false;
    save(EE_FIXED);
    sync();
  }

  /// Forgets the ends (CAL,RESET): back to learning (knobs) or ±45° (the tilt sensor).
  void forget() { lo = defLo; hi = defHi; fixed = false; unsaved = false; EEPROM.update(eeAddr(), 0xFF); }

  /// Where the control is between its ends, 0-1023. Until both ends are known and apart, the raw reading.
  float pos() const {
    if (lo < 0 || hi < 0 || abs(hi - lo) < MIN_SPAN) return smooth;
    float p = (smooth - lo) * 1023.0f / (hi - lo);
    return p < 0 ? 0 : p > 1023 ? 1023 : p;
  }

  /// Not calibrated yet: a reading that has held still is a place the knob can rest; widen the ends to include it.
  void learn(int m, unsigned long now) {
    if (fixed || source) return;
    if (anchor < 0 || abs(m - anchor) > 15) { anchor = m; anchorSince = now; return; }
    if (now - anchorSince < REST_MS) return;
    if (lo < 0 || hi < 0) { lo = hi = anchor; unsaved = true; }
    else if (anchor < lo - 4) { lo = anchor; unsaved = true; }
    else if (anchor > hi + 4) { hi = anchor; unsaved = true; }
    if (unsaved && now - lastSave > 2000) {   // spare the EEPROM: at most every 2 s
      save(EE_LEARNED);
      unsaved = false; lastSave = now;
    }
  }

  /// CAL,<name>,<raw>,<lo>,<hi>,<pos 0-1023>,<1 calibrated | 0>
  void report(Print &out) const {
    out.print(F("CAL,")); out.print(name); out.print(','); out.print(value()); out.print(',');
    out.print(lo); out.print(','); out.print(hi); out.print(','); out.print((int)(pos() + 0.5f)); out.print(',');
    out.println(fixed ? 1 : 0);
  }

  /// One clean reading. The ADC shares one sampling capacitor between all inputs, so a knob's first reading
  /// still carries some of the input read before it: throw that one away, then average four.
  int read() const {
    if (source) return source();
    analogRead(pin);
    delayMicroseconds(100);
    int sum = 0;
    for (uint8_t i = 0; i < 4; i++) sum += analogRead(pin);
    return (sum + 2) / 4;
  }

  /// 0-1023, exponentially smoothed (alpha 0.25, sampled every 10 ms).
  int value() const { return (int)(smooth + 0.5f); }

  /// Sets how many bands the control is split into (10 digits, n options, 4 directions or slots). Resets the band.
  void setBands(uint8_t n) { bands = n < 1 ? 1 : n; band = -1; pending = -1; }

  /// Sets the band from the position now, without hysteresis (when a mode starts using it).
  void sync() {
    float width = 1024.0f / bands;
    int8_t b = (int8_t)(pos() / width);
    band = b >= bands ? bands - 1 : b;
    pending = -1;
  }

  /// Updates the smoothing; returns true when the band changed. A knob's wiper can lose contact for a moment
  /// (the reading dips for up to ~0.1 s): the median of the last 5 samples drops short dips, and a new band
  /// only counts once it has held for HOLD_MS.
  bool update() {
    unsigned long now = millis();
    if (now - lastSample < 10) return false;
    lastSample = now;
    recent[next] = read();
    next = (next + 1) % 5;
    if (filled < 5) filled++;
    int m = median();
    learn(m, now);
    smooth += 0.3f * (m - smooth);
    float p = pos();
    float width = 1024.0f / bands;
    int8_t b = (int8_t)(p / width);
    if (b >= bands) b = bands - 1;
    if (band < 0) { band = b; return true; }
    // Hysteresis: only leave the band 20 counts past its edge, so a value never flickers.
    float edgeLo = band * width - 20, edgeHi = (band + 1) * width + 20;
    if (b == band || (p > edgeLo && p < edgeHi)) { pending = -1; return false; }
    if (b != pending) { pending = b; pendingSince = now; return false; }
    if (now - pendingSince < HOLD_MS) return false;
    band = b;
    pending = -1;
    return true;
  }

  int median() const {
    int v[5];
    for (uint8_t i = 0; i < filled; i++) v[i] = recent[i];
    for (uint8_t i = 1; i < filled; i++)
      for (uint8_t j = i; j > 0 && v[j - 1] > v[j]; j--) { int t = v[j]; v[j] = v[j - 1]; v[j - 1] = t; }
    return v[filled / 2];
  }
};

Knob DigitKnob("DIGIT", 0, PIN_KNOB_DIGIT);   // right knob (pin A1): the Safe's digit, the Sequence's direction
Knob SlotKnob("SLOT", 1, PIN_KNOB_SLOT);       // left knob (pin A3): the Safe's slot (1-4)
Knob Pot("TILT", 2, Tilt::read, Tilt::raw(-Tilt::TILT_RANGE), Tilt::raw(Tilt::TILT_RANGE));   // the Maat's answer
Knob *const KNOBS[3] = { &DigitKnob, &SlotKnob, &Pot };
