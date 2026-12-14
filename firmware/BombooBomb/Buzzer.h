// The buzzer (D4) and the two single LEDs (D3, D5), used only by the Safe (GAMEPLAY_PLAN §4.1):
//   - the radar while the Explorer looks for the painting that hides the safe (SAFE,NEAR,<1-9>): a short beep,
//     slow when far (1.4 s apart at 1), fast when close (0.2 s apart at 9); 0 = quiet;
//   - the alarm when the Explorer touches the safe (SAFE,ALARM): 2.5 s of a pulsing buzz with both LEDs flashing.
// Nothing else ever sounds (SND is still ignored). With BUZ_ENABLED 0 the buzzer stays silent and the LEDs still flash.
// Driven with digitalWrite only (the Grove buzzer sounds while its pin is HIGH), so Timer2 stays free.
#pragma once
#include "Config.h"

namespace Buzzer {

const uint16_t ALARM_MS = 2500;
const uint8_t BEEP_MS = 35;

uint8_t level = 0;                  // radar: 0 = off, 1 (far) - 9 (close)
unsigned long alarmUntil = 0, nextBeep = 0, beepOff = 0;
bool sounding = false;

void out(bool on) {
  sounding = on;
  digitalWrite(PIN_BUZZER, on && BUZ_ENABLED ? HIGH : LOW);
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

/// Leaving the Safe (a new mode, the safe found or opened): quiet at once.
void silence() {
  level = 0;
  alarmUntil = 0;
  out(false);
  leds(false);
}

uint16_t interval() { return 1400 - (uint16_t)(level - 1) * 150; }

void update() {
  unsigned long now = millis();
  if (alarmUntil && now < alarmUntil) {
    bool on = (now / 160) % 2 == 0;  // a pulsing alarm, LEDs in step
    out(on);
    leds(on);
    return;
  }
  if (alarmUntil) { alarmUntil = 0; leds(false); }
  if (level > 0) {
    if (sounding && now >= beepOff) out(false);
    if (!sounding && (long)(now - nextBeep) >= 0) {
      out(true);
      beepOff = now + BEEP_MS;
      nextBeep = now + interval();
    }
    return;
  }
  if (sounding) out(false);
}

}  // namespace Buzzer
