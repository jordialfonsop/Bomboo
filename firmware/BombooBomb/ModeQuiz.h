// Exhibit 4, the Trials of Maat (GAMEPLAY_PLAN §4.4). The Quest sends a row's options (QOPT,<i>,<n>,<L|R>,<text>)
// then QUIZ,ROW,<r>. The knob browses the options (one band each); each shows the tile it points to. ▶ submits
// (QUIZ,PICK,<i>, 400 ms lockout) and the LCD says which way to go until the knob moves to another option.
//   > NILE RIVER   L
//   OPT2/3 R4  14:59
// QUIZ,OK,<r>: "ROW 4 CROSSED!"; QUIZ,FALL,<r>: "FELL! NEW Q SOON" (the row's new options follow).
// Mirrored by bridge/BombooBridge/Relay/VirtualBoard.cs and Runtime/Net/QuizConsole.cs (the Editor's fake bridge).
#pragma once
#include "Config.h"
#include "Input.h"
#include "Lcd.h"

namespace Quiz {

enum Phase : uint8_t { WAIT, BROWSE, PICKED, CROSSED, FELL };
const uint8_t MAX_OPTS = 4, OPT_LEN = 12;
const uint16_t LOCKOUT_MS = 400;

Phase phase = WAIT;
char opts[MAX_OPTS][OPT_LEN + 1];
bool left[MAX_OPTS];
uint8_t count = 0, row = 0;
int8_t picked = -1;
unsigned long lastPick = 0;
bool everPicked = false;

void reset() { phase = WAIT; count = 0; }

/// QOPT,<i>,<n>,<L|R>,<text>
void option(int i, int n, const char *side, const char *text) {
  if (i < 0 || i >= MAX_OPTS || n < 1) return;
  count = n > MAX_OPTS ? MAX_OPTS : n;
  strncpy(opts[i], text, OPT_LEN);
  opts[i][OPT_LEN] = 0;
  left[i] = side[0] == 'L';
}

/// QUIZ,ROW,<r>
void live(int r) {
  row = r;
  phase = BROWSE;
  Dial::setBands(count ? count : 1);
  Dial::sync();
}

void crossed(int r) { row = r; phase = CROSSED; }
void fell(int r) { row = r; phase = FELL; }

void onDialChanged() { if (phase == PICKED) phase = BROWSE; }

void onButton(Button b, bool pressed) {
  if (!pressed || b != BTN_R || (phase != BROWSE && phase != PICKED) || Dial::band < 0 || Dial::band >= count) return;
  unsigned long now = millis();
  if (everPicked && now - lastPick < LOCKOUT_MS) return;
  everPicked = true;
  lastPick = now;
  picked = Dial::band;
  phase = PICKED;
  Serial.print(F("QUIZ,PICK,")); Serial.println(picked);
}

/// Rows for the LCD (the timer goes in at 11-15 afterwards).
void draw() {
  char line[17];
  switch (phase) {
    case BROWSE: case PICKED: {
      uint8_t i = Dial::band < 0 ? 0 : Dial::band >= count ? count - 1 : Dial::band;
      if (phase == PICKED) Lcd::text(0, 0, left[picked] ? "GO LEFT!" : "GO RIGHT!");
      else {
        snprintf(line, sizeof line, "> %-12s %c", opts[i], left[i] ? 'L' : 'R');
        Lcd::text(0, 0, line);
      }
      snprintf(line, sizeof line, "OPT%d/%d R%d", i + 1, count, row + 1);
      Lcd::text(0, 1, line);
      break;
    }
    case CROSSED:
      snprintf(line, sizeof line, "ROW %d CROSSED!", row + 1);
      Lcd::text(0, 0, line);
      break;
    case FELL:
      Lcd::textP(0, 0, F("FELL! NEW Q SOON"));
      break;
    default:
      Lcd::textP(0, 0, F("TRIALS OF MAAT"));
      Lcd::textP(0, 1, F("GET READY"));
      break;
  }
}

}  // namespace Quiz
