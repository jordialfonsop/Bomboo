// Exhibit 1, the Safe (GAMEPLAY_PLAN §4.1): the knob picks a digit (10 bands with hysteresis) and the board
// sends DIAL,<d> whenever it changes, so the VR dial follows at once; ▶ sends SAFE,TRY,<idx>,<d> (ignored for
// 400 ms after a try); the Quest answers SAFE,OK,<idx> / SAFE,BAD,<idx> (and PEN for the −15 s).
//   SAFE   DIGIT 2/4
//   [7]  3___  14:59
// Mirrored by bridge/BombooBridge/Relay/VirtualBoard.cs and Runtime/Net/SafeConsole.cs (the Editor's fake bridge).
#pragma once
#include "Config.h"
#include "Input.h"
#include "Lcd.h"

namespace Safe {

const uint16_t TRY_COOLDOWN_MS = 400;
const uint8_t MAX_DIGITS = 8;

uint8_t digits = 0;                 // 0 = no SAFE,START yet
char entered[MAX_DIGITS + 1] = "";
uint8_t count = 0;
int8_t tried = -1;
unsigned long lastTry = 0;
bool everTried = false;

bool done() { return digits > 0 && count >= digits; }

void sendDial() { Serial.print(F("DIAL,")); Serial.println(Dial::band); }

/// MODE,SAFE: wait for SAFE,START.
void reset() { digits = 0; count = 0; entered[0] = 0; tried = -1; }

/// SAFE,START,<n>[,<entered>]
void start(int n, const char *already) {
  digits = n < 1 ? 1 : n > MAX_DIGITS ? MAX_DIGITS : n;
  count = 0;
  while (already && already[count] >= '0' && already[count] <= '9' && count < digits) {
    entered[count] = already[count];
    count++;
  }
  entered[count] = 0;
  tried = -1;
  Dial::setBands(10);
  Dial::sync();
  sendDial();
}

/// SAFE,OK,<i> / SAFE,BAD,<i>
void result(bool ok, int index) {
  if (digits == 0 || index != count || done()) return;
  if (ok) {
    entered[count++] = '0' + (tried >= 0 ? tried : Dial::band);
    entered[count] = 0;
  }
  tried = -1;
}

void onDialChanged() { if (digits > 0) sendDial(); }

void onButton(Button b, bool pressed) {
  if (!pressed || b != BTN_R || digits == 0 || done()) return;
  unsigned long now = millis();
  if (everTried && now - lastTry < TRY_COOLDOWN_MS) return;
  everTried = true;
  lastTry = now;
  tried = Dial::band;
  Serial.print(F("SAFE,TRY,")); Serial.print(count); Serial.print(','); Serial.println(tried);
}

/// Rows for the LCD (the timer goes in at 11-15 afterwards).
void draw() {
  if (done()) Lcd::textP(0, 0, F("SAFE   OPEN!"));
  else {
    char top[17];
    snprintf(top, sizeof top, "SAFE   DIGIT %d/%d", count + 1, digits);
    Lcd::text(0, 0, top);
  }
  char row[12];
  row[0] = '['; row[1] = Dial::band >= 0 ? '0' + Dial::band : ' '; row[2] = ']'; row[3] = ' '; row[4] = ' ';
  uint8_t i = 5;
  for (uint8_t d = 0; d < digits && i < 11; d++) row[i++] = d < count ? entered[d] : '_';
  row[i] = 0;
  Lcd::text(0, 1, row);
}

}  // namespace Safe
