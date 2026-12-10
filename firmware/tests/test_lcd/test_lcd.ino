// test_lcd: silent bring-up test for the Grove LCD RGB Backlight (HARDWARE.md §7, step 9).
//
// No library needed: talks to the two I2C chips directly with Wire.
//   0x3E  text controller (HD44780-compatible over I2C)
//   0x62  RGB backlight driver (PCA9632, Grove LCD v4)
//
// Shows text on both rows and all 8 custom glyphs, then cycles the backlight
// RED -> GREEN -> BLUE -> AMBER forever, printing each step at 115200 baud.
// Quiet: the buzzer (D4) and LEDs (D3, D5) are held LOW the whole time.

#include <Wire.h>

const uint8_t LCD_ADDR = 0x3E;
const uint8_t RGB_ADDR = 0x62;
const uint8_t PIN_BUZZER = 4, PIN_LED1 = 3, PIN_LED2 = 5;

// 8 test glyphs (5x8): bomb, heart, bell, check, cross, arrow, block, 3 strike pips
const uint8_t GLYPHS[8][8] PROGMEM = {
  {0x02, 0x04, 0x0E, 0x1F, 0x1F, 0x1F, 0x0E, 0x00},
  {0x00, 0x0A, 0x1F, 0x1F, 0x0E, 0x04, 0x00, 0x00},
  {0x04, 0x0E, 0x0E, 0x0E, 0x1F, 0x00, 0x04, 0x00},
  {0x00, 0x01, 0x03, 0x16, 0x1C, 0x08, 0x00, 0x00},
  {0x00, 0x11, 0x0A, 0x04, 0x0A, 0x11, 0x00, 0x00},
  {0x08, 0x0C, 0x0E, 0x0F, 0x0E, 0x0C, 0x08, 0x00},
  {0x1F, 0x1F, 0x1F, 0x1F, 0x1F, 0x1F, 0x1F, 0x1F},
  {0x00, 0x00, 0x15, 0x15, 0x15, 0x00, 0x00, 0x00},
};

bool lcdCmd(uint8_t c) {
  Wire.beginTransmission(LCD_ADDR);
  Wire.write(0x80);           // control byte: command
  Wire.write(c);
  return Wire.endTransmission() == 0;
}

void lcdData(uint8_t d) {
  Wire.beginTransmission(LCD_ADDR);
  Wire.write(0x40);           // control byte: data
  Wire.write(d);
  Wire.endTransmission();
}

void lcdPrint(uint8_t col, uint8_t row, const char *s) {
  lcdCmd(0x80 | (col + (row ? 0x40 : 0x00)));
  while (*s) lcdData(*s++);
}

void rgbReg(uint8_t reg, uint8_t v) {
  Wire.beginTransmission(RGB_ADDR);
  Wire.write(reg);
  Wire.write(v);
  Wire.endTransmission();
}

void setColor(uint8_t r, uint8_t g, uint8_t b) {
  rgbReg(0x04, r);            // PWM2 = red
  rgbReg(0x03, g);            // PWM1 = green
  rgbReg(0x02, b);            // PWM0 = blue
}

void setup() {
  digitalWrite(PIN_BUZZER, LOW); pinMode(PIN_BUZZER, OUTPUT);   // silence first
  digitalWrite(PIN_LED1, LOW);   pinMode(PIN_LED1, OUTPUT);
  digitalWrite(PIN_LED2, LOW);   pinMode(PIN_LED2, OUTPUT);

  Serial.begin(115200);
  Wire.begin();
  Wire.setWireTimeout(3000, true);
  delay(60);                  // LCD power-up time

  bool ok = true;
  for (uint8_t i = 0; i < 3; i++) { ok &= lcdCmd(0x28); delay(5); }  // 8-bit, 2 lines
  ok &= lcdCmd(0x0C);         // display on, no cursor
  ok &= lcdCmd(0x01); delay(2); // clear
  ok &= lcdCmd(0x06);         // entry mode: left to right
  Serial.println(ok ? F("LCD 0x3E init OK") : F("LCD 0x3E init FAILED (check the I2C cable)"));

  // Backlight driver: normal mode, all outputs under PWM control
  rgbReg(0x00, 0x00);         // MODE1
  rgbReg(0x08, 0xFF);         // LEDOUT
  rgbReg(0x01, 0x20);         // MODE2
  Serial.println(F("Backlight 0x62 init sent"));

  // Upload the 8 custom glyphs into CGRAM
  lcdCmd(0x40);
  for (uint8_t g = 0; g < 8; g++)
    for (uint8_t r = 0; r < 8; r++) lcdData(pgm_read_byte(&GLYPHS[g][r]));

  lcdPrint(0, 0, "BOMBOO LCD TEST");
  lcdCmd(0x80 | 0x40);        // row 1, col 0
  for (uint8_t g = 0; g < 8; g++) lcdData(g);
  lcdPrint(9, 1, "COLOR ");   // cols 9-14; col 15 shows R/G/B/A
  Serial.println(F("Row 0: BOMBOO LCD TEST | Row 1: 8 glyphs (bomb heart bell check cross arrow block pips)"));
}

struct Step { const char *name; uint8_t r, g, b; };
const Step STEPS[] = {
  {"RED  ", 255, 0, 0}, {"GREEN", 0, 255, 0}, {"BLUE ", 0, 0, 255}, {"AMBER", 255, 120, 0},
};

void loop() {
  static uint8_t i = 0;
  const Step &s = STEPS[i];
  setColor(s.r, s.g, s.b);
  // Show the colour's first letter in the last column of row 1
  char tag[2] = { s.name[0], 0 };
  lcdPrint(15, 1, tag);
  Serial.print(F("Backlight: ")); Serial.println(s.name);
  if (Wire.getWireTimeoutFlag()) { Serial.println(F("I2C timeout!")); Wire.clearWireTimeoutFlag(); }
  i = (i + 1) % 4;
  delay(1500);
}
