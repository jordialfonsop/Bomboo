// Exhibit 1, the Safe (GAMEPLAY_PLAN §4.1): two knobs. The right knob picks the digit (10 bands with hysteresis),
// the left knob picks which of the slots it goes in (one band per slot). Pins in Config.h. The board sends DIAL,<d> and SLOT,<s>
// whenever they change, so the VR dial and the slot marker follow at once; ▶ sends SAFE,TRY,<slot>,<d> (ignored
// for 400 ms after a try, and for a slot already solved). The Quest answers SAFE,OK,<slot> / SAFE,BAD,<slot>
// (and PEN for the −15 s). Slots can be solved in any order.
//   SAFE   SLOT 2/4        (row 0 names the slot knob A1 is on)
//   [7]  3_1_  14:59
// Mirrored by bridge/BombooBridge/Relay/VirtualBoard.cs and Runtime/Net/SafeConsole.cs (the Editor's fake bridge).
#pragma once
#include "Config.h"
#include "Input.h"
#include "Lcd.h"

namespace Safe {

const uint16_t TRY_COOLDOWN_MS = 400;
const uint8_t MAX_DIGITS = 8;

uint8_t digits = 0;                 // 0 = no SAFE,START yet
char entered[MAX_DIGITS + 1] = "";  // per slot: the digit, or '_'
uint8_t count = 0;                  // slots solved
int8_t triedSlot = -1, triedDigit = -1;
unsigned long lastTry = 0;
bool everTried = false;

bool done() { return digits > 0 && count >= digits; }
int8_t slot() { return SlotKnob.band < 0 ? 0 : SlotKnob.band >= digits ? digits - 1 : SlotKnob.band; }
int8_t digit() { return DigitKnob.band; }

void sendDial() { Serial.print(F("DIAL,")); Serial.println(digit()); }
void sendSlot() { Serial.print(F("SLOT,")); Serial.println(slot()); }

/// MODE,SAFE: wait for SAFE,START.
void reset() { digits = 0; count = 0; entered[0] = 0; triedSlot = triedDigit = -1; }

/// SAFE,START,<n>[,<entered>]: <entered> has a digit or '_' per slot (a plain "37" fills the first slots).
void start(int n, const char *already) {
  digits = n < 1 ? 1 : n > MAX_DIGITS ? MAX_DIGITS : n;
  count = 0;
  bool more = already != nullptr;
  for (uint8_t i = 0; i < digits; i++) {
    char c = more ? already[i] : 0;
    if (!c) more = false;
    if (c >= '0' && c <= '9') { entered[i] = c; count++; } else entered[i] = '_';
  }
  entered[digits] = 0;
  triedSlot = triedDigit = -1;
  DigitKnob.setBands(10);
  DigitKnob.sync();
  SlotKnob.setBands(digits);
  SlotKnob.sync();
  sendDial();
  sendSlot();
}

/// SAFE,OK,<slot> / SAFE,BAD,<slot>
void result(bool ok, int s) {
  if (digits == 0 || s < 0 || s >= digits || entered[s] != '_') return;
  if (ok) {
    entered[s] = '0' + (s == triedSlot && triedDigit >= 0 ? triedDigit : digit());
    count++;
  }
  if (s == triedSlot) triedSlot = triedDigit = -1;
}

void onKnob(Knob *k) {
  if (digits == 0) return;
  if (k == &DigitKnob) sendDial();
  else if (k == &SlotKnob) sendSlot();
}

void onButton(Button b, bool pressed) {
  if (!pressed || b != BTN_R || digits == 0 || done() || digit() < 0) return;
  int8_t s = slot();
  if (entered[s] != '_') return;    // that slot is already open
  unsigned long now = millis();
  if (everTried && now - lastTry < TRY_COOLDOWN_MS) return;
  everTried = true;
  lastTry = now;
  triedSlot = s;
  triedDigit = digit();
  Serial.print(F("SAFE,TRY,")); Serial.print(s); Serial.print(','); Serial.println(triedDigit);
}

/// Rows for the LCD (the timer goes in at 11-15 afterwards).
void draw() {
  int8_t s = slot();
  if (done()) Lcd::textP(0, 0, F("SAFE   OPEN!"));
  else {
    char top[17];
    snprintf(top, sizeof top, "SAFE   SLOT %d/%d", s + 1, digits);
    Lcd::text(0, 0, top);
  }
  char row[12];
  row[0] = '['; row[1] = digit() >= 0 ? '0' + digit() : ' '; row[2] = ']'; row[3] = ' '; row[4] = ' ';
  uint8_t i = 5;
  for (uint8_t d = 0; d < digits && i < 11; d++) row[i++] = entered[d];
  row[i] = 0;
  Lcd::text(0, 1, row);
}

}  // namespace Safe
