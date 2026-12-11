// s3_link: spike S3 (STRUCTURE_PLAN §10). The Arduino side of the bridge link.
//
// Protocol subset (GAMEPLAY_PLAN §5):
//   board → PC  on boot and on "HELLO?":  HELLO,BOMBOO,S3,LCD:RGB,POT:1,BTN:2,BUZ
//   PING            → PONG
//   UP?             → UP,<millis>         (the bridge uses this to prove the board did NOT reset)
//   STAT?           → STAT,<received>,<dups>,<gaps>,<last n>,<overflows>
//   STAT0           → resets the counters, replies STAT0
//   #<seq>,<msg>    → ACK,<seq>  (always). A repeated seq is a resend: ACKed again, not processed twice.
//                     If <msg> is "T,<n>", n must be last n + 1, otherwise a gap is counted.
//
// Quiet: buzzer (D4) and LEDs (D3, D5) are held LOW. The LCD shows the count once a second, so slow
// I2C writes never sit between a line arriving and its ACK.

#include <Wire.h>

const uint8_t LCD_ADDR = 0x3E, RGB_ADDR = 0x62;
const uint8_t PIN_BUZZER = 4, PIN_LED1 = 3, PIN_LED2 = 5;
const uint8_t LINE_MAX = 63;

char line[LINE_MAX + 1];
uint8_t lineLen = 0;
bool lineOverflow = false;

long lastSeq = -1;
unsigned long received = 0, dups = 0, gaps = 0, overflows = 0;
long lastN = 0;
bool lcdOk = false;
unsigned long lastLcd = 0, shownReceived = 0xFFFFFFFF;

// ---------- LCD (same raw I2C as tests/test_lcd) ----------
bool lcdCmd(uint8_t c) {
  Wire.beginTransmission(LCD_ADDR); Wire.write(0x80); Wire.write(c);
  return Wire.endTransmission() == 0;
}
void lcdData(uint8_t d) {
  Wire.beginTransmission(LCD_ADDR); Wire.write(0x40); Wire.write(d); Wire.endTransmission();
}
void lcdPrint(uint8_t col, uint8_t row, const char *s) {
  lcdCmd(0x80 | (col + (row ? 0x40 : 0x00)));
  while (*s) lcdData(*s++);
}
void rgbReg(uint8_t reg, uint8_t v) {
  Wire.beginTransmission(RGB_ADDR); Wire.write(reg); Wire.write(v); Wire.endTransmission();
}

void sendHello() {
  Serial.println(F("HELLO,BOMBOO,S3,LCD:RGB,POT:1,BTN:2,BUZ"));
}

void handleLine(char *s) {
  if (s[0] == '#') {
    // #<seq>,<msg>
    char *comma = strchr(s, ',');
    if (!comma) return;
    *comma = 0;
    long seq = atol(s + 1);
    char *msg = comma + 1;
    Serial.print(F("ACK,")); Serial.println(seq);   // ACK first, always
    if (seq == lastSeq) { dups++; return; }          // a resend we already processed
    lastSeq = seq;
    received++;
    if (msg[0] == 'T' && msg[1] == ',') {
      long n = atol(msg + 2);
      if (n != lastN + 1) gaps++;
      lastN = n;
    }
    return;
  }
  if (!strcmp(s, "PING"))   { Serial.println(F("PONG")); return; }
  if (!strcmp(s, "HELLO?")) { sendHello(); return; }
  if (!strcmp(s, "UP?"))    { Serial.print(F("UP,")); Serial.println(millis()); return; }
  if (!strcmp(s, "STAT?")) {
    Serial.print(F("STAT,")); Serial.print(received); Serial.print(',');
    Serial.print(dups); Serial.print(','); Serial.print(gaps); Serial.print(',');
    Serial.print(lastN); Serial.print(','); Serial.println(overflows);
    return;
  }
  if (!strcmp(s, "STAT0")) {
    received = dups = gaps = overflows = 0; lastN = 0; lastSeq = -1;
    Serial.println(F("STAT0"));
    return;
  }
  Serial.print(F("ERR,UNKNOWN,")); Serial.println(s);
}

void setup() {
  digitalWrite(PIN_BUZZER, LOW); pinMode(PIN_BUZZER, OUTPUT);   // silence first
  digitalWrite(PIN_LED1, LOW);   pinMode(PIN_LED1, OUTPUT);
  digitalWrite(PIN_LED2, LOW);   pinMode(PIN_LED2, OUTPUT);

  Serial.begin(115200);
  Wire.begin();
  Wire.setWireTimeout(3000, true);
  delay(60);
  lcdOk = true;
  for (uint8_t i = 0; i < 3; i++) { lcdOk &= lcdCmd(0x28); delay(5); }
  lcdOk &= lcdCmd(0x0C);
  lcdOk &= lcdCmd(0x01); delay(2);
  lcdOk &= lcdCmd(0x06);
  if (lcdOk) {
    rgbReg(0x00, 0x00); rgbReg(0x08, 0xFF); rgbReg(0x01, 0x20);
    rgbReg(0x04, 0); rgbReg(0x03, 40); rgbReg(0x02, 60);         // dim cyan: link test
    lcdPrint(0, 0, "S3 LINK TEST");
  }
  sendHello();
}

void loop() {
  while (Serial.available()) {
    char c = (char)Serial.read();
    if (c == '\r') continue;
    if (c == '\n') {
      if (lineOverflow) overflows++;
      else if (lineLen > 0) { line[lineLen] = 0; handleLine(line); }
      lineLen = 0; lineOverflow = false;
      continue;
    }
    if (lineOverflow) continue;
    if (lineLen >= LINE_MAX) { lineOverflow = true; continue; }
    line[lineLen++] = c;
  }

  // LCD at most once a second, and only when the count changed
  if (lcdOk && millis() - lastLcd >= 1000 && received != shownReceived) {
    lastLcd = millis();
    shownReceived = received;
    char buf[17];
    snprintf(buf, sizeof buf, "RX%-6lu G%-3lu D%-2lu", received, gaps, dups);
    lcdPrint(0, 1, buf);
  }
}
