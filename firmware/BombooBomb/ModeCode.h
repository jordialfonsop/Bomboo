// Exhibit 5, the Cable Defusal (GAMEPLAY_PLAN §4.5). CODE,START,<len>,<count> starts segment entry: the knob
// picks a digit (10 bands), ▶ adds it, ◀ deletes the last one; after the last digit the board sends
// CODE,TRY,<digits> and waits for the Quest. CODE,OK,<n>,<emblem>,<socket> shows the cable's port clue for 5 s
// (and keeps it); CODE,BAD shows WRONG SEGMENT (the Quest sends PEN too). ◀ with nothing entered (or any button
// once every cable is out) shows the clues again, one per press. CODE,IN,<n>: a cable is plugged in.
// CODE,CLUE,<n>,<emblem>,<socket> keeps a clue without showing it (the Quest resends them after a reconnect).
//   SEGMENT 3 OF 4         # PAW -> III         PLUG IN CABLES
//   [4]  47_   14:59       CABLE2 OUT 14:59     IN 2/4     14:59
// Mirrored by bridge/BombooBridge/Relay/VirtualBoard.cs and Runtime/Net/CodeConsole.cs (the Editor's fake bridge).
#pragma once
#include "Config.h"
#include "Icons.h"
#include "Input.h"
#include "Lcd.h"

namespace Code {

const uint8_t EMBLEM_SET = 21, MAX_LEN = 6, CABLES = 4;
const uint16_t CLUE_MS = 5000, BAD_MS = 1500, WAIT_MS = 2000;

uint8_t len = 0, count = 0;        // 0 = no CODE,START yet
char entered[MAX_LEN + 1] = "";
uint8_t n = 0;
int8_t emblem[CABLES], socket[CABLES];   // per cable (0-3); -1 = not out yet
uint8_t out = 0, in = 0;
int8_t shown = -1;                  // the clue on screen (cable index)
bool recalled = false;
unsigned long shownAt = 0, badAt = 0, sentAt = 0;
bool waiting = false;

void reset() {
  len = count = n = out = in = 0;
  entered[0] = 0;
  shown = -1;
  waiting = false;
  badAt = 0;
  for (uint8_t i = 0; i < CABLES; i++) emblem[i] = socket[i] = -1;
}

/// CODE,START,<len>,<count>
void start(int l, int c) {
  reset();
  len = l < 1 ? 1 : l > MAX_LEN ? MAX_LEN : l;
  count = c < 1 ? 1 : c > CABLES ? CABLES : c;
  Dial::setBands(10);
  Dial::sync();
}

int8_t emblemIndex(const char *name) {
  for (uint8_t i = 0; i < 4; i++) if (!strcmp(name, ICON_NAMES[i])) return i;
  return 0;
}

/// CODE,OK / CODE,CLUE: cable c (1-4) → socket s (1-4).
void clue(int c, const char *name, int s, bool show) {
  if (c < 1 || c > CABLES || s < 1 || s > 4) return;
  uint8_t i = c - 1;
  if (socket[i] < 0) out++;
  emblem[i] = emblemIndex(name);
  socket[i] = s - 1;
  if (show) { shown = i; recalled = false; shownAt = millis(); n = 0; entered[0] = 0; waiting = false; badAt = 0; }
}

void bad() { badAt = millis(); shown = -1; n = 0; entered[0] = 0; waiting = false; }

/// CODE,IN,<n>: the progress shows at once (a clue on screen gives way).
void plugged(int c) { if (c >= 1 && c <= CABLES && in < CABLES) { in++; shown = -1; } }

/// Shows the next clue after the one on screen (◀ with nothing entered).
void recall() {
  if (out == 0) return;
  int8_t from = shown;
  for (uint8_t k = 1; k <= CABLES; k++) {
    int8_t i = (from + k + CABLES) % CABLES;
    if (socket[i] >= 0) { shown = i; recalled = true; shownAt = millis(); return; }
  }
}

void onButton(Button b, bool pressed) {
  if (!pressed || len == 0) return;
  unsigned long now = millis();
  if (waiting && now - sentAt < WAIT_MS) return;
  waiting = false;
  bool allOut = out >= count;
  if (allOut || (b == BTN_L && n == 0)) { recall(); return; }
  shown = -1;
  if (b == BTN_L) { entered[--n] = 0; return; }
  if (b != BTN_R || Dial::band < 0) return;
  entered[n++] = '0' + Dial::band;
  entered[n] = 0;
  if (n >= len) {
    Serial.print(F("CODE,TRY,")); Serial.println(entered);
    waiting = true;
    sentAt = now;
  }
}

/// Rows for the LCD (the timer goes in at 11-15 afterwards).
void draw() {
  unsigned long now = millis();
  char line[17];
  if (len == 0) {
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
    if (recalled) snprintf(line, sizeof line, "CLUE %d/%d", shown + 1, CABLES);
    else snprintf(line, sizeof line, "CABLE%d OUT", shown + 1);
    Lcd::text(0, 1, line);
    return;
  }
  if (badAt && now - badAt < BAD_MS) {
    Lcd::textP(0, 0, F("WRONG SEGMENT!"));
    return;
  }
  if (out >= count) {
    Lcd::textP(0, 0, F("PLUG IN CABLES"));
    snprintf(line, sizeof line, "IN %d/%d", in, count);
    Lcd::text(0, 1, line);
    return;
  }
  snprintf(line, sizeof line, "SEGMENT %d OF %d", out + 1, count);
  Lcd::text(0, 0, line);
  char row[12];
  row[0] = '['; row[1] = Dial::band >= 0 ? '0' + Dial::band : ' '; row[2] = ']'; row[3] = ' '; row[4] = ' ';
  uint8_t i = 5;
  for (uint8_t d = 0; d < len && i < 11; d++) row[i++] = d < n ? entered[d] : '_';
  row[i] = 0;
  Lcd::text(0, 1, row);
}

}  // namespace Code
