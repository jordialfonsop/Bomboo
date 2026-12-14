// Exhibit 4, the Trials of Maat (GAMEPLAY_PLAN §4.4). The Quest sends a row's options (QOPT,<i>,<n>,<L|R>,<text>)
// then QUIZ,ROW,<r>. The potentiometer (A2) browses the options (one band each); each shows the tile it stands on.
// No button: the Explorer walks onto the tile of the answer the players agree on. Each time the potentiometer
// moves to another option the board sends QUIZ,PICK,<i>, so the VR marker shows the tile the LCD points to.
//   > NILE RIVER   L
//   OPT2/3 R4  14:59
// Before the first row the Explorer must stand on the start platform ("WAITING VR").
// QUIZ,OK,<r>: "ROW 4 CROSSED!"; QUIZ,FALL,<r>: "FELL! RESTART" (back to row 1 with new questions).
// Mirrored by bridge/BombooBridge/Relay/VirtualBoard.cs and Runtime/Net/QuizConsole.cs (the Editor's fake bridge).
#pragma once
#include "Config.h"
#include "Input.h"
#include "Lcd.h"

namespace Quiz {

enum Phase : uint8_t { WAIT, BROWSE, CROSSED, FELL };
const uint8_t MAX_OPTS = 4, OPT_LEN = 12;

Phase phase = WAIT;
char opts[MAX_OPTS][OPT_LEN + 1];
bool left[MAX_OPTS];
uint8_t count = 0, row = 0;

void reset() { phase = WAIT; count = 0; }

/// QOPT,<i>,<n>,<L|R>,<text>
void option(int i, int n, const char *side, const char *text) {
  if (i < 0 || i >= MAX_OPTS || n < 1) return;
  count = n > MAX_OPTS ? MAX_OPTS : n;
  strncpy(opts[i], text, OPT_LEN);
  opts[i][OPT_LEN] = 0;
  left[i] = side[0] == 'L';
}

/// The option under the tilt: the bands run from the sensor's one end to the other, and the first option is the
/// left tile's, so the order is turned round: tilting the console left shows the left answer, right the right one.
uint8_t browsed()
{
  int b = Pot.band < 0 ? 0 : Pot.band >= count ? count - 1 : Pot.band;
  return count ? count - 1 - b : 0;
}
void sendPick() { Serial.print(F("QUIZ,PICK,")); Serial.println(browsed()); }

/// QUIZ,ROW,<r>
void live(int r) {
  row = r;
  phase = BROWSE;
  Pot.setBands(count ? count : 1);
  Pot.sync();
  sendPick();
}

void crossed(int r) { row = r; phase = CROSSED; }
void fell(int r) { row = r; phase = FELL; }

void onPot() { if (phase == BROWSE && count > 0) sendPick(); }

/// Rows for the LCD (the timer goes in at 11-15 afterwards).
void draw() {
  char line[17];
  switch (phase) {
    case BROWSE: {
      uint8_t i = browsed();
      snprintf(line, sizeof line, "> %-12s %c", opts[i], left[i] ? 'L' : 'R');
      Lcd::text(0, 0, line);
      snprintf(line, sizeof line, "OPT%d/%d R%d", i + 1, count, row + 1);
      Lcd::text(0, 1, line);
      break;
    }
    case CROSSED:
      snprintf(line, sizeof line, "ROW %d CROSSED!", row + 1);
      Lcd::text(0, 0, line);
      break;
    case FELL:
      Lcd::textP(0, 0, F("FELL! RESTART"));
      Lcd::textP(0, 1, F("FROM ROW 1"));
      break;
    default:
      Lcd::textP(0, 0, F("TRIALS OF MAAT"));
      Lcd::textP(0, 1, F("WAITING VR"));
      break;
  }
}

}  // namespace Quiz
