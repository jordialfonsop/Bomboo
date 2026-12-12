# Bomboo — Part 2: Mechanics & Game Logic

How the GDD's sequence becomes code: the run's state machine, the timer, the navigation loop, the exhibit framework, each exhibit in detail (Quest side, Arduino side, messages, rules and edge cases), the protocol, and the firmware.

**Design source:** `docs/Game Design Document_Bomboo.pdf`. Where the GDD leaves a rule open, this plan picks a **default** (marked *default*) that's easy to change in config. All defaults are collected in §8 for you to confirm.

---

## 1. The run

```
BOOT ─► CONNECTING ─► LOBBY ─► INTRO ─► EXHIBIT 1 ─► EXHIBIT 2 ─► EXHIBIT 3 ─► EXHIBIT 4 ─► FINALE ─► DEFUSED
            ▲   │                          │   (each: NAV icon → find wing → solve → case unlocks)   │
            │   ▼                          └──────────────── timer hits 0 at any point ──────────────┴► EXPLODED
          PAUSED ◄── disconnect / headset off / operator (from any state after LOBBY; resumes where it was)
                                                                                    DEFUSED / EXPLODED ─► RESULTS ─► LOBBY
```

| State | Quest (Explorer) | Arduino (Defuser) | Leaves when |
|---|---|---|---|
| CONNECTING | "Looking for the bomb console…" panel | `BOMBOO v2` / `WAITING FOR VR` | Bridge + Arduino `HELLO` received |
| LOBBY | Standing on the start marker; a **START** pedestal; comfort settings | `READY? PRESS ▶` | Defuser presses a button **and** Explorer pokes START |
| INTRO | Lights dim, the bomb arms in the Main Hall, short voice line (≈ 10 s) | Countdown appears; then the first NAV icon | Intro ends |
| EXHIBIT n | Free to roam; only wing *n* is awake | NAV icon until the Explorer reaches wing *n*, then the exhibit's mode | Exhibit solved |
| FINALE | All 4 cases open; bomb sockets live | Code entry mode | All 4 cables correctly plugged |
| DEFUSED / EXPLODED | Win or loss sequence | `*** DEFUSED ***` + strip solid green / `* * B O O M * *` + red | Sequence ends (≈ 8 s) |
| RESULTS | Time, errors per exhibit, replay / lobby buttons | Time left, `▶ = AGAIN` | Either player picks |

**Navigation loop (GDD §2):**
1. When exhibit *n* becomes current, the Quest sends `NAV,<icon>`, and the LCD shows that wing's icon (FRAME, PAW, FOSSIL, PYRAMID, BOMB).
2. The Defuser describes it; the Explorer finds the wing.
3. When the Explorer **enters wing *n*'s trigger volume**, the Quest sends the exhibit's mode, and the LCD switches from the icon to the exhibit screen. The icon can be recalled by holding ▼ for 1 s.
4. Entering a **dormant** wing does nothing on the LCD; in VR, its set-piece stays asleep (dim, "glass covered"). That's the "wrong wing" signal.

---

## 2. Timer and penalties

| Rule | Default |
|---|---|
| Countdown | **20:00** for the whole run (Easy 25:00, Hard 15:00) |
| Where it shows | LCD (cols 11–15, every mode), the bomb's display in the Main Hall, a small wrist readout |
| Authority | The Quest's `RunTimer`. The Arduino counts down locally for display and is re-synced every 5 s (`TMR,<ms>`) |
| Penalty for a wrong answer | **−15 s** (safe digit, sequence error, wrong code, wrong socket). Exhibit 2 misses and Exhibit 4 falls cost **no time** (they already cost time naturally) |
| Under 60 s | Timer blinks, strip pulses red, music changes |
| Pause | Freezes both timers (STRUCTURE_PLAN §4) |

Every penalty shows on both sides: `-15s` flashes on the LCD; a red "−15" floats up from the bomb display in VR; the buzzer gives a low buzz.

---

## 3. Exhibit framework

```csharp
abstract class ExhibitBase : MonoBehaviour {
    public abstract ExhibitId Id { get; }            // Safe, GlassWall, Monolith, MaatBridge, Finale
    public abstract NavIcon Icon { get; }
    protected BombLink Bomb;  protected RunContext Run;  // seed, difficulty, penalties, feedback

    public void Wake();        // becomes current: lights to "active", set-piece wakes
    protected abstract void OnEnterWing();   // Explorer arrived → send the Arduino mode
    protected abstract void OnBombMessage(BombMsg msg);
    protected void Penalty(string reason);   // −15 s + feedback on both sides
    protected void Complete();               // → DisplayCase n unlocks, next exhibit wakes
    public abstract ExhibitSnapshot Save(); public abstract void Restore(ExhibitSnapshot s); // checkpoint + Arduino reset
}
```

- **Generation:** each exhibit builds its puzzle from `Run.Seed`, so the same seed gives the same game (handy for testing and the operator's restart).
- **Logic in plain C#:** each exhibit's rules live in a class with no Unity dependencies (`SafeLogic`, `SequenceLogic`…), so EditMode tests cover them; the MonoBehaviour only connects logic, visuals and `BombLink`.
- **Variants** for missing hardware (STRUCTURE_PLAN §3.4) are chosen inside the exhibit from `Bomb.Caps`.
- **Sandbox:** `Sandbox_Exhibit.unity` loads one exhibit with `FakeBridge`, a seed field and a difficulty field.

---

## 4. The exhibits

Button names assume the GDD's **4 buttons arranged as a D-pad: ▲ ◀ ▶ ▼**. With today's 2 buttons, B1 = ◀ and B2 = ▶, and directions come from the knob (see each exhibit's *Fallback*).

All LCD mockups are exactly 16 characters. `ⓘ` = custom glyph, `14:59` = the timer.

### 4.1 Exhibit 1 — The Safe (Renaissance Art)

**Goal:** enter a 4-digit combination to open the safe behind a painting.

| | Detail |
|---|---|
| Puzzle | **4 digits, 0–9** (*default*), generated from the seed, no repeats next to each other |
| Explorer | Grabs and swings the painting open to reveal the safe. The **dial follows the knob live**. A small lamp on the safe's lock **glows green when the dial is on the right digit** (only the Explorer sees it). They call "stop!" |
| Defuser | Turns the knob: the digit changes on the LCD and in VR at once. Presses **▶** to lock the digit in |
| Validation | Quest: correct → digit lights, next digit; wrong → **−15 s**, the digit resets to blank |
| Done | All 4 → safe door swings open → `Complete()` → Display Case 1 unlocks → `NAV,PAW` |

**Knob → digit mapping (firmware):** 0–1023 split into 10 equal bands, with **hysteresis** (±12 counts at each band edge, so a digit never flickers), and smoothing (exponential, α = 0.3).

**Why the digit is computed on the Arduino:** the LCD reacts instantly with no Wi-Fi round trip; the Arduino sends `DIAL,<digit>` only when the digit changes, and the Quest moves the VR dial to it (animated over 80 ms so it looks continuous).

```
SAFE   DIGIT 2/4         ← after 2 correct: "37" shown in the code field
[7]  37__  14:59
```

| Message | Direction | Meaning |
|---|---|---|
| `SAFE,START,4` | Q→A | Enter safe mode, 4 digits (after a reconnect: `SAFE,START,4,37` with the digits already entered); the board answers with `DIAL` |
| `DIAL,<0-9>` | A→Q | Digit under the knob changed |
| `SAFE,TRY,<idx>,<digit>` | A→Q | ▶ pressed |
| `SAFE,OK,<idx>` / `SAFE,BAD,<idx>` | Q→A | Result |

*Edge cases:* ▶ pressed twice quickly → the firmware ignores presses for 400 ms after a try. Knob moved during a pause → the digit updates when resumed. `SAFE` lines outside SAFE mode (late ones) are ignored. A try for a digit that's already done is ignored, so a resent `SAFE,TRY` never costs a penalty twice.

### 4.2 Exhibit 2 — The Glass Wall (Natural History)

**Goal:** hit the red button behind a glass wall **3 times** by throwing spheres through a gap, before the gap closes (≈ 2 min).

| | Detail |
|---|---|
| Explorer | Stands at the dispenser. Each sphere that appears must be grabbed and thrown through the gap (≈ 25 cm, tuned in spike S4) to hit the button |
| Defuser | A light **ping-pongs along the LED strip**; a **target zone** (3 LEDs, *default*) is lit dimly. Press **any button** when the light is inside the zone → a sphere spawns |
| Judging | **On the Arduino** (no Wi-Fi delay): HIT if the moving light is in the zone at the button's press edge; MISS otherwise. After any press, a 400 ms lockout (no mashing) |
| Sphere rules | Max **2 spheres** waiting at the dispenser (*default*); a HIT when 2 are waiting is still counted but no sphere spawns until one is used. A sphere that falls on the floor despawns after 5 s |
| The gap | Opens when the Explorer enters the wing (the GDD's ~2 min starts then). It visibly narrows over the last 20 s. If it closes: the wall resets after 5 s, the hit count goes back to 0, and a new 2-minute window starts (*default*) |
| Difficulty | The sweep speeds up after each successful hit (0.9 s → 0.7 s → 0.55 s per sweep, *default*) |
| Done | 3rd hit → the button presses in, the glass slides away → Case 2 → `NAV,FOSSIL` |

```
TIME THE LIGHT!        ← row 1 shows hits and the gap's time
HITS 1/3 GAP1:42         (the run timer stays on the bomb in VR here)
```

| Message | Direction | Meaning |
|---|---|---|
| `PULSE,START,<sweep_ms>,<zone_start>,<zone_len>` | Q→A | Start the strip game |
| `PULSE,HIT` / `PULSE,MISS` | A→Q | Judged press |
| `PULSE,SPEED,<sweep_ms>` | Q→A | Speed up after a hit |
| `HITS,<n>,<gap_s>` | Q→A | Update row 1 |
| `PULSE,STOP` | Q→A | Exhibit done or reset |

*Fallback without the strip:* LCD row 0 becomes the bar (16 cells, the moving light is a solid block, the zone is `[ ]`). The LCD's slow pixels blur fast motion, so the sweep is slower (1.6 s → 1.3 s → 1.05 s) and the zone wider (3 of 16 cells). Positions in `PULSE,START` are these 16 cells; a board with the strip scales them.

```
------[ ]---█---        ← the light, and the zone in [ ]
HITS 1/3 GAP1:42
```

*As built (P4):* the zone is placed from the seed, away from the ends (where the light lingers as it turns); Easy and Hard make the sweep 25 % slower or 20 % faster. A press is judged on the cell the light is drawn on, and the backlight flashes green (HIT) or red (MISS) for a moment. A sphere only counts if it was let go **behind a throw line** about 1 m from the glass (the glass is close to the wing's wall). `PULSE` and `HITS` lines outside PULSE mode are ignored.

### 4.3 Exhibit 3 — The Alternating Sequence (Prehistory)

**Goal:** execute two memorised sequences in alternating turns: Colour 1 → Direction 1 → Colour 2 → Direction 2 → …

| | Detail |
|---|---|
| Puzzle | **4 colours** (from Red, Blue, Green, Yellow; repeats allowed) and **4 directions** (from ▲◀▶▼), from the seed. Lengths 3/4/5 for Easy/Normal/Hard |
| Explorer sees | The **direction sequence** carved on the monolith, and four **colour stones** to poke |
| Defuser sees | The **colour sequence** on the LCD (text **and** the RGB backlight flashing each colour in turn) |
| Phases | **1. Memorise:** both read their sequence aloud. **2. Hide:** when both are ready, the Explorer pokes the monolith's eye stone; the carvings fade and the LCD hides the colours. **3. Execute** in alternating turns. |
| Turns | The Quest holds the turn state. Explorer turn → poke a stone. Defuser turn → press a direction button. The strip (or LED 1/2) shows **whose turn**: blue = Explorer, amber = Defuser |
| Error | A wrong step, or acting out of turn → **−15 s**, the monolith flashes red, the strip flashes red, and the run returns to **Memorise** with the **same sequences** (*default*; Hard: new sequences) |
| Done | Full chain → the monolith powers down → Case 3 → `NAV,PYRAMID` |

```
RED BLU GRN YEL        ← memorise phase (backlight cycles the colours)
YOUR TURN  14:59       ← execute phase (row 0 then shows "STEP 3/8")
```

| Message | Direction | Meaning |
|---|---|---|
| `SEQ,SHOW,<colours e.g. RBGY>` | Q→A | Memorise phase |
| `SEQ,HIDE` | Q→A | Execute phase starts |
| `SEQ,TURN,<VR\|ARD>,<step>,<total>` | Q→A | Whose turn |
| `DIR,<U\|L\|R\|D>` | A→Q | Defuser input (sent in every turn, so out-of-turn presses are caught) |
| `SEQ,ERR` / `SEQ,DONE` | Q→A | Reset or solved |

*Fallback with 2 buttons:* the knob selects a direction (the LCD shows `▲ ◀ ▶ ▼` with a cursor) and ▶ (B2) confirms it.

*As built (P4):*
```
RED BLU GRN YEL         ← memorise (5 colours: RE BL GR YE RE); the backlight shows each colour 0.8 s, then 1 s dark
MEMORISE!  14:59
YOUR TURN  4/8          ← execute: "VR TURN" in the Explorer's turn; blue backlight for the Explorer, amber for the Defuser
 ▲[◀]▶ ▼   14:59        ← the knob's pick in [ ] (2 buttons); with 4 buttons each press is a direction
```
The eye stone is low on the monolith's face; the 4 colour stones are on a pedestal in front. The carvings are numbered 1–5 and fade when the eye is poked. After an error the console shows `WRONG! RESTART` for 2 s, then the colours again. Entries are ignored while memorising (no penalty) and 400 ms apart at most. `SEQ` lines outside SEQ mode are ignored.

### 4.4 Exhibit 4 — The Trials of Maat (Ancient Egypt)

**Goal:** cross 5 rows of paired tiles; in each row, one tile holds and the other collapses.

| | Detail |
|---|---|
| Question bank | `QuestionBank.asset`: each question has its text (VR), and **2–4 options** (each ≤ 12 characters, so `> option   L` fits the LCD) each linked to **L** or **R**, and the correct option. **≥ 25 questions** (*default*), drawn without repeats per run |
| Explorer | Reads the question shown above the next row aloud (no options in VR). Walks onto the tile the Defuser names |
| Defuser | Turns the knob to cycle the options on the LCD; each shows its side (`L` / `R`). Presses **▶** to submit → the LCD shows `GO LEFT` / `GO RIGHT` |
| Solid tile | Always the side of the correct option, so the Explorer's step is the real test |
| Submitting | Records the choice for the log and lights a faint marker on that tile in VR (so a mis-heard "left" is visible). The Explorer may still step on either tile |
| Wrong tile | It cracks → fade → the Explorer walks back to the start on a lit path (STRUCTURE_PLAN §5.2). **Solved rows stay solid**; the failed row gets a **new question** (*default*). No time penalty (the walk back costs time) |
| Done | The far platform → Case 4 → `NAV,BOMB` |

```
> NILE RIVER   L         ← option 2 of 3, linked to the left tile
OPT2/3 R4  14:59
```

| Message | Direction | Meaning |
|---|---|---|
| `QOPT,<i>,<n>,<L\|R>,<text>` | Q→A | Sent once per option (n lines) when a row starts |
| `QUIZ,ROW,<r>` | Q→A | Row r is live (after the options) |
| `QUIZ,PICK,<i>` | A→Q | ▶ pressed on option i |
| `QUIZ,OK,<r>` / `QUIZ,FALL,<r>` | Q→A | Crossed the row / fell |

*As built (P4):*
- **Layout.** The Egypt wing isn't on a wall: it's the bridge itself, on a strip of free floor 1.5 m wide, preferably along a wall. It's placed before the other wings, which keep 0.35 m clear of it. Start platform (0.5 m), 5 rows at a pitch of 0.4–0.65 m to suit the room, end platform behind railings, then a pylon gate with Case 4. The whole bridge is 3–4.25 m long.
- **Stepping.** The Explorer faces along the bridge; the left tile is on their left. Standing on a tile means the head is over it for 0.25 s and above 0.8 m (a headset put down on a table never steps). Near the centre line is undecided. More than 0.65 m from it is off the side: a fall without a new question.
- **The question** floats over the live row on a stone tablet (`ROW 2 OF 5` + the text, wrapped). The next row's question comes 1.5 s after a cross or a fall, so the Defuser sees `ROW 2 CROSSED!` or `FELL! NEW Q SOON` first. Steps on a row are judged only once its question is up.
- **Long strides.** A step on any row past the live one is judged as the live row (feet aren't tracked).
- **The Defuser's pick** lights a faint marker on that tile.
- **The LCD:**
```
> AMAZON       L        ← browsing: the knob's option and its tile
OPT2/3 R4  14:59
GO LEFT!                ← after ▶, until the knob moves to another option
```
- The question bank is `Assets/Bomboo/Data/QuestionBank.asset`: 31 starter questions (Egypt, natural history, art, science). Options use capitals, digits, spaces and `. ' -` only, up to 12 characters. If fewer than 25 usable questions are left, the defaults are used. `QUIZ`/`QOPT` lines outside QUIZ mode are ignored.

### 4.5 Exhibit 5 — Four-Key Cable Defusal (Main Hall, finale)

**Goal:** enter 4 code segments; each opens a cable; plug all 4 cables into the right sockets.

| | Detail |
|---|---|
| Segments | Each display case (unlocked by exhibits 1–4) shows **one 3-digit segment** (*default*) on a plaque, with its wing's emblem |
| Defuser | Enters a segment with the knob (digit) and **▶** (next digit); **◀** deletes the last digit. Any segment can be entered in any order |
| Validation | Quest: matches one of the 4 segments not yet used → that case **ejects its cable**, and the LCD shows that cable's **port clue** for 5 s (recall it with ▲). Wrong → **−15 s** |
| Port clues | The bomb has 4 sockets labelled **I II III IV** and coloured. The clue links the cable's emblem to a socket: `ⓘ PAW -> III` (the emblem as a mini glyph). Mapping from the seed |
| Explorer | Reads each segment aloud, picks up each ejected cable, plugs it into the socket the Defuser names |
| Wrong socket | Sparks, the cable pops out, **−15 s** |
| Done | All 4 correct → `END,WIN` → the Arduino stops the timer, the strip goes solid green → DEFUSED |

```
SEGMENT 3 OF 4         ← entering
[4]  47_   14:59
ⓘ PAW -> III           ← clue after a valid segment (5 s)
CABLE3 OUT 14:59
```

| Message | Direction | Meaning |
|---|---|---|
| `CODE,START,<len>,<count>` | Q→A | Finale entry mode |
| `CODE,TRY,<digits>` | A→Q | Segment submitted (after the last digit) |
| `CODE,OK,<n>,<glyph>,<socket>` / `CODE,BAD` | Q→A | Valid (clue to show) or wrong |
| `END,<WIN\|BOOM>` | Q→A | Final state |

*As built (P4):*
- **Messages:**
  - `CODE,OK,<cable 1–4>,<EMBLEM>,<socket 1–4>` (e.g. `CODE,OK,2,PAW,3`), and `CODE,CLUE` with the same fields: a clue the console keeps without showing it (resent after a reconnect).
  - `CODE,IN,<cable>`: a cable is plugged into the right socket.
  - The finale ends with the existing `END,DEFUSED`.
- **Entry:** the knob picks the digit and ▶ adds it; after the 3rd digit the console sends `CODE,TRY` and ignores buttons for up to 2 s while it waits for the answer.
- **Recalling clues:** ◀ with nothing entered shows the clues again, one per press (the 2-button board has no ▲). The emblem is a custom glyph.
- **Screens:**
```
SEGMENT 2 OF 4          ← entering
[4]  47_   14:59
▣ PAW -> III            ← a new clue (5 s), or a recalled one ("CLUE 2/4")
CABLE2 OUT 14:59
WRONG SEGMENT!          ← 1.5 s (with the −15s flash)
PLUG IN CABLES          ← every cable out; any button shows the clues
IN 2/4     14:59
```
- **Segments** come from the run's seed, so each case's plaque shows its emblem and segment as soon as its wing is solved. A segment entered twice shows its clue again, without a penalty.
- **Cables:** a cable floats in front of its case once ejected. It stays where it's let go, without falling. Pushed within 8 cm of a socket:
  - the right socket takes it, and the socket's ring turns green;
  - a wrong socket sparks, throws the cable 30 cm back out and costs −15 s. It can't be retried in that socket until it has moved away.
- **Sockets** I–IV sit on top of the bomb, in red, blue, green and yellow, labelled on a strip behind them. All 4 in: defused 1.5 s later.

---

## 5. Protocol v2

Text lines, `\n`-terminated, **< 64 bytes**, fields separated by commas. Quest ⇄ bridge over TCP; bridge ⇄ Arduino over serial at 115200.

**Delivery:** the bridge adds `#<seq>,` to every Quest→Arduino line; the Arduino replies `ACK,<seq>`, ignores repeated sequence numbers, and the bridge resends up to 3 times. Arduino→Quest lines need no ACK (the Uno's transmit side doesn't lose data).

**Common messages**

| Message | Direction | Meaning |
|---|---|---|
| `HELLO,BOMBOO,2,<caps>` | A→Q | On boot and on request. e.g. `…,LCD:RGB,POT:1,BTN:4,STRIP:30,BUZ` |
| `PING` / `PONG` | both | Heartbeats (bridge⇄Arduino 4 Hz; Quest⇄bridge 2 Hz). The bridge also answers `PING,<n>` with `PONG,<n>`, so the Quest can time each one |
| `BRIDGE,ARDUINO,<UP\|DOWN>,<port>` | B→Q | Arduino link state. `UP` is followed by the board's `HELLO` |
| `BRIDGE,REJECT,TOO_LONG` | B→Q | A Quest line was over 58 characters (no room for `#seq,` in the board's 64 bytes) and wasn't sent |
| `MODE,<LOBBY\|NAV\|SAFE\|PULSE\|SEQ\|QUIZ\|CODE\|END\|PAUSE>` | Q→A | Switch the firmware's mode handler |
| `NAV,<FRAME\|PAW\|FOSSIL\|PYRAMID\|BOMB>` | Q→A | Show a navigation icon |
| `TMR,<ms_left>` / `TMR,STOP` | Q→A | Timer sync / freeze |
| `PEN,<seconds>` | Q→A | Show a penalty flash |
| `BTN,<U\|L\|R\|D>,<1\|0>` | A→Q | Raw button edge (for logs and the lobby) |
| `BL,<r>,<g>,<b>` / `STRIP,<pattern>` / `SND,<id>` | Q→A | Direct output control (feedback) |
| `OP,<SKIP\|TIME,±s\|PAUSE\|RESUME\|RESTART>` | B→Q | Operator command from the bridge console |
| `LCD?` → `LCD,<0\|1>,<text>` | B⇄A | The operator's `lcd` command: the board's two LCD rows. Bridge-only, not passed to the Quest |
| `ERR,<text>` | A→Q | Parse error |

Exhibit messages are listed in §4. `firmware/conformance.txt` holds the expected exchanges for every message, and the bridge's `--virtual` mode and the real firmware must both pass it.

---

## 6. Feedback language (both sides at once)

| Event | VR | LCD + backlight | LED strip | Buzzer |
|---|---|---|---|---|
| Correct step | Element glows green, soft chime | `OK` flash, green blink | short green sweep | high blip |
| Penalty | Red flash on the set-piece, "−15" from the bomb | `-15s` 1 s, red blink | red flash | low buzz |
| Exhibit solved | Set-piece finale + case unlock beam | `EXHIBIT CLEAR`, green 2 s | full green fill | 3 rising notes |
| Under 60 s | Red ambient pulse, faster music | timer blinks | slow red breathing | tick every second |
| Defused | Bomb lights go green, cases glow | `*** DEFUSED ***`, green | solid green | victory jingle |
| Exploded | White flash, fade to black, results | `* * B O O M * *`, red | solid red | long noise burst |
| Paused | Banner with the cause | `PAUSED` / `LINK LOST`, amber | dim amber | 3 low beeps |

`FeedbackService.Play(FeedbackEvent)` drives all four in one call, so every exhibit gets consistent feedback for free.

**As built:** `FeedbackService.Play` does the Quest's column: a short synthesised sound (no audio files; master volume 0.25 so it stays quiet), a controller pulse, and for a penalty a "-15 s" that floats up in front of the Explorer ("1:00 LEFT" when the timer goes under 60 s). Exhibits call it through `ExhibitBase.Correct()` and `Complete()`; the GameManager plays Penalty, Hurry, Paused, Defused and Exploded. The console's columns need no extra messages: the board already reacts to `PEN`, `END` and each exhibit's OK/BAD lines (LCD and backlight); the buzzer stays muted and the strip waits for its hardware.

---

## 7. Firmware v2 (`firmware/BombooBomb/`)

```
loop(): Link.poll() · Buttons.update() · Dial.update() · Mode.update() · Strip.update() · Lcd.flush() · Buzzer.update() · Watchdog.update()
```

| Module | Job |
|---|---|
| `Config.h` | Pins, capability flags (`HAS_STRIP`, `BTN_COUNT`), strip length, brightness cap |
| `Link` | Line parser, `#seq` handling and `ACK`, duplicate filter |
| `Lcd` | Direct `Wire` driver (as in `test_lcd`), 2×16 shadow buffer, glyph sets in `PROGMEM`, backlight colour |
| `Icons` | 5 navigation icons, each **4×2 cells** (20×16 px) = 8 custom glyphs, loaded on `NAV`; 4 mini emblems (1 glyph each) for finale clues |
| `Dial` | Smoothing, band mapping with hysteresis, the mode decides the band count (10 digits, n options, 4 directions) |
| `Strip` | Adafruit NeoPixel, **refresh ≤ 60 fps**, brightness capped at 25 % (USB power budget, HARDWARE §4), patterns: idle, pulse game, turn colour, flash, fill, breathe |
| Mode handlers | `ModeLobby`, `ModeNav`, `ModeSafe`, `ModePulse`, `ModeSeq`, `ModeQuiz`, `ModeCode`, `ModeEnd`: each owns its LCD layout and its input handling |
| `Timer` | Local MM:SS countdown, re-synced by `TMR` |
| `Watchdog` | No `PING` for 2 s → `LINK LOST`, timer frozen |

RAM budget (Uno, 2 KB): strip 30 × 3 = 90 B, LCD buffer 32 B, quiz options 4 × 13 = 52 B, line buffer 64 B. Keep free RAM > 500 B (checked at boot and reported in `HELLO`).

---

## 8. Defaults to confirm (gaps in the GDD)

| # | Question | Default in this plan |
|---|---|---|
| 1 | Run length and penalties | 20:00; −15 s per wrong answer; no penalty for misses or falls |
| 2 | Safe: digits and how the Explorer knows the target | 4 digits 0–9; a lock lamp glows green on the right digit |
| 3 | Glass wall: what happens when the gap closes | Hits reset to 0, a new 2-minute window after 5 s |
| 4 | Sequence: length, and new sequences after an error? | 4 + 4 on Normal; same sequences (new ones on Hard) |
| 5 | Maat: question source, options per question, after a fall | ≥ 25 questions, 2–4 options; new question for the failed row, solved rows stay |
| 6 | Finale: segment format, entry method, clue format | 3 digits per segment, any order, knob + ▶/◀; clue = emblem → socket I–IV |
| 7 | Can wings be done out of order? | No: one exhibit awake at a time, in GDD order |
| 8 | Language of questions and UI | English (all text in string tables, so other languages can be added) |
| 9 | The buzzer and the 2 single LEDs (not in the GDD) | Buzzer used for feedback; LEDs show whose turn when there's no strip |
| 10 | Difficulty levels | Easy / Normal / Hard change the timer, sequence length, sweep speed and question difficulty |

---

## 9. Tests

| Level | What |
|---|---|
| EditMode | Every `…Logic` class: generation is deterministic per seed, every generated puzzle is solvable (an `ISolver` per exhibit, 10,000 seeds), penalties, turn order, out-of-turn detection |
| Protocol | Encode/decode round trips, line length < 64, `conformance.txt` against the bridge's virtual Arduino |
| PlayMode | A full run with `FakeBridge` and scripted inputs: LOBBY → all 5 exhibits → DEFUSED, plus a timeout → EXPLODED, plus a pause/resume in each exhibit |
| Hardware | Firmware self-test (hold ◀+▶ at power-up), conformance on the real board, a 1-hour soak with the strip animating |
| Playtests | After the greybox milestone and after visuals (IMPLEMENTATION_PLAN) |
