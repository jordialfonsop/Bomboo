// Exhibit 3, the Alternating Sequence (GAMEPLAY_PLAN §4.3).
//   Memorise (SEQ,SHOW,RBGY): the colours as text, the backlight cycling them.
//     RED BLU GRN YEL
//     MEMORISE!  14:59
//   Execute (SEQ,HIDE, then SEQ,TURN,<VR|ARD>,<step>,<total>): whose turn and the step; the directions below.
//     With 4 buttons each press is a direction; with 2 (today) the right knob picks one, shown in [ ], and ▶ enters it;
//     the top row then says so ("RIGHT KNOB  >=OK") for 2 s of every 5.
//     YOUR TURN    4/8
//      ▲[◀]▶ ▼   14:59
//   In the Explorer's turn the buttons do nothing and the arrows are replaced by "WAIT...":
//     VR'S TURN    3/8
//     WAIT...    14:59
//   In the Defuser's turn each entry is sent (DIR,<U|L|R|D>). 400 ms lockout.
//   SEQ,ERR: "WRONG! RESTART" until the next SHOW; SEQ,DONE: "SEQUENCE DONE!".
// Mirrored by bridge/BombooBridge/Relay/VirtualBoard.cs and Runtime/Net/SeqConsole.cs (the Editor's fake bridge).
#pragma once
#include "Config.h"
#include "Input.h"
#include "Lcd.h"

namespace Seq {

enum Phase : uint8_t { WAIT, SHOW, EXEC, ERR, DONE };
const uint8_t MAX_LEN = 8;
const uint16_t LOCKOUT_MS = 400;
const uint8_t ARROW_SET = 20;       // glyph set id (the nav icons use 0-4)
const char DIRS[] = "ULRD";

const uint8_t ARROW_GLYPHS[8][8] PROGMEM = {
  {0x04, 0x0E, 0x15, 0x04, 0x04, 0x04, 0x04, 0x00},   // up
  {0x00, 0x04, 0x08, 0x1F, 0x08, 0x04, 0x00, 0x00},   // left
  {0x00, 0x04, 0x02, 0x1F, 0x02, 0x04, 0x00, 0x00},   // right
  {0x04, 0x04, 0x04, 0x04, 0x15, 0x0E, 0x04, 0x00},   // down
  {0}, {0}, {0}, {0},
};

Phase phase = WAIT;
char colours[MAX_LEN + 1] = "";
bool vrTurn = true;
unsigned long turnAt = 0;           // when the Defuser's turn began (the knob hint comes and goes after it)
uint8_t step = 0, total = 0;
unsigned long shownAt = 0, lastEntry = 0;
bool everEntered = false;

void reset() { phase = WAIT; colours[0] = 0; }

/// SEQ,SHOW,<colours>
void show(const char *c) {
  uint8_t n = 0;
  while (c[n] && n < MAX_LEN) { colours[n] = c[n]; n++; }
  colours[n] = 0;
  phase = SHOW;
  shownAt = millis();
}

/// SEQ,HIDE: the turns start (SEQ,TURN follows).
void hide() {
  phase = EXEC;
  vrTurn = true;
  step = 0;
  total = 0;                        // no count until the first SEQ,TURN
  Lcd::loadGlyphs(ARROW_SET, ARROW_GLYPHS);
  DigitKnob.setBands(4);
  DigitKnob.sync();
}

void turn(bool vr, int s, int t) {
  if (phase != EXEC) hide();
  if (vr != vrTurn || s != step) turnAt = millis();
  vrTurn = vr;
  step = s;
  total = t;
}

void error() { phase = ERR; }
void done() { phase = DONE; }

void enter(char dir) {
  unsigned long now = millis();
  if (everEntered && now - lastEntry < LOCKOUT_MS) return;
  everEntered = true;
  lastEntry = now;
  Serial.print(F("DIR,")); Serial.println(dir);
}

void onButton(Button b, bool pressed) {
  if (!pressed || phase != EXEC || vrTurn) return;   // not the Defuser's turn: ignored
  if (BTN_COUNT >= 4) enter(DIRS[b]);   // Button is U, L, R, D in the same order
  else if (b == BTN_R && DigitKnob.band >= 0) enter(DIRS[DigitKnob.band]);
}

void colourRgb(char c, uint8_t &r, uint8_t &g, uint8_t &b) {
  switch (c) {
    case 'R': r = 255; g = 0; b = 0; break;
    case 'B': r = 0; g = 60; b = 255; break;
    case 'G': r = 0; g = 255; b = 0; break;
    case 'Y': r = 255; g = 180; b = 0; break;
    default: r = g = b = 0; break;
  }
}

/// Draws the rows (the timer goes in at 11-15 afterwards) and picks the backlight.
void draw(uint8_t &r, uint8_t &g, uint8_t &b) {
  switch (phase) {
    case SHOW: {
      uint8_t n = strlen(colours);
      bool shortNames = n * 4 - 1 > 16;
      char row[17];
      uint8_t col = 0;
      for (uint8_t i = 0; i < n && col < 16; i++) {
        const char *name = colours[i] == 'R' ? "RED" : colours[i] == 'B' ? "BLU" : colours[i] == 'G' ? "GRN" : colours[i] == 'Y' ? "YEL" : "???";
        for (uint8_t k = 0; k < (shortNames ? 2 : 3) && col < 16; k++) row[col++] = name[k];
        if (col < 16 && i + 1 < n) row[col++] = ' ';
      }
      row[col] = 0;
      Lcd::text(0, 0, row);
      Lcd::textP(0, 1, F("MEMORISE!"));
      // The backlight shows each colour for 0.8 s (0.2 s dark between), then 1 s dark, and again.
      unsigned long t = (millis() - shownAt) % ((unsigned long)n * 1000 + 1000);
      uint8_t i = t / 1000;
      if (i < n && t % 1000 < 800) colourRgb(colours[i], r, g, b);
      else r = g = b = 0;
      break;
    }
    case EXEC: {
      char row[17];
      // In the Defuser's turn the top row shows how to play for 2 s of every 5 (after the first 3 s): the right
      // knob picks the arrow, ▶ enters it.
      bool hint = !vrTurn && BTN_COUNT < 4 && millis() - turnAt >= 3000 && (millis() - turnAt) % 5000 >= 3000;
      if (hint) strcpy(row, "RIGHT KNOB  >=OK");
      else if (total > 0) snprintf(row, sizeof row, "%-11s%d/%d", vrTurn ? "VR'S TURN" : "YOUR TURN", step + 1, total);
      else strcpy(row, vrTurn ? "VR'S TURN" : "YOUR TURN");
      Lcd::text(0, 0, row);
      if (vrTurn) { Lcd::textP(0, 1, F("WAIT...")); r = 0; g = 60; b = 255; break; }
      for (uint8_t d = 0; d < 4; d++) Lcd::glyph(1 + d * 2, 1, d);
      if (BTN_COUNT < 4 && DigitKnob.band >= 0) {
        Lcd::text(DigitKnob.band * 2, 1, "[");
        Lcd::text(DigitKnob.band * 2 + 2, 1, "]");
      }
      r = 255; g = 120; b = 0;
      break;
    }
    case ERR:
      Lcd::textP(0, 0, F("WRONG! RESTART"));
      r = 255; g = 0; b = 0;
      break;
    case DONE:
      Lcd::textP(0, 0, F("SEQUENCE DONE!"));
      r = 0; g = 255; b = 0;
      break;
    default:
      Lcd::textP(0, 0, F("THE SEQUENCE"));
      Lcd::textP(0, 1, F("GET READY"));
      break;
  }
}

}  // namespace Seq
