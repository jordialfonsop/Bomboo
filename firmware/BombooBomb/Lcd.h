// Grove LCD RGB Backlight (16x2) over plain Wire, as in firmware/tests/test_lcd.
// Screens draw into a shadow buffer; flush() writes only the characters that changed, a few per loop,
// so slow I2C never delays a serial line or its ACK.
#pragma once
#include <Wire.h>
#include "Config.h"

namespace Lcd {

char want[2][16];     // what the screen should show (glyphs are bytes 0-7)
char shown[2][16];    // what the LCD shows now
bool ok = false;
uint8_t glyphSet = 0xFF;          // which glyph set is in CGRAM (0xFF = none)
uint8_t rgbWant[3] = {255, 120, 0}, rgbShown[3] = {0, 0, 0};
bool rgbDirty = true;

bool cmd(uint8_t c) {
  Wire.beginTransmission(LCD_ADDR); Wire.write(0x80); Wire.write(c);
  return Wire.endTransmission() == 0;
}
void data(uint8_t d) {
  Wire.beginTransmission(LCD_ADDR); Wire.write(0x40); Wire.write(d); Wire.endTransmission();
}
void rgbReg(uint8_t reg, uint8_t v) {
  Wire.beginTransmission(RGB_ADDR); Wire.write(reg); Wire.write(v); Wire.endTransmission();
}

void clear() { memset(want, ' ', sizeof want); }

void begin() {
  Wire.begin();
  Wire.setWireTimeout(3000, true);
  delay(60);
  ok = true;
  for (uint8_t i = 0; i < 3; i++) { ok &= cmd(0x28); delay(5); }
  ok &= cmd(0x0C);
  ok &= cmd(0x01); delay(2);
  ok &= cmd(0x06);
  memset(shown, ' ', sizeof shown);
  clear();
  if (ok) { rgbReg(0x00, 0x00); rgbReg(0x08, 0xFF); rgbReg(0x01, 0x20); }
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
      data((uint8_t)want[r][c]);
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
