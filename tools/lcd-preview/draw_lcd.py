"""Draws the bomb console's 16x2 LCD screens as PNGs (docs/screenshots/lcd_*.png), dot by dot.

The screens are the firmware's own (the text the conformance script and the bridge's `lcd` command read back).
Custom glyphs (the NAV icons, the finale's emblems, the sequence arrows) come straight from the firmware's
PROGMEM tables, so they look as they do on the real LCD; the letters are sampled from a monospace font into the
LCD's 5x8 cells, close to the real HD44780 character set but not identical.

    python tools/lcd-preview/draw_lcd.py
"""
import os
import re

from PIL import Image, ImageDraw, ImageFont

ROOT = os.path.dirname(os.path.dirname(os.path.dirname(os.path.abspath(__file__))))
FW = os.path.join(ROOT, "firmware", "BombooBomb")
OUT = os.path.join(ROOT, "docs", "screenshots")

DOT, GAP, CELL_GAP = 7, 1, 5           # pixels per dot, between dots, between cells
COLS, ROWS = 16, 2


def table(path, name, count):
    """Reads `name[...][8] PROGMEM = { {0x..,..}, ... }` from a firmware header: a list of 8-row glyphs."""
    src = open(path, encoding="utf-8").read()
    body = src[src.index(name):]
    body = body[body.index("{") + 1:]
    rows = re.findall(r"\{([^{}]*)\}", body)
    glyphs = []
    for r in rows:
        vals = [int(v, 16) for v in re.findall(r"0x[0-9A-Fa-f]+", r)]
        if not vals and r.strip() == "0":
            vals = [0] * 8
        if vals or r.strip() == "0":
            glyphs.append((vals + [0] * 8)[:8])
        if len(glyphs) == count:
            break
    return glyphs


ICONS = table(os.path.join(FW, "Icons.h"), "ICON_GLYPHS", 40)          # 5 icons x 8 glyphs
ICONS = [ICONS[i * 8:(i + 1) * 8] for i in range(5)]
EMBLEMS = table(os.path.join(FW, "Icons.h"), "EMBLEM_GLYPHS", 4)
ARROWS = table(os.path.join(FW, "ModeSeq.h"), "ARROW_GLYPHS", 4)
FULL = [0x1F] * 8

FONT = ImageFont.truetype("C:/Windows/Fonts/consola.ttf", 64)
# A few characters the font sampling gets wrong, from the HD44780 character ROM.
_cache = {
    "[": [0x0E, 0x08, 0x08, 0x08, 0x08, 0x08, 0x0E, 0],
    "]": [0x0E, 0x02, 0x02, 0x02, 0x02, 0x02, 0x0E, 0],
    ">": [0x08, 0x04, 0x02, 0x01, 0x02, 0x04, 0x08, 0],
    "<": [0x02, 0x04, 0x08, 0x10, 0x08, 0x04, 0x02, 0],
    "-": [0, 0, 0, 0x1F, 0, 0, 0, 0],
    "_": [0, 0, 0, 0, 0, 0, 0x1F, 0],
    "*": [0, 0x04, 0x15, 0x0E, 0x15, 0x04, 0, 0],
    "C": [0x0E, 0x11, 0x10, 0x10, 0x10, 0x11, 0x0E, 0],
    "G": [0x0E, 0x11, 0x10, 0x17, 0x11, 0x11, 0x0F, 0],
}


def char_bits(ch):
    """A character as 8 rows of 5 bits, sampled from the font (7 rows of letter, the 8th for the cursor line)."""
    if ch in _cache:
        return _cache[ch]
    big = Image.new("L", (40, 70), 0)
    d = ImageDraw.Draw(big)
    box = d.textbbox((0, 0), "M", font=FONT)
    d.text((4 - box[0] + 2, -box[1] + 4), ch, font=FONT, fill=255)
    cap = box[3] - box[1]
    # Map the cap height to 7 dot rows and the advance to 5 dot columns.
    small = big.crop((4, 4, 4 + 35, 4 + cap)).resize((5, 7), Image.BOX)
    rows = []
    for y in range(7):
        bits = 0
        for x in range(5):
            if small.getpixel((x, y)) > 70:
                bits |= 1 << (4 - x)
        rows.append(bits)
    rows.append(0)
    _cache[ch] = rows
    return rows


def draw(name, cells, backlight, caption):
    """cells: 2 rows of 16 entries, each a character or a list of 8 row bytes (a custom glyph)."""
    bl = tuple(backlight)
    on = tuple(int(c * 0.12) for c in bl)
    off = tuple(min(255, int(c * 0.9 + 12)) for c in bl)
    cw, ch = 5 * DOT + 4 * GAP, 8 * DOT + 7 * GAP
    w = COLS * cw + (COLS - 1) * CELL_GAP
    h = ROWS * ch + (ROWS - 1) * CELL_GAP
    pad, bezel, cap_h = 30, 26, 44
    img = Image.new("RGB", (w + 2 * (pad + bezel), h + 2 * (pad + bezel) + cap_h), (28, 30, 34))
    d = ImageDraw.Draw(img)
    d.rounded_rectangle((bezel, bezel, bezel + w + 2 * pad, bezel + h + 2 * pad), 14, fill=bl)
    for r in range(ROWS):
        for c in range(COLS):
            cell = cells[r][c]
            bits = cell if isinstance(cell, list) else char_bits(cell)
            x0 = bezel + pad + c * (cw + CELL_GAP)
            y0 = bezel + pad + r * (ch + CELL_GAP)
            for y in range(8):
                for x in range(5):
                    lit = bits[y] >> (4 - x) & 1
                    px, py = x0 + x * (DOT + GAP), y0 + y * (DOT + GAP)
                    d.rectangle((px, py, px + DOT - 1, py + DOT - 1), fill=on if lit else off)
    label_font = ImageFont.truetype("C:/Windows/Fonts/segoeui.ttf", 22)
    d.text((bezel, h + 2 * (pad + bezel) + 6), caption, font=label_font, fill=(210, 210, 215))
    img.save(os.path.join(OUT, f"lcd_{name}.png"))


def text(row):
    row = row.ljust(16)[:16]
    return list(row)


def screen(top, bottom):
    return [text(top) if isinstance(top, str) else top, text(bottom) if isinstance(bottom, str) else bottom]


AMBER, TEAL, GREEN, RED, BLUE = (255, 120, 0), (0, 120, 160), (0, 255, 0), (255, 0, 0), (30, 90, 255)

os.makedirs(OUT, exist_ok=True)

draw("01_lobby", screen("BOMBOO    READY?", "PRESS > TO START"), TEAL, "Lobby: the Defuser presses > to say they're ready")

nav = screen("    NEXT WING:  ", "           14:59")
for g in range(8):
    nav[g // 4][g % 4] = ICONS[1][g]
draw("02_nav", nav, AMBER, "Navigation: the next wing's icon (here the paw: Natural History) and the bomb timer")

draw("03_safe", screen("SAFE   SLOT 2/4", "[7]  0___  14:32"), AMBER,
     "Exhibit 1, the Safe: the right knob sets the digit in [ ], the left knob the slot, > locks it in")
meter = text("[#####....]14:51")
draw("03b_safe_radar", [text("RADAR  far>near"), meter], AMBER,
     "Exhibit 1, the hunt: a silent radar; the meter fills as the Explorer nears the painting that hides the safe")

bar = text("------[ ]-------")
bar[11] = FULL
draw("04_glass_wall", [bar, text("HITS 1/3 GAP1:42")], AMBER, "Exhibit 2, the Glass Wall: the light sweeps the bar; press while it's inside [ ]")

draw("05_sequence_memorise", screen("RED BLU GRN YEL", "MEMORISE!  13:58"), (255, 0, 0), "Exhibit 3, memorising: the colours (the backlight flashes each in turn)")

exec_row = text("")
for i, a in enumerate(ARROWS):
    exec_row[1 + i * 2] = a
exec_row[2], exec_row[4] = "[", "]"
exec_row[11:16] = list("13:40")
draw("06_sequence_turn", [text("YOUR TURN  4/8"), exec_row], AMBER,
     "Exhibit 3, the Defuser's turn: the right knob picks a direction ([ ]), > enters it (blue backlight in the Explorer's turn)")
hint_row = list(exec_row)
draw("06b_sequence_hint", [text("RIGHT KNOB  >=OK"), hint_row], AMBER,
     "Exhibit 3: for 2 s of every 5 the top row says how to play")

draw("07_maat_browse", screen("> NILE         L", "R3 T1:24   12:10"), AMBER,
     "Exhibit 4, the Trials of Maat: tilting the console browses the 2 answers, each with its tile; T is the trial's 2:00")
draw("08_maat_timeup", screen("TIME UP! RESTART", "FROM ROW 1 12:02"), AMBER,
     "Exhibit 4: the 2 minutes ran out: back to row 1 with new questions")

draw("09_code_entry", screen("CABLE DEFUSAL", "GRAB CABLE 10:05"), AMBER, "Exhibit 5, the Cable Defusal: waiting for the Explorer to grab a cable")
draw("10_code_clue", screen("TEETH BUT I", "NEVER BITE 10:01"), AMBER,
     "Exhibit 5: the grabbed cable's riddle about the icon on its socket (any button shows the kept riddles again)")
draw("11_penalty", screen("WRONG! RESTART", "-15s       09:46"), RED, "A wrong answer anywhere: the time penalty flashes red")
draw("12_defused", screen("*** DEFUSED ***", "> = AGAIN  09:12"), GREEN, "The end: DEFUSED with the time left (or * * B O O M * * in red)")
print("wrote", OUT)
