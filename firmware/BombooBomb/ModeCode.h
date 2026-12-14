// Exhibit 5, the Cable Defusal (GAMEPLAY_PLAN §4.5). No code entry: each cable comes out of its display case
// when the case opens, and when the Explorer grabs one the Quest sends CODE,OK,<n>,<hint>,<socket>: the LCD
// shows that cable's hint for 5 s and keeps it: a riddle ("TOP|BOTTOM", 16 + 10 characters) about the icon on the
// socket it goes in. Any button shows the kept
// hints again, one per press. CODE,IN,<n>: a cable is plugged in. CODE,CLUE,<n>,<hint>,<socket> keeps a hint
// without showing it (the Quest resends them after a reconnect). CODE,START,<len>,<count>: <len> is ignored.
//   CABLE DEFUSAL          TEETH BUT I
//   GRAB CABLE 14:59       NEVER BITE 14:59
// Mirrored by bridge/BombooBridge/Relay/VirtualBoard.cs and Runtime/Net/CodeConsole.cs (the Editor's fake bridge).
#pragma once
#include "Config.h"
#include "Icons.h"
#include "Input.h"
#include "Lcd.h"

namespace Code {

const uint8_t CABLES = 4, HINT_MAX = 27;
const uint16_t CLUE_MS = 5000;

bool started = false;
uint8_t count = 0;
char hint[CABLES][HINT_MAX + 1];         // per cable: the riddle
int8_t socket[CABLES];                   // per cable (0-3); -1 = no hint yet
uint8_t known = 0, in = 0;
int8_t shown = -1;                  // the hint on screen (cable index)
bool recalled = false;
unsigned long shownAt = 0;

void reset() {
  started = false;
  count = known = in = 0;
  shown = -1;
  for (uint8_t i = 0; i < CABLES; i++) { socket[i] = -1; hint[i][0] = 0; }
}

/// CODE,START,<len>,<count>
void start(int, int c) {
  reset();
  started = true;
  count = c < 1 ? 1 : c > CABLES ? CABLES : c;
}


/// CODE,OK / CODE,CLUE: cable c (1-4) → socket s (1-4).
void clue(int c, const char *name, int s, bool show) {
  if (c < 1 || c > CABLES || s < 1 || s > 4) return;
  uint8_t i = c - 1;
  if (socket[i] < 0) known++;
  strncpy(hint[i], name, HINT_MAX);
  hint[i][HINT_MAX] = 0;
  socket[i] = s - 1;
  if (show) { shown = i; recalled = false; shownAt = millis(); }
}

void bad() {}   // CODE,BAD: no code entry any more; accepted and ignored

/// CODE,DROP,<n>: the Explorer let go of cable n (or it popped out): its hint, held while it was held, goes.
void dropped(int c) { if (c - 1 == shown && !recalled) shown = -1; }

/// CODE,IN,<n>: the progress shows at once (a clue on screen gives way).
void plugged(int c) { if (c >= 1 && c <= CABLES && in < CABLES) { in++; shown = -1; } }

/// Shows the next kept hint after the one on screen (any button).
void recall() {
  if (known == 0) return;
  int8_t from = shown;
  for (uint8_t k = 1; k <= CABLES; k++) {
    int8_t i = (from + k + CABLES) % CABLES;
    if (socket[i] >= 0) { shown = i; recalled = true; shownAt = millis(); return; }
  }
}

void onButton(Button, bool pressed) {
  if (pressed && started) recall();
}

/// Rows for the LCD (the timer goes in at 11-15 afterwards).
void draw() {
  unsigned long now = millis();
  char line[17];
  if (!started) {
    Lcd::textP(0, 0, F("CABLE DEFUSAL"));
    Lcd::textP(0, 1, F("GET READY"));
    return;
  }
  if (shown >= 0 && (!recalled || now - shownAt < CLUE_MS)) {   // held: while the cable is held; recalled: 5 s
    const char *h = hint[shown];
    uint8_t k = 0;
    while (*h && *h != '|' && k < 16) line[k++] = *h++;
    line[k] = 0;
    Lcd::text(0, 0, line);
    while (*h && *h != '|') h++;
    if (*h == '|') h++;
    k = 0;
    while (*h && k < 10) line[k++] = *h++;
    line[k] = 0;
    Lcd::text(0, 1, line);
    return;
  }
  Lcd::textP(0, 0, F("CABLE DEFUSAL"));
  if (in == 0 && known == 0) Lcd::textP(0, 1, F("GRAB CABLE"));
  else { snprintf(line, sizeof line, "IN %d/%d", in, count); Lcd::text(0, 1, line); }
}

}  // namespace Code
