// Exhibit 5, the Cable Defusal (GAMEPLAY_PLAN §4.5). No code entry: each cable comes out of its display case
// when the case opens, and when the Explorer grabs one the Quest sends CODE,OK,<n>,<emblem>,<socket>: the LCD
// shows that cable's hint (its plug's emblem → the socket I–IV) for 5 s and keeps it. Any button shows the kept
// hints again, one per press. CODE,IN,<n>: a cable is plugged in. CODE,CLUE,<n>,<emblem>,<socket> keeps a hint
// without showing it (the Quest resends them after a reconnect). CODE,START,<len>,<count>: <len> is ignored.
//   CABLE DEFUSAL          # PAW -> III
//   GRAB CABLE 14:59       CABLE 2    14:59
// Mirrored by bridge/BombooBridge/Relay/VirtualBoard.cs and Runtime/Net/CodeConsole.cs (the Editor's fake bridge).
#pragma once
#include "Config.h"
#include "Icons.h"
#include "Input.h"
#include "Lcd.h"

namespace Code {

const uint8_t EMBLEM_SET = 21, CABLES = 4;
const uint16_t CLUE_MS = 5000;

bool started = false;
uint8_t count = 0;
int8_t emblem[CABLES], socket[CABLES];   // per cable (0-3); -1 = no hint yet
uint8_t known = 0, in = 0;
int8_t shown = -1;                  // the hint on screen (cable index)
bool recalled = false;
unsigned long shownAt = 0;

void reset() {
  started = false;
  count = known = in = 0;
  shown = -1;
  for (uint8_t i = 0; i < CABLES; i++) emblem[i] = socket[i] = -1;
}

/// CODE,START,<len>,<count>
void start(int, int c) {
  reset();
  started = true;
  count = c < 1 ? 1 : c > CABLES ? CABLES : c;
}

int8_t emblemIndex(const char *name) {
  for (uint8_t i = 0; i < 4; i++) if (!strcmp(name, ICON_NAMES[i])) return i;
  return 0;
}

/// CODE,OK / CODE,CLUE: cable c (1-4) → socket s (1-4).
void clue(int c, const char *name, int s, bool show) {
  if (c < 1 || c > CABLES || s < 1 || s > 4) return;
  uint8_t i = c - 1;
  if (socket[i] < 0) known++;
  emblem[i] = emblemIndex(name);
  socket[i] = s - 1;
  if (show) { shown = i; recalled = false; shownAt = millis(); }
}

void bad() {}   // CODE,BAD: no code entry any more; accepted and ignored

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
  Lcd::loadGlyphs(EMBLEM_SET, EMBLEM_GLYPHS);
  if (shown >= 0 && now - shownAt < CLUE_MS) {
    static const char *const ROMAN[4] = { "I", "II", "III", "IV" };
    snprintf(line, sizeof line, "  %s -> %s", ICON_NAMES[emblem[shown]], ROMAN[socket[shown]]);
    Lcd::text(0, 0, line);
    Lcd::glyph(0, 0, emblem[shown]);
    if (recalled) snprintf(line, sizeof line, "HINT %d/%d", shown + 1, CABLES);
    else snprintf(line, sizeof line, "CABLE %d", shown + 1);
    Lcd::text(0, 1, line);
    return;
  }
  Lcd::textP(0, 0, F("CABLE DEFUSAL"));
  if (in == 0 && known == 0) Lcd::textP(0, 1, F("GRAB CABLE"));
  else { snprintf(line, sizeof line, "IN %d/%d", in, count); Lcd::text(0, 1, line); }
}

}  // namespace Code
