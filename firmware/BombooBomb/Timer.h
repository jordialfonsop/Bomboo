// The local countdown shown on the LCD. The Quest owns the real timer and re-syncs this one (TMR,<ms>)
// every 5 s; TMR,STOP freezes it (pause). GAMEPLAY_PLAN §2.
#pragma once
#include "Config.h"

namespace Timer {

bool valid = false;     // a time has been received since the last reset
bool running = false;
long msLeft = 0;
long total = 0;         // the longest time received since the last reset: the run's full length (per difficulty)
unsigned long last = 0;

void reset() { valid = running = false; msLeft = 0; total = 0; }

void sync(long ms) {
  msLeft = ms < 0 ? 0 : ms;
  if (msLeft > total) total = msLeft;
  valid = running = true;
  last = millis();
}

void stop() { running = false; }

void update() {
  unsigned long now = millis();
  if (running) {
    msLeft -= (long)(now - last);
    if (msLeft <= 0) { msLeft = 0; running = false; }
  }
  last = now;
}

/// Whole seconds left, rounded up (so 20:00 shows right after TMR,1200000).
long seconds() { return (msLeft + 999) / 1000; }

/// "MM:SS" into out (6 bytes), or "--:--" with no time.
void format(char *out) {
  if (!valid) { strcpy(out, "--:--"); return; }
  long s = seconds();
  if (s > 5999) s = 5999;
  out[0] = '0' + (s / 600); out[1] = '0' + (s / 60) % 10; out[2] = ':';
  out[3] = '0' + (s % 60) / 10; out[4] = '0' + s % 10; out[5] = 0;
}

bool hurry() { return valid && seconds() <= 60; }

}  // namespace Timer
