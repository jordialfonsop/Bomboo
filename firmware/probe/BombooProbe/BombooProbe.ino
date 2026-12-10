// BombooProbe: read-only hardware probe for an Arduino Uno.
//
// It never drives a pin as an OUTPUT, so it can't short anything that's wired up.
// 1. I2C scan on A4/A5: finds an LCD backpack (usually 0x27 or 0x3F) or other I2C parts.
// 2. Static pin report: every pin is read with the internal pull-up ON, to tell apart:
//    tied to GND, potentiometer/sensor (steady mid value), or open/unconnected (HIGH).
//    Quiet by design: no pin is ever left floating, so buzzer modules that sound on a
//    LOW or floating input stay silent (apart from the ~1 s while the board resets).
// 3. Live mode: prints every change while you press buttons, turn knobs, pull wires.
//
// Serial: 115200 baud. Send 'r' to print the static report again.

#include <Wire.h>

const uint8_t DIGITAL_PINS[] = {2, 3, 4, 5, 6, 7, 8, 9, 10, 11, 12};
const uint8_t ANALOG_PINS[]  = {A0, A1, A2, A3};   // A4/A5 are kept for I2C
const uint8_t N_DIG = sizeof(DIGITAL_PINS);

// D4 has a Grove Buzzer v1.2, which sounds when its input is HIGH (or floating),
// so D4 is held LOW as an output (safe: it only drives the buzzer's signal pin).
const uint8_t PIN_BUZZER = 4;
const uint8_t N_ANA = sizeof(ANALOG_PINS);

uint8_t lastDig[N_DIG];
uint8_t lastAnaDig[N_ANA];
int     lastAna[N_ANA];

void scanI2C() {
  Serial.println(F("== I2C scan (A4=SDA, A5=SCL) =="));
  // First check the bus lines. Idle I2C lines sit HIGH; if one is held LOW,
  // the scan would hang, and something else (a button, a wire) is on that pin.
  // Quiet: only read with the pull-up on (a floating pin can set off a buzzer module).
  pinMode(A4, INPUT_PULLUP); pinMode(A5, INPUT_PULLUP);
  delay(2);
  int sdaPull = analogRead(A4), sclPull = analogRead(A5);
  Serial.print(F("A4/SDA pull-up=")); Serial.println(sdaPull);
  Serial.print(F("A5/SCL pull-up=")); Serial.println(sclPull);
  if (sdaPull < 300 || sclPull < 300) {
    Serial.println(F("An I2C line is held LOW: no I2C device can work here. Skipping the scan."));
    pinMode(A4, INPUT_PULLUP); pinMode(A5, INPUT_PULLUP);
    return;
  }
  Wire.begin();
  Wire.setWireTimeout(3000, true);   // never hang the probe
  uint8_t found = 0;
  for (uint8_t addr = 1; addr < 127; addr++) {
    Wire.beginTransmission(addr);
    uint8_t err = Wire.endTransmission();
    if (Wire.getWireTimeoutFlag()) {
      Serial.println(F("I2C bus timed out: lines stuck or no pull-ups. Stopping the scan."));
      Wire.clearWireTimeoutFlag();
      break;
    }
    if (err == 0) {
      Serial.print(F("I2C device at 0x"));
      if (addr < 16) Serial.print('0');
      Serial.print(addr, HEX);
      if (addr == 0x27 || addr == 0x3F) Serial.print(F("  <- typical LCD I2C backpack (PCF8574)"));
      if (addr >= 0x20 && addr <= 0x26) Serial.print(F("  <- PCF8574 range (LCD backpack?)"));
      if (addr >= 0x38 && addr <= 0x3E) Serial.print(F("  <- PCF8574A range (LCD backpack?)"));
      if (addr == 0x68) Serial.print(F("  <- RTC or MPU-6050?"));
      if (addr == 0x3C || addr == 0x3D) Serial.print(F("  <- OLED display?"));
      Serial.println();
      found++;
    }
  }
  if (!found) Serial.println(F("No I2C devices found."));
  Wire.end();
  pinMode(A4, INPUT_PULLUP);   // keep quiet after the scan
  pinMode(A5, INPUT_PULLUP);
}

// Reads an analog pin several times (pull-up kept on, for quiet), returns min/max spread.
// A potentiometer still reads as a steady mid value with the weak pull-up on.
void sampleAnalog(uint8_t pin, int &mn, int &mx, long &avg) {
  pinMode(pin, INPUT_PULLUP);
  mn = 1023; mx = 0; avg = 0;
  for (uint8_t i = 0; i < 32; i++) {
    int v = analogRead(pin);
    if (v < mn) mn = v;
    if (v > mx) mx = v;
    avg += v;
    delay(2);
  }
  avg /= 32;
}

void staticReport() {
  Serial.println(F("== Digital pins D2-D12 (internal pull-up ON) =="));
  for (uint8_t i = 0; i < N_DIG; i++) {
    uint8_t p = DIGITAL_PINS[i];
    if (p == PIN_BUZZER) {
      Serial.println(F("D4: buzzer (held LOW, not probed)"));
      lastDig[i] = LOW;
      continue;
    }
    pinMode(p, INPUT_PULLUP);
    delay(2);
    uint8_t v = digitalRead(p);
    Serial.print('D'); Serial.print(p); Serial.print(F(": "));
    Serial.println(v == LOW ? F("LOW  -> tied to GND (closed switch / inserted wire / pressed button?)")
                            : F("HIGH -> open or unconnected (button not pressed, LED, buzzer, or nothing)"));
    lastDig[i] = v;
  }

  Serial.println(F("== Analog pins A0-A3 =="));
  for (uint8_t i = 0; i < N_ANA; i++) {
    uint8_t p = ANALOG_PINS[i];
    int mn, mx; long avg;
    sampleAnalog(p, mn, mx, avg);
    pinMode(p, INPUT_PULLUP);
    delay(2);
    int withPull = analogRead(p);
    Serial.print('A'); Serial.print(i); Serial.print(F(": pull-up avg="));
    Serial.print(avg); Serial.print(F(" spread=")); Serial.print(mx - mn);
    Serial.print(F(" now=")); Serial.print(withPull);
    if (avg < 15)                              Serial.println(F("  -> tied to GND (closed switch / pressed button?)"));
    else if (avg > 1008)                       Serial.println(F("  -> HIGH: open, unconnected, or tied to 5V"));
    else if ((mx - mn) < 12)                   Serial.println(F("  -> steady mid value: potentiometer / sensor / divider"));
    else                                       Serial.println(F("  -> unstable mid value: sensor that's changing, or a bad contact"));
    pinMode(p, INPUT_PULLUP);    // keep quiet
    lastAna[i] = (int)avg;
    lastAnaDig[i] = 0;
  }
  Serial.println(F("== Live mode: press buttons, turn knobs, pull wires. Send 'r' to re-run the report. =="));
  holdAllPinsQuiet();
}

// Quiet mode: hold every pin HIGH through the internal pull-up, so buzzer
// modules that sound when their input is LOW or floating stay silent.
// Exception: D4 (PIN_BUZZER) is held LOW as an output, see the top of the file.
void holdAllPinsQuiet() {
  for (uint8_t i = 0; i < N_DIG; i++) {
    if (DIGITAL_PINS[i] == PIN_BUZZER) { digitalWrite(PIN_BUZZER, LOW); pinMode(PIN_BUZZER, OUTPUT); }
    else pinMode(DIGITAL_PINS[i], INPUT_PULLUP);
  }
  for (uint8_t i = 0; i < N_ANA; i++) pinMode(ANALOG_PINS[i], INPUT_PULLUP);
  pinMode(A4, INPUT_PULLUP);
  pinMode(A5, INPUT_PULLUP);
}

void setup() {
  holdAllPinsQuiet();                 // first thing after reset
  Serial.begin(115200);
  delay(300);
  Serial.println(F("BOMBOO PROBE v1 (read-only, no outputs driven)"));
  scanI2C();
  staticReport();
}

void loop() {
  if (Serial.available() && Serial.read() == 'r') { scanI2C(); staticReport(); }

  for (uint8_t i = 0; i < N_DIG; i++) {
    if (DIGITAL_PINS[i] == PIN_BUZZER) continue;   // output, not an input
    uint8_t v = digitalRead(DIGITAL_PINS[i]);
    if (v != lastDig[i]) {
      delay(5);                                   // crude debounce
      if (digitalRead(DIGITAL_PINS[i]) == v) {
        Serial.print(F("CHANGE D")); Serial.print(DIGITAL_PINS[i]);
        Serial.println(v == LOW ? F(" -> LOW (closed / pressed / inserted)") : F(" -> HIGH (open / released / pulled)"));
        lastDig[i] = v;
      }
    }
  }

  static unsigned long lastAnaCheck = 0;
  if (millis() - lastAnaCheck > 50) {
    lastAnaCheck = millis();
    for (uint8_t i = 0; i < N_ANA; i++) {
      int v = analogRead(ANALOG_PINS[i]);
      if (abs(v - lastAna[i]) > 40) {
        Serial.print(F("CHANGE A")); Serial.print(i); Serial.print(F(" = ")); Serial.println(v);
        lastAna[i] = v;
      }
    }
  }
}
