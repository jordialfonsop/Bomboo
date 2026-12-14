# Bomboo — Part 2: Mechanics & Game Logic

How the GDD's sequence becomes code: the run's state machine, the timer, the navigation loop, the exhibit framework, each exhibit in detail (Quest side, Arduino side, messages, rules and edge cases), the protocol, and the firmware.

**Design source:** `docs/Game Design Document_Bomboo.pdf`. Where the GDD leaves a rule open, this plan picks a **default** (marked *default*) that's easy to change in config. All defaults are collected in §8 for you to confirm.

---

## 1. The run

```
BOOT ─► CONNECTING ─► LOBBY ─► INTRO ─► EXHIBIT 1 ─► EXHIBIT 2 ─► EXHIBIT 3 ─► EXHIBIT 4 ─► FINALE ─► DEFUSED
            ▲   │                          │   (each: NAV icon → key opens wing → solve → key back)   │
            │   ▼                          └──────────────── timer hits 0 at any point ──────────────┴► EXPLODED
          PAUSED ◄── disconnect / headset off / operator (from any state after LOBBY; resumes where it was)
                                                                                    DEFUSED / EXPLODED ─► RESULTS ─► LOBBY
```

| State | Quest (Explorer) | Arduino (Defuser) | Leaves when |
|---|---|---|---|
| CONNECTING | "Looking for the bomb console…" panel | `BOMBOO v2` / `WAITING FOR VR` | Bridge + Arduino `HELLO` received |
| LOBBY | The **main menu** in front of the Explorer (title, START, QUIT → connecting → getting ready: difficulty, READY, RESUME); poke-able brass keys; who's ready shown by icons (headset, console, laptop) with a ring or a green tick; **the museum is hidden** until the run starts; menu sounds over the lobby theme. Once both are ready, a glowing **start circle** on the free floor nearest the room's middle, clear of furniture, the bridge and every wing's set-piece (chosen first; the bomb then goes 0.95 m ahead of it) | `READY? PRESS ▶` | Defuser presses a button **and** Explorer pokes READY **and** stands in the start circle for a moment |
| INTRO | The museum appears; the Safe's wing is open, every other exhibit locked (steel shutters on the wall wings, a steel box over the bridge, a glass cover on the bomb); the lights go off and the bomb arms (≈ 10 s) | Countdown appears | Intro ends |
| EXHIBIT n | Free to roam. **Exhibit 1 (the Safe) opens by itself** (nothing before it gives a key; the first key is in the safe). For the others: while the key is out, **every keyhole glows**; the right one (wing *n*'s, with the LCD's icon on its shutter) opens it, its light comes on and the exhibit starts. A wrong keyhole: −15 s. When solved, the exhibit gives the key back | NAV icon until wing *n* is opened, then the exhibit's mode | Exhibit solved |
| FINALE | The last key opens the bomb's glass cover; four cable boxes on the walls open and let down their cables | Cable hints | All 4 cables correctly plugged |
| DEFUSED / EXPLODED | Win or loss sequence | `*** DEFUSED ***` + strip solid green / `* * B O O M * *` + red | Sequence ends (≈ 8 s) |
| RESULTS | Time, errors per exhibit, replay / lobby buttons | Time left, `▶ = AGAIN` | Either player picks |

**Navigation loop (GDD §2):**
1. When exhibit *n* becomes current, the Quest sends `NAV,<icon>`, and the LCD shows that wing's icon (FRAME, PAW, FOSSIL, PYRAMID, BOMB).
2. The Defuser describes it; the Explorer finds the wing.
3. Every exhibit but the first is **locked away** until it's its turn: each wall wing behind a steel roller shutter that shows the LCD's own icon (drawn from `Icons.h`, pixel for pixel), the Maat bridge under two steel hatches, the bomb under a glass cover. The Explorer carries the **key**; while it's out, every keyhole glows gold.
4. The key in **wing *n*'s keyhole** turns, the shutter opens with a lights-on sound, the wing's light comes on, and the Quest sends the exhibit's mode: the LCD switches from the icon to the exhibit screen. The key in **another** keyhole pops back out red and costs **−15 s**.
5. When an exhibit is solved, the key comes back from inside it (the safe, the glass case's tray, the Prehistory case, past the Maat's last row) for the next wing.
6. **Hands:** the Explorer sees hand models (controller-driven poses, solid against balls and cables). A grabbable within reach blinks with a warm outline, and a small controller beside the hand shows the **grip button** lit.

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

**Goal:** find which painting hides the safe, then enter a 4-digit combination. (Reworked 13 Dec 2026.)

| | Detail |
|---|---|
| Puzzle | **4 digits, 0–9** (*default*), generated from the seed, no repeats next to each other |
| The hunt | No alcove: just the paintings (the console's LCD shows a silent radar, `RADAR  far>near` over a closeness meter). **4/5/6 paintings** (Easy/Normal/Hard) hang on the room's walls at random places from the seed, kept clear of the wings, the bridge, the hall and each other; only one hides the safe. All look alike (gilt frames, carved corners, a damask mount) in varied shapes and pictures, each in its own pool of light while the Safe is played. The console's **buzzer is a radar** (`SAFE,NEAR,<0-9>` by the head's distance to that painting): a beep every ~1.2 s far away down to ~0.12 s in front of it, with a closeness bar on the LCD |
| Explorer | **Grabs a painting** and lifts it off its hook (it stays where it's let go). Behind the right one: a steel **digital safe** with a display and no buttons. The display follows the knobs (the chosen slot blinks). When the slot shows the right digit, **that digit turns green on the display, the status lamp glows green** and it ticks (only the Explorer sees it). They call "stop!" |
| Alarm | Touching the safe (a hand or fingertip from 5 cm in front of its door to inside it) → **−15 s**, siren, red beacon in VR; `SAFE,ALARM` → the LCD shows `DON'T TOUCH IT!` / `SAFE ALARM` on red, LEDs flash, the buzzer sounds. Then 3 s grace |
| Defuser | Two knobs: the **left knob picks the slot** (1–4, min to max) and the **right knob the digit** (0–9, min to max); the digit changes on the LCD and in VR at once. Presses **▶** to lock that slot's digit in. Slots go in any order |
| Validation | Quest: correct → digit lights, next digit; wrong → **−15 s**, the digit resets to blank |
| Done | All 4 → the display shows `OPEN`, the door swings 110° → **the key is inside** → `NAV,PAW` |

**Knob → value mapping (firmware):** each control's own two ends, set in Bomboo Control's **Calibration** tab (`CAL,MIN,<DIGIT|SLOT|TILT>` / `CAL,MAX,…` save the reading there in EEPROM, never changed by play; `CAL?` reports raw, ends, position and whether calibrated; `CAL,RESET` forgets them). Uncalibrated, a knob learns its ends from where it rests and the tilt sensor uses ±45°. The ends are stretched to 0–1023, split into equal bands (10 digits or 4 slots), with **hysteresis** (±20 counts at each band edge), a median of 5 samples, smoothing (α = 0.3), and a new band counts once it has held for 250 ms. Pins: the right knob on A1 (it sits in port A0 but uses the port's 2nd line), the left knob on A3. `SLOT,<1-4>` (A→Q) reports the slot; `SAFE,TRY,<slot>,<digit>` the try.

**Why the digit is computed on the Arduino:** the LCD reacts instantly with no Wi-Fi round trip; the Arduino sends `DIAL,<digit>` only when the digit changes, and the Quest moves the VR dial to it (animated over 80 ms so it looks continuous).

```
SAFE   DIGIT 2/4         ← after 2 correct: "37" shown in the code field
[7]  37__  14:59
```

| Message | Direction | Meaning |
|---|---|---|
| `SAFE,HUNT` | Q→A | The hunt: `RADAR  far>near` over the closeness meter (silent) |
| `SAFE,NEAR,<0-9>` | Q→A | The radar's level (0 = silent) |
| `SAFE,ALARM` | Q→A | The safe was touched |
| `SAFE,START,4` | Q→A | The safe is found: enter safe mode, 4 digits (after a reconnect: `SAFE,START,4,37` with the digits already entered); the board answers with `DIAL` |
| `DIAL,<0-9>` | A→Q | Digit under the knob changed |
| `SAFE,TRY,<idx>,<digit>` | A→Q | ▶ pressed |
| `SAFE,OK,<idx>` / `SAFE,BAD,<idx>` | Q→A | Result |

*Edge cases:* ▶ pressed twice quickly → the firmware ignores presses for 400 ms after a try. Knob moved during a pause → the digit updates when resumed. `SAFE` lines outside SAFE mode (late ones) are ignored. A try for a digit that's already done is ignored, so a resent `SAFE,TRY` never costs a penalty twice.

### 4.2 Exhibit 2 — The Glass Wall (Natural History)

**Goal:** lob **3 balls into a moving nest** on top of a glass case before its opening closes (≈ 2 min). (Reworked 13 Dec 2026: the gap in the front pane is gone.)

| | Detail |
|---|---|
| Explorer | Each ball that appears on the stand is grabbed and **lobbed like a basketball** into the twig nest on top of the case, from behind the throw line. The nest slides side to side on a rail: one sweep every **6 s / 4 s / 2.8 s** (Easy/Normal/Hard). A ball in the nest rolls into a **glass tube** at the back; a miss breaks into marble pieces that lie on the floor a few seconds, then shrink away. |
| Defuser | A light **ping-pongs along the LED strip**; a **target zone** (3 LEDs, *default*) is lit dimly. Press **any button** when the light is inside the zone → a sphere spawns |
| Judging | **On the Arduino** (no Wi-Fi delay): HIT if the moving light is in the zone at the button's press edge; MISS otherwise. After any press, a 400 ms lockout (no mashing) |
| Sphere rules | Max **2 spheres** waiting at the dispenser (*default*); a HIT when 2 are waiting is still counted but no sphere spawns until one is used. A sphere that falls on the floor despawns after 5 s |
| The opening | The nest's 2 minutes start when the wing opens; it narrows over the last 20 s. If it closes: a glass dome covers it, **the balls in the tube vanish**, the count goes back to 0, and a new 2 minutes start after 5 s |
| Difficulty | The sweep speeds up after each successful hit (0.9 s → 0.7 s → 0.55 s per sweep, *default*) |
| Done | 3 balls in the tube → its gate opens, they drop into the case, knock the **key** off its perch, and it slides down a chute into the front tray → `NAV,FOSSIL` |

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
| Turns | The Quest holds the turn state. **Explorer's turn:** a blue `YOUR TURN` sign over the stone, the gems lit; the LCD `VR'S TURN` / `WAIT...` on blue, and the console ignores its buttons. **Defuser's turn:** an amber `DEFUSER'S TURN` sign, the gems dim and inert; the LCD `YOUR TURN`. The stone shows only as many carvings as the difficulty's length |
| Error | A wrong step → **−15 s**, the monolith flashes red, the strip flashes red, and the run returns to **Memorise** with the **same sequences** (*default*; Hard: new sequences). Acting out of turn is ignored, with no penalty |
| Done | Full chain → the monolith powers down → the case beside it opens with the **key** → `NAV,PYRAMID` |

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

*Fallback with 2 buttons:* the right knob selects a direction (the LCD shows `▲ ◀ ▶ ▼` with a cursor) and ▶ (B2) confirms it.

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
| Question bank | `QuestionBank.asset`: each question has its text (VR), and **2–4 options** (each row uses the right one and one wrong one, so **2 per row, one per tile**) (each ≤ 12 characters, so `> option   L` fits the LCD) each linked to **L** or **R**, and the correct option. **121 questions** built in, drawn without repeats per run |
| Start | The trial begins only when the Explorer **stands on the start platform** (it pulses blue until then; the LCD shows `WAITING VR`) |
| Explorer | Reads the question shown above the next row aloud (no options in VR). Walks onto the tile the Defuser names |
| Defuser | **Tilts the 3-axis sensor** one way or the other: the LCD shows the two options, each with its side (`L` / `R`). Only tilt counts (the more-tilted of X and Y, ±45°). No button: the option showing is the pick |
| Solid tile | Always the side of the correct option, so the Explorer's step is the real test |
| Picking | Records the choice for the log only: **nothing in VR marks a tile** |
| Wrong tile | It crumbles with a crash, the view flashes red and `YOU FELL!` shows; the LCD shows `FELL! RESTART` / `FROM ROW 1`. **The whole bridge starts again from row 1 with 5 all-new questions**, so answers can't be learnt. No time penalty (the walk back costs time) |
| Done | Crossing row 5 finishes at once (no walk to the far side); the **key** appears ahead of the last row → `NAV,BOMB` |

```
> NILE RIVER   L         ← option 1 of 2, linked to the left tile
OPT1/2 R4  14:59
```

| Message | Direction | Meaning |
|---|---|---|
| `QOPT,<i>,<n>,<L\|R>,<text>` | Q→A | Sent once per option (n lines) when a row starts |
| `QUIZ,ROW,<r>` | Q→A | Row r is live (after the options) |
| `QUIZ,PICK,<i>` | A→Q | Option i is showing (sent when the row starts and on every change) |
| `QUIZ,OK,<r>` / `QUIZ,FALL,<r>` | Q→A | Crossed the row / fell |

*As built (P4):*
- **Layout.** The Egypt wing isn't on a wall: it's the bridge itself, on a strip of free floor 1.5 m wide, preferably along a wall. It's placed before the other wings, which keep 0.35 m clear of it. Start platform (0.5 m), 5 rows at a pitch of 0.4–0.65 m to suit the room, end platform behind railings, then a pylon gate with Case 4. The whole bridge is 3–4.25 m long.
- **Stepping.** The Explorer faces along the bridge; the left tile is on their left. Standing on a tile means the head is over it for 0.25 s and above 0.8 m (a headset put down on a table never steps). Near the centre line is undecided. More than 0.65 m from it is off the side: a fall without a new question.
- **The question** floats over the live row on a stone tablet (`ROW 2 OF 5` + the text, wrapped). The next row's question comes 1.5 s after a cross or a fall, so the Defuser sees `ROW 2 CROSSED!` or `FELL! NEW Q SOON` first. Steps on a row are judged only once its question is up.
- **Long strides.** A step on any row past the live one is judged as the live row (feet aren't tracked).
- **The LCD:**
```
> AMAZON       L        ← the tilt's option and its tile
OPT2/2 R4  14:59
```
- The question bank is `Assets/Bomboo/Data/QuestionBank.asset`: 121 built-in questions (Egypt, natural history, art, science). Options use capitals, digits, spaces and `. ' -` only, up to 12 characters. If fewer than 25 usable questions are left, the defaults are used. `QUIZ`/`QOPT` lines outside QUIZ mode are ignored.

### 4.5 Exhibit 5 — Four-Key Cable Defusal (Main Hall, finale)

**Goal:** plug all 4 cables into the right sockets. (Changed 12 Dec 2026 at the owner's request: there's no code entry.)

| | Detail |
|---|---|
| Cables | The last key opens the bomb's **glass cover**; then **four steel cable boxes** on the walls (one near each wing, placed from the seed) spring open and let down a **simulated hanging cable** each (a Verlet rope from the box to the plug, lying on the floor where it's long). All four look the same, plain black: **nothing on a cable says where it goes** |
| Hint | When the Explorer **grabs a cable**, the LCD shows where it goes: its emblem and socket, e.g. `# PAW -> III` over `CABLE 2` |
| Port clues | The bomb has 4 sockets labelled **I II III IV**. Mapping from the seed; the clue is only on the LCD |
| Defuser | Reads the hint and tells the Explorer the socket. Any button shows the hints found so far again (`HINT k/4`) |
| Explorer | Takes each cable, carries it to the bomb, plugs it into the socket the Defuser names |
| Wrong socket | Sparks, the cable pops out, **−15 s** |
| Done | All 4 correct → `END,DEFUSED` → the Arduino stops the timer → DEFUSED |

```
CABLE DEFUSAL           ← waiting
GRAB CABLE  14:59
# PAW -> III            ← a grabbed cable's hint
CABLE 2     14:59
```

| Message | Direction | Meaning |
|---|---|---|
| `CODE,START,<len>,<count>` | Q→A | Finale mode (len is ignored) |
| `CODE,OK,<cable 1–4>,<EMBLEM>,<socket 1–4>` | Q→A | A cable was grabbed: show its hint |
| `CODE,CLUE,…` | Q→A | Same fields: a hint kept without showing it (resent after a reconnect) |
| `CODE,IN,<cable>` | Q→A | A cable is in the right socket |
| `END,<DEFUSED\|BOOM>` | Q→A | Final state |

- **Cables:** each plug rests inside its box, its cable on a reel that pays out as it's carried and winds back in. The cable lies on the floor and collides with the room and the museum's solid pieces. A plug let go anywhere but a socket glides back into its box (after 0.35 s). Pushed within 8 cm of a socket:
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
| 6 | Finale: how cables are found and placed | No code entry (owner, 12 Dec 2026): each case releases its cable; grabbing it shows emblem → socket I–IV on the LCD |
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
