// BombooBomb: the bomb console's game firmware, v2 (GAMEPLAY_PLAN §5–7).
//
// loop(): read serial lines · buttons · knob · timer · watchdog · render (every 50 ms) · LCD flush (a few chars)
//
// Link (from the bridge, 115200 baud):
//   #<seq>,<message>  -> ACK,<seq> at once; a repeated seq is ACKed again but not applied twice
//   PING -> PONG · PINS? -> PINS,A0:<0-1023>,A1:..,A2:..,A3:.. · CAL? -> CAL,<DIGIT|SLOT|TILT>,<raw>,<lo>,<hi>,<pos>,<calibrated> per control · CAL,MIN|MAX,<name> · CAL,RESET[,<name>] · HELLO? -> HELLO · LCD? -> LCD,0,<row> + LCD,1,<row> · MUTE,<0|1> -> MUTED,<0|1> · anything else -> ERR,UNKNOWN,<line>
// Quest messages: MODE, NAV, TMR, PEN, END, BL, STRIP, SND, and the exhibits' (SAFE, PULSE/HITS, SEQ, QOPT/QUIZ, CODE).
// To the Quest also: DIAL,<d> and SAFE,TRY,<idx>,<d> in SAFE mode; PULSE,HIT / PULSE,MISS in PULSE mode;
// DIR,<U|L|R|D> in SEQ mode; QUIZ,PICK,<i> in QUIZ mode; CODE,TRY,<digits> in CODE mode.
// To the Quest: HELLO at boot, BTN,<U|L|R|D>,<1|0> on every button edge.
//
// Quiet: the buzzer (D4) and LEDs are set LOW first thing; with BUZ_ENABLED 0 nothing ever sounds.
// Every module's behaviour is mirrored by the bridge's virtual board; firmware/conformance.txt checks both.

#include <Wire.h>
#include "Config.h"
#include "Icons.h"
#include "Input.h"
#include "Lcd.h"
#include "Timer.h"
#include "Screen.h"
#include "Strip.h"

char line[LINE_MAX + 1];
uint8_t lineLen = 0;
bool lineOverflow = false;
long lastSeq = -1;
unsigned long lastHeard = 0;
bool everHeard = false;
unsigned long lastRender = 0;

int freeRam() {
  extern int __heap_start, *__brkval;
  int v;
  return (int)&v - (__brkval == 0 ? (int)&__heap_start : (int)__brkval);
}

void sendHello() {
  Serial.print(F("HELLO,BOMBOO," FIRMWARE_VERSION));
  if (Lcd::ok) Serial.print(Lcd::rgbAddr ? F(",LCD:RGB") : F(",LCD:TEXT"));
  else { Serial.print(F(",I2C:")); Lcd::printBus(Serial); }   // what the bus has instead, to diagnose
  Serial.print(F(",POT:1,BTN:"));
  Serial.print(BTN_COUNT);
#if HAS_STRIP
  Serial.print(F(",STRIP:"));
  Serial.print(STRIP_LEDS);
#endif
#if BUZ_ENABLED
  Serial.print(F(",BUZ"));
#endif
  Serial.print(F(",RAM:"));
  Serial.println(freeRam());
}

void sendLcd() {
  Screen::render();
  char row[17];
  for (uint8_t r = 0; r < 2; r++) {
    Lcd::rowText(r, row);
    Serial.print(F("LCD,")); Serial.print(r); Serial.print(','); Serial.println(row);
  }
}

/// Splits a message at commas in place; returns the number of fields.
uint8_t split(char *s, char **f, uint8_t max) {
  uint8_t n = 0;
  f[n++] = s;
  for (char *p = s; *p && n < max; p++)
    if (*p == ',') { *p = 0; f[n++] = p + 1; }
  return n;
}

void unknown(const char *what) { Serial.print(F("ERR,UNKNOWN,")); Serial.println(what); }

/// A message from the Quest (already ACKed).
void handleQuest(char *msg) {
  char *f[6];
  uint8_t n = split(msg, f, 6);
  const char *k = f[0];
  if (!strcmp(k, "MODE") && n >= 2) {
    int8_t m = Screen::parseMode(f[1]);
    if (m < 0 || m == M_CONNECTING) { unknown(f[1]); return; }
    Screen::setMode((Mode)m);
  } else if (!strcmp(k, "NAV") && n >= 2) {
    int8_t i = Screen::parseIcon(f[1]);
    if (i < 0) { unknown(f[1]); return; }
    Screen::showNav(i);
  } else if (!strcmp(k, "TMR") && n >= 2) {
    if (!strcmp(f[1], "STOP")) Timer::stop();
    else Timer::sync(atol(f[1]));
  } else if (!strcmp(k, "PEN") && n >= 2) {
    Screen::penalty(atoi(f[1]));
  } else if (!strcmp(k, "END") && n >= 2) {
    Screen::end(!strcmp(f[1], "DEFUSED"), n >= 3 ? atol(f[2]) : 0);
  } else if (!strcmp(k, "BL") && n >= 4) {
    Screen::setBacklight(atoi(f[1]), atoi(f[2]), atoi(f[3]));
  } else if (!strcmp(k, "MUTE") && n >= 2) {
    Buzzer::mute(atoi(f[1]) != 0);
  } else if (!strcmp(k, "STRIP") || !strcmp(k, "SND")) {
    // Accepted and ignored: the strip follows the game by itself (Strip.h) and the buzzer is muted (BUZ_ENABLED 0).
  } else if (!strcmp(k, "SAFE") && Screen::mode != M_SAFE) {
    // only acted on in SAFE mode (a late line after the exhibit ended)
  } else if (!strcmp(k, "SAFE") && n >= 2 && !strcmp(f[1], "HUNT")) {
    Safe::hunt();
  } else if (!strcmp(k, "SAFE") && n >= 3 && !strcmp(f[1], "NEAR")) {
    Safe::setNear(atoi(f[2]));
  } else if (!strcmp(k, "SAFE") && n >= 2 && !strcmp(f[1], "ALARM")) {
    Buzzer::alarm();
  } else if (!strcmp(k, "SAFE") && n >= 3 && !strcmp(f[1], "START")) {
    Safe::start(atoi(f[2]), n >= 4 ? f[3] : "");
  } else if (!strcmp(k, "SAFE") && n >= 3 && (!strcmp(f[1], "OK") || !strcmp(f[1], "BAD"))) {
    Safe::result(!strcmp(f[1], "OK"), atoi(f[2]));
  } else if ((!strcmp(k, "PULSE") || !strcmp(k, "HITS")) && Screen::mode != M_PULSE) {
    // only acted on in PULSE mode
  } else if (!strcmp(k, "PULSE") && n >= 5 && !strcmp(f[1], "START")) {
    Pulse::start(atoi(f[2]), atoi(f[3]), atoi(f[4]));
  } else if (!strcmp(k, "PULSE") && n >= 3 && !strcmp(f[1], "SPEED")) {
    Pulse::speed(atoi(f[2]));
  } else if (!strcmp(k, "PULSE") && n >= 2 && !strcmp(f[1], "STOP")) {
    Pulse::stop();
  } else if (!strcmp(k, "HITS") && n >= 3) {
    Pulse::setHits(atoi(f[1]), atoi(f[2]));
  } else if (!strcmp(k, "SEQ") && Screen::mode != M_SEQ) {
    // only acted on in SEQ mode
  } else if (!strcmp(k, "SEQ") && n >= 3 && !strcmp(f[1], "SHOW")) {
    Seq::show(f[2]);
  } else if (!strcmp(k, "SEQ") && n >= 2 && !strcmp(f[1], "HIDE")) {
    Seq::hide();
  } else if (!strcmp(k, "SEQ") && n >= 5 && !strcmp(f[1], "TURN")) {
    Seq::turn(!strcmp(f[2], "VR"), atoi(f[3]), atoi(f[4]));
  } else if (!strcmp(k, "SEQ") && n >= 2 && !strcmp(f[1], "ERR")) {
    Seq::error();
  } else if (!strcmp(k, "SEQ") && n >= 2 && !strcmp(f[1], "DONE")) {
    Seq::done();
  } else if (!strcmp(k, "CODE") && Screen::mode != M_CODE) {
    // only acted on in CODE mode
  } else if (!strcmp(k, "CODE") && n >= 4 && !strcmp(f[1], "START")) {
    Code::start(atoi(f[2]), atoi(f[3]));
  } else if (!strcmp(k, "CODE") && n >= 5 && (!strcmp(f[1], "OK") || !strcmp(f[1], "CLUE"))) {
    Code::clue(atoi(f[2]), f[3], atoi(f[4]), f[1][0] == 'O');
  } else if (!strcmp(k, "CODE") && n >= 2 && !strcmp(f[1], "BAD")) {
    Code::bad();
  } else if (!strcmp(k, "CODE") && n >= 3 && !strcmp(f[1], "DROP")) {
    Code::dropped(atoi(f[2]));
  } else if (!strcmp(k, "CODE") && n >= 3 && !strcmp(f[1], "IN")) {
    Code::plugged(atoi(f[2]));
  } else if ((!strcmp(k, "QUIZ") || !strcmp(k, "QOPT")) && Screen::mode != M_QUIZ) {
    // only acted on in QUIZ mode
  } else if (!strcmp(k, "QOPT") && n >= 5) {
    Quiz::option(atoi(f[1]), atoi(f[2]), f[3], f[4]);
  } else if (!strcmp(k, "QUIZ") && n >= 3 && !strcmp(f[1], "ROW")) {
    Quiz::live(atoi(f[2]));
  } else if (!strcmp(k, "QUIZ") && n >= 3 && !strcmp(f[1], "OK")) {
    Quiz::crossed(atoi(f[2]));
  } else if (!strcmp(k, "QUIZ") && n >= 3 && !strcmp(f[1], "FALL")) {
    Quiz::fell(atoi(f[2]));
  } else if (!strcmp(k, "QUIZ") && n >= 3 && !strcmp(f[1], "TIME")) {
    Quiz::timeLeft(atol(f[2]));
  } else if (!strcmp(k, "QUIZ") && n >= 3 && !strcmp(f[1], "TOUT")) {
    Quiz::timeUp(atoi(f[2]));
  } else if (!strcmp(k, "SAFE") || !strcmp(k, "PULSE") || !strcmp(k, "HITS") || !strcmp(k, "QOPT") || !strcmp(k, "SEQ") || !strcmp(k, "QUIZ") || !strcmp(k, "CODE")) {
    // Exhibit messages: their handlers come with the exhibits (P4).
  } else {
    unknown(k);
  }
}

void handleLine(char *s) {
  lastHeard = millis();
  everHeard = true;
  if (s[0] == '#') {
    char *comma = strchr(s, ',');
    if (!comma) { Serial.print(F("ERR,BAD_SEQ,")); Serial.println(s); return; }
    *comma = 0;
    long seq = atol(s + 1);
    Serial.print(F("ACK,")); Serial.println(seq);   // ACK first, always
    if (seq == lastSeq) return;                      // a resend we already applied
    lastSeq = seq;
    handleQuest(comma + 1);
    return;
  }
  if (!strcmp(s, "PING")) { Serial.println(F("PONG")); return; }
  if (!strcmp(s, "PINS?")) {   // diagnostics: the raw analog ports, to find which one a knob is on
    Serial.print(F("PINS,A0:")); Serial.print(analogRead(A0));
    Serial.print(F(",A1:")); Serial.print(analogRead(A1));
    Serial.print(F(",A2:")); Serial.print(analogRead(A2));
    Serial.print(F(",A3:")); Serial.print(analogRead(A3));
    Serial.print(F(",TILT:")); Serial.println(Tilt::read());
    return;
  }
  if (!strcmp(s, "I2C?")) {   // every address on the bus that answers
    Serial.print(F("I2C"));
    for (uint8_t a = 1; a < 127; a++) { Wire.beginTransmission(a); if (Wire.endTransmission() == 0) { Serial.print(','); Serial.print(a, HEX); } }
    Serial.println();
    return;
  }
  if (!strncmp(s, "I2CW,", 5)) {   // diagnostics: I2CW,<addr hex>,<reg hex>,<val hex> -> I2CW,<err>
    char *e; uint8_t addr = strtoul(s + 5, &e, 16); uint8_t reg = strtoul(e + 1, &e, 16); uint8_t v = strtoul(e + 1, &e, 16);
    Wire.beginTransmission(addr); Wire.write(reg); Wire.write(v);
    Serial.print(F("I2CW,")); Serial.println(Wire.endTransmission());
    return;
  }
  if (!strncmp(s, "I2CR,", 5)) {   // diagnostics: I2CR,<addr hex>,<reg hex>,<n> -> I2CR,<bytes hex>
    char *e; uint8_t addr = strtoul(s + 5, &e, 16); uint8_t reg = strtoul(e + 1, &e, 16); uint8_t n = strtoul(e + 1, &e, 10);
    if (n > 16) n = 16;
    Wire.beginTransmission(addr); Wire.write(reg); uint8_t err = Wire.endTransmission(false);
    Serial.print(F("I2CR,")); Serial.print(err);
    Wire.requestFrom(addr, n);
    while (Wire.available()) { Serial.print(','); Serial.print(Wire.read(), HEX); }
    Serial.println();
    return;
  }
  if (!strcmp(s, "SLOW?")) {   // diagnostics: each knob read after a long settle (for a high-resistance connection)
    Serial.print(F("SLOW"));
    const uint8_t pins[3] = {A0, A1, A2};
    for (uint8_t i = 0; i < 3; i++) {
      analogRead(pins[i]); delay(8); analogRead(pins[i]); delay(8);
      Serial.print(F(",A")); Serial.print(i); Serial.print(':'); Serial.print(analogRead(pins[i]));
    }
    Serial.println();
    return;
  }
  // Calibration (Bomboo Control's Calibration tab). CAL? -> one CAL line per control; CAL,MIN,<name> /
  // CAL,MAX,<name> -> saves where it is now as that end; CAL,RESET[,<name>] -> forgets the ends.
  if (!strcmp(s, "CAL?")) { for (Knob *k : KNOBS) k->report(Serial); return; }
  if (!strncmp(s, "CAL,MIN,", 8) || !strncmp(s, "CAL,MAX,", 8)) {
    for (Knob *k : KNOBS) if (!strcmp(s + 8, k->name)) { k->setEnd(s[5] == 'A'); k->report(Serial); return; }
    Serial.print(F("ERR,CAL,")); Serial.println(s + 8);
    return;
  }
  if (!strncmp(s, "CAL,RESET", 9)) {
    for (Knob *k : KNOBS) if (!s[9] || !strcmp(s + 10, k->name)) { k->forget(); k->report(Serial); }
    return;
  }
  if (!strcmp(s, "HELLO?")) { sendHello(); return; }
  if (!strcmp(s, "LCD?")) { sendLcd(); return; }
  if (!strncmp(s, "MUTE,", 5)) {   // Bomboo Control's "Mute the buzzer": at once, mid-game too
    Buzzer::mute(atoi(s + 5) != 0);
    Serial.println(Buzzer::muted ? F("MUTED,1") : F("MUTED,0"));
    return;
  }
  unknown(s);
}

void readSerial() {
  while (Serial.available()) {
    char c = (char)Serial.read();
    if (c == '\r') continue;
    if (c == '\n') {
      if (lineOverflow) { Serial.println(F("ERR,TOO_LONG")); }
      else if (lineLen > 0) { line[lineLen] = 0; handleLine(line); }
      lineLen = 0; lineOverflow = false;
      continue;
    }
    if (lineOverflow) continue;
    if (lineLen >= LINE_MAX) { lineOverflow = true; continue; }
    line[lineLen++] = c;
  }
}

void onButton(Button b, bool pressed) {
  Serial.print(F("BTN,")); Serial.print(BUTTON_CHAR[b]); Serial.print(','); Serial.println(pressed ? 1 : 0);
  Screen::onButton(b, pressed);
}

void setup() {
  digitalWrite(PIN_BUZZER, LOW); pinMode(PIN_BUZZER, OUTPUT);   // silence first
  digitalWrite(PIN_LED1, LOW);   pinMode(PIN_LED1, OUTPUT);
  digitalWrite(PIN_LED2, LOW);   pinMode(PIN_LED2, OUTPUT);

  Serial.begin(115200);
  Lcd::begin();
#if HAS_STRIP
  Strip::begin();
#endif
  Buttons::begin();
  Tilt::begin();
  DigitKnob.begin(); SlotKnob.begin(); Pot.begin();
  Screen::render();
  sendHello();
}

void loop() {
  readSerial();
  Buttons::update(onButton);
  if (DigitKnob.update()) Screen::onKnob(&DigitKnob);
  if (SlotKnob.update()) Screen::onKnob(&SlotKnob);
  if (Pot.update()) Screen::onKnob(&Pot);
  Timer::update();
  Buzzer::update();

  // Watchdog: the bridge pings at 4 Hz. Silence means the laptop or its bridge is gone: freeze the timer.
  bool lost = everHeard && millis() - lastHeard > LINK_TIMEOUT_MS;
  if (lost && !Screen::linkLost) Timer::stop();
  Screen::linkLost = lost;

  if (millis() - lastRender >= RENDER_EVERY_MS) {
    lastRender = millis();
    Screen::render();
  }
  Lcd::retry();
  Lcd::flush();
#if HAS_STRIP
  Strip::update();
#endif
  // The screen turned up (plugged in late, or re-seated) or stopped answering: tell the bridge.
  static bool hadLcd = Lcd::ok;
  if (Lcd::ok != hadLcd) { hadLcd = Lcd::ok; sendHello(); }
}
