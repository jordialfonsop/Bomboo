// Exhibit 4, the Trials of Maat (GAMEPLAY_PLAN §4.4). The Quest sends a row's options (QOPT,<i>,<n>,<L|R>,<text>)
// then QUIZ,ROW,<r>. The potentiometer (A2) browses the options (one band each); each shows the tile it stands on.
// No button: the Explorer walks onto the tile of the answer the players agree on. Each time the potentiometer
// moves to another option the board sends QUIZ,PICK,<i>, so the VR marker shows the tile the LCD points to.
//   > NILE RIVER   L
//   OPT2/3 R4  14:59
// Before the first row the Explorer must stand on the start platform ("WAITING VR").
// QUIZ,OK,<r>: "ROW 4 CROSSED!"; QUIZ,FALL,<r>: "FELL! RESTART" (back to row 1 with new questions).
// QUIZ,TIME,<s>: the trial's own countdown (2:00 from the start platform), shown as "T1:59" beside the row;
// QUIZ,TOUT,<r>: it ran out: "TIME UP! RESTART" (back to row 1 with new questions). The Quest decides; the board shows.
// Mirrored by bridge/BombooBridge/Relay/VirtualBoard.cs and Runtime/Net/QuizConsole.cs (the Editor's fake bridge).
#pragma once
#include "Config.h"
#include "Input.h"
#include "Lcd.h"

namespace Quiz {

enum Phase : uint8_t { WAIT, BROWSE, CROSSED, FELL, TIMEUP };
const uint8_t MAX_OPTS = 4, OPT_LEN = 12;

Phase phase = WAIT;
char opts[MAX_OPTS][OPT_LEN + 1];
bool left[MAX_OPTS];
uint8_t count = 0, row = 0;
unsigned long until = 0;   // the trial's deadline (millis), 0: no countdown

void reset() { phase = WAIT; count = 0; until = 0; }

/// QUIZ,TIME,<s>: <s> seconds left in the trial (0: no countdown).
void timeLeft(long s) { until = s > 0 ? millis() + (unsigned long)s * 1000UL : 0; }
/// QUIZ,TOUT,<r>: the countdown ran out.
void timeUp(int r) { row = r; phase = TIMEUP; until = 0; }

/// "T1:59", or nothing without a countdown.
void trialClock(char *out, size_t n) {
  if (!until) { out[0] = 0; return; }
  unsigned long now = millis();
  unsigned long left = until > now ? (until - now + 999) / 1000 : 0;
  snprintf(out, n, "T%lu:%02lu", left / 60, left % 60);
}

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
void fell(int r) { row = r; phase = FELL; until = 0; }

void onPot() { if (phase == BROWSE && count > 0) sendPick(); }

/// Rows for the LCD (the timer goes in at 11-15 afterwards).
void draw() {
  char line[17], clock[8];
  trialClock(clock, sizeof clock);
  switch (phase) {
    case BROWSE: {
      uint8_t i = browsed();
      snprintf(line, sizeof line, "> %-12s %c", opts[i], left[i] ? 'L' : 'R');
      Lcd::text(0, 0, line);
      if (clock[0]) snprintf(line, sizeof line, "R%d %s", row + 1, clock);
      else snprintf(line, sizeof line, "OPT%d/%d R%d", i + 1, count, row + 1);
      Lcd::text(0, 1, line);
      break;
    }
    case CROSSED:
      snprintf(line, sizeof line, "ROW %d CROSSED!", row + 1);
      Lcd::text(0, 0, line);
      if (clock[0]) Lcd::text(0, 1, clock);
      break;
    case TIMEUP:
      Lcd::textP(0, 0, F("TIME UP! RESTART"));
      Lcd::textP(0, 1, F("FROM ROW 1"));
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
