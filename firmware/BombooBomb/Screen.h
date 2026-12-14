// The mode handlers: what the LCD and backlight show in each mode, and what the inputs do there
// (GAMEPLAY_PLAN §1, §6, VISUALS_PLAN §9). The exhibits' own screens and input logic arrive with P4;
// until then each exhibit mode shows its name, and the Quest's placeholder exhibit reads ◀ / ▶ itself.
// Keep in step with bridge/BombooBridge/Relay/VirtualBoard.cs (firmware/conformance.txt checks both).
#pragma once
#include "Config.h"
#include "Icons.h"
#include "Input.h"
#include "Lcd.h"
#include "ModeCode.h"
#include "ModePulse.h"
#include "ModeQuiz.h"
#include "ModeSafe.h"
#include "ModeSeq.h"
#include "Timer.h"

enum Mode : uint8_t { M_CONNECTING, M_LOBBY, M_NAV, M_SAFE, M_PULSE, M_SEQ, M_QUIZ, M_CODE, M_END, M_PAUSE, M_COUNT };
const char MODE_NAMES[M_COUNT][11] PROGMEM = {
  "CONNECTING", "LOBBY", "NAV", "SAFE", "PULSE", "SEQ", "QUIZ", "CODE", "END", "PAUSE"
};
// The exhibit modes' titles before their START message (the Safe waits on its title).
const char EXHIBIT_TITLES[5][17] PROGMEM = { "THE SAFE", "THE GLASS WALL", "THE SEQUENCE", "TRIALS OF MAAT", "CABLE DEFUSAL" };

namespace Screen {

Mode mode = M_CONNECTING;
int8_t navIcon = -1;
bool lobbyPressed = false;
bool defused = false;            // END: DEFUSED or EXPLODED
unsigned long penaltyUntil = 0;
int penaltySeconds = 0;
bool linkLost = false;
bool blOverride = false;
uint8_t bl[3];

int8_t parseMode(const char *s) {
  char name[11];
  for (uint8_t i = 0; i < M_COUNT; i++) {
    strcpy_P(name, MODE_NAMES[i]);
    if (!strcmp(s, name)) return i;
  }
  return -1;
}

int8_t parseIcon(const char *s) {
  for (uint8_t i = 0; i < ICON_COUNT; i++) if (!strcmp(s, ICON_NAMES[i])) return i;
  return -1;
}

void setMode(Mode m) {
  mode = m;
  blOverride = false;
  penaltyUntil = 0;   // a new screen ends a penalty flash
  if (m == M_LOBBY) { lobbyPressed = false; Timer::reset(); navIcon = -1; }
  if (m == M_PAUSE) Timer::stop();
  Safe::reset();                      // any new screen: the radar and the alarm stop (and SAFE starts fresh)
  if (m == M_PULSE) Pulse::reset();
  if (m == M_SEQ) Seq::reset();
  if (m == M_QUIZ) Quiz::reset();
  if (m == M_CODE) Code::reset();
}

void showNav(int8_t icon) {
  navIcon = icon;
  if (icon >= 0) Lcd::loadGlyphs(icon, ICON_GLYPHS[icon]);
}

void penalty(int seconds) {
  penaltySeconds = seconds;
  penaltyUntil = millis() + PENALTY_SHOW_MS;
}

void end(bool wasDefused, long msLeft) {
  defused = wasDefused;
  Timer::sync(msLeft);
  Timer::stop();
  setMode(M_END);
}

void setBacklight(uint8_t r, uint8_t g, uint8_t b) { blOverride = true; bl[0] = r; bl[1] = g; bl[2] = b; }

void onButton(Button b, bool pressed) {
  if (mode == M_LOBBY && pressed) lobbyPressed = true;
  if (mode == M_SAFE) Safe::onButton(b, pressed);
  if (mode == M_PULSE) Pulse::onButton(b, pressed);
  if (mode == M_SEQ) Seq::onButton(b, pressed);
  if (mode == M_CODE) Code::onButton(b, pressed);
}

void onKnob(Knob *k) {
  if (mode == M_SAFE) Safe::onKnob(k);
  if (mode == M_QUIZ && k == &Pot) Quiz::onPot();
}

// ---------- Drawing ----------

void drawIcon() {
  if (navIcon < 0) return;
  Lcd::loadGlyphs(navIcon, ICON_GLYPHS[navIcon]);   // another mode may have loaded its own glyphs
  for (uint8_t g = 0; g < 8; g++) Lcd::glyph(g % 4, g / 4, g);
}

void drawTimer() {
  char t[6];
  Timer::format(t);
  // Under 60 s the running timer blinks.
  if (Timer::hurry() && Timer::running && millis() % 1000 >= 600) strcpy(t, "     ");
  Lcd::text(11, 1, t);
}

/// Redraws the whole screen into the shadow buffer from the current state.
void render() {
  Lcd::clear();
  unsigned long now = millis();
  bool blinkOn = now % 400 < 200;
  uint8_t r = 255, g = 120, b = 0;   // amber: normal play

  switch (mode) {
    case M_CONNECTING:
      Lcd::rowP(0, F("BOMBOO v2"));
      Lcd::rowP(1, F("WAITING FOR VR"));
      r = 0; g = 40; b = 60;
      break;
    case M_LOBBY:
      Lcd::rowP(0, F("BOMBOO    READY?"));
      if (lobbyPressed) Lcd::rowP(1, F("READY! WAIT VR.."));
      else Lcd::rowP(1, F("PRESS > TO START"));
      r = 0; g = 120; b = 160;
      break;
    case M_NAV:
      drawIcon();
      Lcd::textP(5, 0, F("NEXT WING:"));
      drawTimer();
      break;
    case M_SAFE: case M_PULSE: case M_SEQ: case M_QUIZ: case M_CODE:
      if (BTN_COUNT >= 4 && Buttons::heldMs(BTN_D) >= 1000 && navIcon >= 0) {
        drawIcon();                       // hold ▼: the wing's icon again
        Lcd::textP(5, 0, F("THIS WING"));
      } else if (mode == M_SAFE && Safe::showing()) {
        Safe::draw();
        if (Buzzer::alarming()) { if (blinkOn) { r = 255; g = 0; b = 0; } else { r = 60; g = 0; b = 0; } }
      } else if (mode == M_CODE) {
        Code::draw();
      } else if (mode == M_QUIZ) {
        Quiz::draw();
      } else if (mode == M_SEQ) {
        Seq::draw(r, g, b);
      } else if (mode == M_PULSE && Pulse::configured) {
        Pulse::draw();                    // both rows: the run timer stays on the bomb in VR here
        break;
      } else {
        char title[17];
        strcpy_P(title, EXHIBIT_TITLES[mode - M_SAFE]);
        Lcd::text(0, 0, title);
        Lcd::textP(0, 1, F("<BAD >OK"));
      }
      drawTimer();
      break;
    case M_PAUSE:
      Lcd::rowP(0, F("     PAUSED"));
      drawTimer();
      r = 90; g = 45; b = 0;
      break;
    case M_END:
      if (defused) { Lcd::rowP(0, F("*** DEFUSED ***")); r = 0; g = 255; b = 0; }
      else { Lcd::rowP(0, F("* * B O O M * *")); r = 255; g = 0; b = 0; }
      Lcd::textP(0, 1, F("> = AGAIN"));
      drawTimer();
      break;
    default: break;
  }

  if (mode != M_END && mode != M_CONNECTING && mode != M_LOBBY && Timer::hurry() && Timer::running && (now / 1000) % 2) {
    r = 255; g = 0; b = 0;               // under 60 s: red every other second
  }
  if (blOverride) { r = bl[0]; g = bl[1]; b = bl[2]; }
  if (mode == M_PULSE) Pulse::flash(r, g, b);
  if (now < penaltyUntil) {
    char p[7];
    snprintf(p, sizeof p, "-%ds", penaltySeconds);
    Lcd::text(0, 1, "          ");   // cols 0-9: the timer stays
    Lcd::text(0, 1, p);
    if (blinkOn) { r = 255; g = 0; b = 0; } else { r = g = b = 0; }
  }
  if (linkLost) {
    Lcd::rowP(0, F("LINK LOST"));
    if (blinkOn) { r = 255; g = 120; b = 0; } else { r = 60; g = 30; b = 0; }
  }
  Lcd::backlight(r, g, b);
}

}  // namespace Screen
