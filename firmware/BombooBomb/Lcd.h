// Grove LCD RGB Backlight (16x2) over plain Wire, as in firmware/tests/test_lcd.
// Screens draw into a shadow buffer; flush() writes only the characters that changed, a few per loop,
// so slow I2C never delays a serial line or its ACK.
#pragma once
#include <Wire.h>
#include "Config.h"

namespace Lcd {

char want[2][16];     // what the screen should show (glyphs are bytes 0-7)
char shown[2][16];    // what the LCD shows now
bool ok = false;                  // the text controller answered its set-up
uint8_t rgbAddr = 0;              // the backlight chip found: RGB_ADDR (v4), RGB_ADDR_V5 (v5) or 0 (none)
uint8_t glyphSet = 0xFF;          // which glyph set is in CGRAM (0xFF = none)
uint8_t rgbWant[3] = {255, 120, 0}, rgbShown[3] = {0, 0, 0};
bool rgbDirty = true;
uint8_t failures = 0;             // writes in a row the LCD didn't answer (unplugged?)
unsigned long lastTry = 0;

bool answers(uint8_t addr) {
  Wire.beginTransmission(addr);
  return Wire.endTransmission() == 0;
}
bool cmd(uint8_t c) {
  Wire.beginTransmission(LCD_ADDR); Wire.write(0x80); Wire.write(c);
  return Wire.endTransmission() == 0;
}
bool data(uint8_t d) {
  Wire.beginTransmission(LCD_ADDR); Wire.write(0x40); Wire.write(d);
  return Wire.endTransmission() == 0;
}
void rgbReg(uint8_t reg, uint8_t v) {
  if (!rgbAddr) return;
  Wire.beginTransmission(rgbAddr); Wire.write(reg); Wire.write(v); Wire.endTransmission();
}

void clear() { memset(want, ' ', sizeof want); }

/// One go at setting the LCD up (about 80 ms). On success the whole screen and backlight are redrawn.
bool init() {
  if (!answers(LCD_ADDR)) return false;
  delay(50);   // the controller needs time after power-up (it may have just been plugged in)
  for (uint8_t i = 0; i < 3; i++) { cmd(0x28); delay(5); }   // function set, as the datasheet asks: 3 times
  bool good = cmd(0x28) && cmd(0x0C) && cmd(0x01);
  delay(2);
  good = good && cmd(0x06);
  if (!good) return false;
  // The backlight: v4 boards have a PCA9633 at 0x62, v5 boards an SGM31465 at 0x30.
  rgbAddr = answers(RGB_ADDR) ? RGB_ADDR : answers(RGB_ADDR_V5) ? RGB_ADDR_V5 : 0;
  if (rgbAddr == RGB_ADDR) { rgbReg(0x00, 0x00); rgbReg(0x08, 0xFF); rgbReg(0x01, 0x20); }
  else if (rgbAddr == RGB_ADDR_V5) { rgbReg(0x00, 0x07); delayMicroseconds(200); rgbReg(0x04, 0x15); }
  memset(shown, ' ', sizeof shown);   // the clear above blanked it
  glyphSet = 0xFF;                    // CGRAM is lost on power-up: reload the glyphs
  rgbShown[0] = rgbShown[1] = rgbShown[2] = 0;
  rgbDirty = true;
  failures = 0;
  return true;
}

void begin() {
  Wire.begin();
  Wire.setWireTimeout(3000, true);
  delay(60);
  memset(shown, ' ', sizeof shown);
  clear();
  for (uint8_t i = 0; i < 3 && !ok; i++) {
    ok = init();
    if (!ok) delay(100);
  }
  lastTry = millis();
}

/// While there's no LCD, tries again every LCD_RETRY_MS, so a screen plugged in (or re-seated) later works
/// without a reset. True when it just came back.
bool retry() {
  if (ok || millis() - lastTry < LCD_RETRY_MS) return false;
  lastTry = millis();
  ok = init();
  return ok;
}

/// The I2C addresses that answer, for HELLO when there's no LCD: "3E+62", or "-" for none.
void printBus(Print &out) {
  static const uint8_t KNOWN[] = {LCD_ADDR, RGB_ADDR, RGB_ADDR_V5, 0x27, 0x3F};   // 0x27/0x3F: other LCD backpacks
  bool any = false;
  for (uint8_t i = 0; i < sizeof KNOWN; i++) {
    if (!answers(KNOWN[i])) continue;
    if (any) out.print('+');
    out.print(KNOWN[i], HEX);
    any = true;
  }
  if (!any) out.print('-');
}

/// Text at (col, row), clipped to the row. Doesn't pad.
void text(uint8_t col, uint8_t row, const char *s) {
  while (*s && col < 16) want[row][col++] = *s++;
}
void textP(uint8_t col, uint8_t row, const __FlashStringHelper *fs) {
  PGM_P p = reinterpret_cast<PGM_P>(fs);
  char c;
  while ((c = pgm_read_byte(p++)) && col < 16) want[row][col++] = c;
}
/// A whole row from flash, padded with spaces.
void rowP(uint8_t row, const __FlashStringHelper *fs) {
  memset(want[row], ' ', 16);
  textP(0, row, fs);
}
void glyph(uint8_t col, uint8_t row, uint8_t g) { if (col < 16) want[row][col] = g; }

/// Loads 8 glyphs from PROGMEM into CGRAM (blocking, ~16 ms), unless that set is already loaded.
void loadGlyphs(uint8_t setId, const uint8_t (*glyphs)[8]) {
  if (!ok || glyphSet == setId) return;
  cmd(0x40);
  for (uint8_t g = 0; g < 8; g++)
    for (uint8_t r = 0; r < 8; r++) data(pgm_read_byte(&glyphs[g][r]));
  glyphSet = setId;
  // Characters 0-7 already on screen now look different: redraw them.
  for (uint8_t r = 0; r < 2; r++)
    for (uint8_t c = 0; c < 16; c++)
      if ((uint8_t)shown[r][c] < 8) shown[r][c] = (char)0xFF;
}

void backlight(uint8_t r, uint8_t g, uint8_t b) {
  if (rgbWant[0] == r && rgbWant[1] == g && rgbWant[2] == b) return;
  rgbWant[0] = r; rgbWant[1] = g; rgbWant[2] = b;
  rgbDirty = true;
}

/// Writes up to LCD_CHARS_PER_LOOP changed characters.
void flush() {
  if (!ok) return;
  if (failures >= 8) { ok = false; lastTry = millis(); return; }   // unplugged: retry() picks it up again
  if (rgbDirty) {
    rgbDirty = false;
    if (rgbShown[0] != rgbWant[0]) rgbReg(0x04, rgbShown[0] = rgbWant[0]);
    if (rgbShown[1] != rgbWant[1]) rgbReg(0x03, rgbShown[1] = rgbWant[1]);
    if (rgbShown[2] != rgbWant[2]) rgbReg(0x02, rgbShown[2] = rgbWant[2]);
    return;
  }
  uint8_t budget = LCD_CHARS_PER_LOOP;
  for (uint8_t r = 0; r < 2 && budget; r++) {
    int8_t cursor = -1;
    for (uint8_t c = 0; c < 16 && budget; c++) {
      if (want[r][c] == shown[r][c]) { cursor = -1; continue; }
      if (cursor != (int8_t)c) cmd(0x80 | (c + (r ? 0x40 : 0)));
      if (data((uint8_t)want[r][c])) failures = 0;
      else failures++;
      shown[r][c] = want[r][c];
      cursor = c + 1;   // the LCD moves its cursor on by itself
      budget--;
    }
  }
}

/// A row as printable text for "LCD?" (glyphs show as '#').
void rowText(uint8_t row, char *out) {
  for (uint8_t c = 0; c < 16; c++) {
    uint8_t ch = (uint8_t)want[row][c];
    out[c] = ch < 8 || ch == 0xFF ? '#' : (ch < 32 || ch > 126) ? '?' : (char)ch;
  }
  out[16] = 0;
}

}  // namespace Lcd
