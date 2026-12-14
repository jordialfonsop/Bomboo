// The buzzer (D4) and the two single LEDs (D3, D5):
//   - the Safe's radar (SAFE,NEAR,<1-9>) is silent: only the LCD's meter shows it, so the Explorer hears no hint;
//   - the alarm when the Explorer touches the safe (SAFE,ALARM): 2.5 s of a pulsing buzz with both LEDs flashing;
//   - the bomb's clock: each minute that passes, 1 short beep in the run's first third, 2 in the second, 3 in the
//     last (thirds of the run's full length, so every difficulty gets the same build-up); in the last minute a beep
//     every second, every 0.22 s in the last 5 s and every 0.11 s in the last 2. Quiet while the timer is stopped.
// MUTE,1 from Bomboo Control silences the buzzer (the LEDs still flash) until MUTE,0 or a reset.
// Nothing else ever sounds (SND is still ignored). With BUZ_ENABLED 0 the buzzer stays silent and the LEDs still flash.
// Driven with digitalWrite only (the Grove buzzer sounds while its pin is HIGH), so Timer2 stays free.
#pragma once
#include "Config.h"
#include "Timer.h"

namespace Buzzer {

const uint16_t ALARM_MS = 2500;
const uint8_t BEEP_MS = 35;

uint8_t level = 0;                  // radar: 0 = off, 1 (far) - 9 (close)
unsigned long alarmUntil = 0, nextBeep = 0, beepOff = 0;
bool sounding = false;
bool muted = false;                 // MUTE,1 (Bomboo Control): never sound

void out(bool on) {
  sounding = on;
  digitalWrite(PIN_BUZZER, on && BUZ_ENABLED && !muted ? HIGH : LOW);
}

void leds(bool on) {
  digitalWrite(PIN_LED1, on ? HIGH : LOW);
  digitalWrite(PIN_LED2, on ? HIGH : LOW);
}

bool alarming() { return millis() < alarmUntil; }

/// SAFE,NEAR,<0-9>
void radar(int l) { level = l < 0 ? 0 : l > 9 ? 9 : l; }

/// SAFE,ALARM
void alarm() { alarmUntil = millis() + ALARM_MS; }

/// MUTE,<0|1>
void mute(bool on) {
  muted = on;
  if (on) digitalWrite(PIN_BUZZER, LOW);
}

/// Leaving the Safe (a new mode, the safe found or opened): quiet at once.
void silence() {
  level = 0;
  alarmUntil = 0;
  out(false);
  leds(false);
}

long lastMinute = -1;               // the bomb clock's whole minutes left at the last look (-1: not started)
uint8_t pips = 0;                   // minute beeps still to sound
unsigned long nextPip = 0;

/// The bomb clock's beeps (see the top). Called only when no alarm sounds.
void clockBeeps(unsigned long now) {
  if (!Timer::valid || !Timer::running || Timer::msLeft <= 0) { lastMinute = -1; pips = 0; return; }
  long ms = Timer::msLeft;
  if (ms <= 60000L) {
    uint16_t gap = ms > 5000 ? 1000 : ms > 2000 ? 220 : 110;
    if (!sounding && (long)(now - nextBeep) >= 0) {
      out(true);
      beepOff = now + (ms > 5000 ? 45 : 30);
      nextBeep = now + gap;
    }
    lastMinute = 0;
    return;
  }
  long m = (ms + 59999L) / 60000L;
  if (lastMinute < 0 || m > lastMinute) { lastMinute = m; return; }   // a new run, or time given back
  if (m < lastMinute) {
    lastMinute = m;
    long total = Timer::total > 0 ? Timer::total : ms;
    long gone = total - ms;
    pips = gone * 3 < total ? 1 : gone * 3 < total * 2 ? 2 : 3;
    nextPip = now;
  }
  if (pips && !sounding && (long)(now - nextPip) >= 0) {
    out(true);
    beepOff = now + 60;
    nextPip = now + 220;
    pips--;
  }
}

void update() {
  unsigned long now = millis();
  if (alarmUntil && now < alarmUntil) {
    bool on = (now / 160) % 2 == 0;  // a pulsing alarm, LEDs in step
    out(on);
    leds(on);
    return;
  }
  if (alarmUntil) { alarmUntil = 0; leds(false); out(false); }
  if (sounding && (long)(now - beepOff) >= 0) out(false);
  clockBeeps(now);
}

}  // namespace Buzzer
