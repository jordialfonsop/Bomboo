# Bomboo — Core Game & UI

> Working title. A two-player co-op bomb-defusal game where the players know different things. One player has a **real** bomb (Arduino, or for now the virtual bomb on the PC screen). The other sees its **X-ray twin** in mixed reality: Quest 3 passthrough over Link.

This document covers **everything except the puzzles**: roles, layout, the round loop, rules shared by every puzzle, and every UI screen on all three surfaces (LCD, headset, PC). **You design the puzzles yourselves**, and §7 describes the framework they plug into.

---

## 1. Pitch

A box on a table between two players.

- **Hands** (Arduino player) sees the front: a small LCD, two buttons, a knob, two LEDs and a buzzer, plus any modules your puzzles add. It's ticking.
- **Eyes** (headset player) sees the back: in passthrough, the box is overlaid with a holographic **X-ray twin**. It shows things Hands can't see: internals, gauges, markings, and a **field guide** of rules.

Neither can win alone, so they have to talk.

### Design pillars

1. **Split information, shared action.** Puzzles should need facts from both sides. Hands performs the physical actions.
2. **The real object is the controller.** AR shows what you can't see; it doesn't repeat what you already see.
3. **Readable under pressure.** Big text, loud feedback, and every strike explained.
4. **Hardware-agnostic.** The game adapts to whatever the bomb reports it has (§7.3).

---

## 2. Roles

| | **Hands** | **Eyes** |
|---|---|---|
| Sees | LCD text and glyphs, LEDs, physical inputs | The X-ray twin, puzzle holograms, field guide, timer, strikes, progress |
| Hears | Buzzer | Buzzer, plus game audio |
| Does | Presses, holds and turns the inputs (and uses any extra modules) | Reads rules, looks around the twin, calls timings. Can press holograms if a puzzle allows it |
| Cannot | See the twin or the rules | Touch the hardware, or see the LCD (it faces away) |

---

## 3. Physical layout — face to face

```
        [ PC ]  ← Link cable (+ Arduino USB later)
           │
   EYES (seated, Quest 3) ── looks at the BACK
           ▼
   ┌──────── BACK ────────┐
   │   QR code (10 cm)    │
   │  TOP: extra modules?│   LEFT / RIGHT: AR panel sockets
   │ LCD · buttons · …    │
   └──────── FRONT ───────┘
           ▲
   HANDS (seated) ── looks at the FRONT
```

| Face | Physical | AR (for Eyes) |
|---|---|---|
| Front | LCD, buttons B1/B2, knob, 2 LEDs (buzzer inside) | Nothing (Eyes can't see it) |
| Top | Optional extra modules | Socket for holograms floating above the lid |
| Back | QR code, crosshairs, USB exit | "Maintenance hatch" X-ray window plus Eyes' HUD |
| Left / Right | Blank | Sockets for puzzle panels |

- The players sit 0.8–1.2 m apart, and Eyes **stays seated**. The box is fixed to the table.
- **Before the Arduino exists**, the box is a **cardboard stand-in**, and Hands uses the **virtual bomb** on a PC screen or laptop facing them (§6.3). Eyes' experience doesn't change.

---

## 4. Round loop

```
BOOT → LINKING → LOBBY → ARMING → ACTIVE ⇄ PAUSED → DEFUSED | EXPLODED → RESULTS → LOBBY
```

| State | Enter when | Leave when |
|---|---|---|
| BOOT/LINKING | App start | The device says `HELLO` **and** the anchor is locked |
| LOBBY | Linked, or "back to lobby" from results | Hands confirms a mode **and** Eyes presses READY, and the board reports every part the profile expects |
| ARMING | Both ready | A 3-second countdown ends |
| ACTIVE | Armed | All puzzles are solved (→ DEFUSED), the timer reaches 0 or too many strikes (→ EXPLODED) |
| PAUSED | Device disconnected, anchor lost, or headset taken off | The cause clears. The timer is frozen while paused |
| RESULTS | Defused or exploded | Hands presses B2, or Eyes presses "Play again" |

### Rules shared by every puzzle (framework-owned)

- **Timer:** set per mode (§4.1). Each strike can speed it up (`strikeSpeedUp`, default ×1.25, stacking).
- **Strikes:** set per mode (`maxStrikes`, default 3). A puzzle reports a strike **with a short reason**, and the reason is shown to both players.
- **Puzzle sequence:** one puzzle is active at a time, in an order picked from the seed. The LCD is too small to show several at once.
- **Serial tag** *(optional for puzzles)*: each bomb gets a code like `K7-Q2`. Hands sees it while arming and in the LCD corner; Eyes sees `TAG: ?????`. Puzzles can use it to make the players talk.
- **Seed:** every bomb comes from a seed, and results show it so the same bomb can be replayed.

### 4.1 Modes (all values in a `RoundConfig` per mode, tune freely)

| | Training | Easy | Normal | Hard |
|---|---|---|---|---|
| Puzzles per bomb | 1 (pick which) | 3 | 4 | 5 |
| Timer | none | 5:00 | 4:00 | 3:30 |
| Max strikes | ∞ | 3 | 3 | 2 |
| Difficulty passed to puzzles | Easy | Easy | Normal | Hard |

---

## 5. Feedback (framework-owned, used by every puzzle)

| Event | LCD (+ RGB backlight) | Buzzer | LED 1 · LED 2 | Eyes (AR + audio) |
|---|---|---|---|---|
| Tick | timer counts down | click every 1 s (every 0.5 s under 30 s) | — | soft tick at the twin |
| Correct input *(puzzle calls it)* | — | high blip | LED 2 blinks | puzzle visual flashes green |
| Puzzle solved | `MODULE CLEAR` 1 s, green flash | 3 rising notes | LED 2 on 1 s | socket locks, particles, progress dot fills in |
| Strike | `!! STRIKE n/3 !!` + reason, 1 s, red flash | harsh 0.6 s buzz | LED n stays on (strike count) | red vignette flash, twin shakes, reason banner |
| Under 30 s | timer blinks | double ticks | lit LEDs pulse | lights strobe, heartbeat audio |
| Defused | `*** DEFUSED ***`, green | victory jingle | both blink slowly | hatch opens, confetti |
| Exploded | `* * B O O M * *`, red | 1.5 s noise sweep | both on | explosion particles, red tint for 1 s |
| Paused / link lost | `PAUSED` or `LINK LOST` | 3 low beeps | LED 1 blinks if there's no LCD | banner with the cause |

---

## 6. UI specification

There are three surfaces: the **LCD** (Hands), the **headset** (Eyes) and the **PC window** (Hands' virtual bomb, plus the game-master panel).

### 6.1 LCD screens (16×2)

The framework owns these screens. Each box is exactly 16 characters wide. They show on the box's Grove LCD, whose **RGB backlight** also changes colour (green for success, red for strikes and the explosion, amber normally). Menus need only the knob and two buttons: **knob = choose, B2 = confirm, B1 = back**.

```
BOOT / LINKING       LOBBY                WAITING FOR EYES     MODULE MISSING
┌────────────────┐   ┌────────────────┐   ┌────────────────┐   ┌────────────────┐
│BOMBOO v1       │   │MODE  < NORMAL >│   │MODE: NORMAL    │   │MODULE MISSING  │
│WAITING FOR PC  │   │KNOB:MODE  B2:GO│   │WAITING FOR EYES│   │PLUG IN: KNOB   │
└────────────────┘   └────────────────┘   └────────────────┘   └────────────────┘

ARMING               ACTIVE (puzzle area) STRIKE (1 s overlay) MODULE CLEAR (1 s)
┌────────────────┐   ┌────────────────┐   ┌────────────────┐   ┌────────────────┐
│ARMING...     3 │   │PUZZLE AREA (16)│   │!! STRIKE 1/3 !!│   │  MODULE CLEAR  │
│TAG: K7-Q2      │   │PUZZLE ARE▪04:59│   │<reason ≤16>    │   │   NEXT: 2/4    │
└────────────────┘   └────────────────┘   └────────────────┘   └────────────────┘

DEFUSED              EXPLODED             RESULTS              LINK LOST / PAUSED
┌────────────────┐   ┌────────────────┐   ┌────────────────┐   ┌────────────────┐
│*** DEFUSED *** │   │* * B O O M * * │   │GRADE A  STRK 1 │   │   LINK  LOST   │
│TIME LEFT 02:13 │   │B2: RESULTS     │   │SEED 4821  B2=OK│   │CHECK USB CABLE │
└────────────────┘   └────────────────┘   └────────────────┘   └────────────────┘
```

**The puzzle area** while a puzzle is active:
- **Row 0:** all 16 characters belong to the puzzle.
- **Row 1, columns 0–9:** the puzzle's.
- **Column 10:** a strike-pip glyph. Custom glyph slot 7 is redrawn to show 0–3 pips.
- **Columns 11–15:** the `MM:SS` timer.

**Custom glyph slots:** 0–6 are free for puzzles, and slot 7 belongs to the framework.

**Serial tag:** if the bomb uses one, it's shown while arming. A puzzle can also put it in its own area.

### 6.2 Headset UI (Eyes)

**Visual language**
- Text is at least **3 cm tall at 1 m**. Materials are emissive and bright, because dark colours look muddy over passthrough.
- Colours:
  - **amber:** information
  - **cyan:** interactive
  - **green:** success
  - **red:** danger

**Interaction:** a controller ray plus the trigger. Hand pinch is optional, added later through Meta's Interaction SDK.

| Element | Where | Content / behaviour |
|---|---|---|
| **Scan prompt** | Head-locked, lazy-follow | "Look at the back of the bomb", a reticle, and a stabilising ring → "Locked ✓". After 10 s with no QR: "Can't find the QR? Press **A** to calibrate" |
| **Calibration prompts** | Head-locked | "Touch the LEFT crosshair with the controller tip, pull trigger" → then RIGHT → "Locked ✓" |
| **Status chips** | Above the twin in the lobby | `BOMB ✓/✗` (device), `ANCHOR ✓`, `MODE: NORMAL` (mirrors Hands' choice) |
| **READY button** | A hologram on the lid, Eyes' side | A large cyan button; pressing it shows "Waiting for Hands" until Hands confirms |
| **Twin HUD** | Back panel (hatch) | A large timer, strike pips, **progress dots** (● solved, ◉ active, ○ waiting), and `TAG: ?????` |
| **Puzzle sockets** | Top / Back / Left / Right / Above | The active puzzle's visual. The active socket glows, and solved sockets dim and turn green |
| **Field guide panel** | Fixed to Eyes' left of the box, turns to face Eyes on the Y axis | Header: puzzle name + "2/4". Body: the active puzzle's **card** (rich text, tables, optional image). Footer: a list of the bomb's puzzles and their status. Scrolls with the thumbstick if a card is long |
| **Banners** | Head-locked, top of view | `PAUSED: Bomb disconnected` / `Anchor lost, re-scan (B)` / strike reasons |
| **Strike feedback** | Full view | A 200 ms red vignette, plus the twin shakes |
| **Results panel** | Above the twin | Result, grade, time left, strikes, a **time per puzzle** table, the seed, and **[Play again]** / **[Lobby]** buttons |
| **Re-scan** | Controller **B** | Unlocks the anchor and goes back to the scan prompt |

### 6.3 PC window

**In virtual mode it's Hands' bomb**, full-screen, and it never shows the headset's view. Parts come from the active profile:

```
┌───────────────────────────────────────────────────────────────┐
│  ● ●  LED 1 · LED 2 (if in profile)                           │
│  ┌─────────────────────────────────────┐                      │
│  │ 16×2 LCD, pixel-accurate, 5×8 cells │         ◯  KNOB*     │
│  │  (green backlight, dark pixels)     │      (drag / wheel)  │
│  └─────────────────────────────────────┘                      │
│                                                               │
│        [   B1   ]          [   B2   ]          (+ any more)   │
│          key 1              key 2                             │
│                                       Grove-Current · F1 GM   │
└───────────────────────────────────────────────────────────────┘
   * shown only if the active profile has that part
```

**In hybrid mode** (a fallback, e.g. if the LCD cable is out) the real board provides everything else, so the PC only draws what's missing, here the LCD, as large as possible, facing Hands:

```
┌───────────────────────────────────────────────────────────────┐
│                                                               │
│  ┌───────────────────────────────────────────────────────┐    │
│  │                                                       │    │
│  │       16×2 LCD, pixel-accurate, filling the screen    │    │
│  │                                                       │    │
│  └───────────────────────────────────────────────────────┘    │
│                                                               │
│  Real board: B1 B2 knob LEDs buzzer ✓  LCD ✗   hybrid · F1 GM │
└───────────────────────────────────────────────────────────────┘
```

- Buttons are at least 120 px, with pressed and held states, labelled from the profile (B1, B2…). Keys `1`, `2`… work too, and a held key counts as a held button.
- The knob is drawn big: drag up or down, or use the mouse wheel. It shows its position, never a value.
- The buzzer plays through the PC speakers (SETUP_GUIDE §2.5).

**With the real Arduino**, the window shows a neutral "Bomboo is running" screen.

**Game-master panel (F1):** device and capabilities, COM status, anchor status, state, **spoiler toggle** (the current solution), protocol log, profile switcher, **force solve**, **add strike**, **restart with seed**, and **puzzle sandbox**. Close it during play.

---

## 7. Puzzle framework (what your puzzles plug into)

### 7.1 What a puzzle is

Each puzzle is a C# class plus a prefab. This is what it gets and what it provides:

| It **receives** | It **provides** |
|---|---|
| A seeded RNG, the difficulty, the serial tag, strike count, time left, capabilities | `Name`, `RequiredCaps`, optional `Variants` keyed by capabilities |
| Button down/up with timestamps, plus a hold-duration helper | **LCD content** for its area (§6.1) and up to 7 custom glyphs |
| Dial value (0–1, smoothed), wire pulled/inserted | **Sounds** (stored patterns or raw tones) and LED requests |
| `OnEyesInteract(id)` when Eyes presses one of its holograms | An **AR visual prefab** for one or more sockets |
| `Tick(dt)` for anything time-based | A **field guide card** for each difficulty |
| | `Solved()`, `Strike(reason)`, and `Correct()` for feedback |

### 7.2 Lifecycle

```
Generate(rng, ctx)  →  OnActivate()  →  [ OnInput(e) | OnEyesInteract(id) | Tick(dt) ]*  →  Solved / Strike  →  OnDeactivate()
```

- `Generate` must be **deterministic from the seed**. Same seed, same puzzle.
- A strike doesn't end the puzzle unless the puzzle wants it to. The puzzle decides whether to reset its progress.
- A puzzle can't touch the timer, the anchor or other puzzles. It only uses the API.

### 7.3 Hardware-agnostic by design

- The device reports its parts. Today's Grove board: `BTN:2,POT:1,LED:2,BUZ,LCD:RGB`. New modules get new names.
- A puzzle declares its **required** parts, and optionally **variants**, e.g. "dial if present, otherwise two buttons".
- `ModulePicker` only uses puzzles that the current device can run.
- The virtual bomb can **pretend to be any kit**, so you can test what your puzzles need before buying parts. **Hybrid mode** mixes the real board with virtual parts it doesn't have.
- What to add to the Grove kit is decided at **Gate H** by combining what your chosen puzzles require (IMPLEMENTATION_PLAN, A7). Free ports: D2, D8, A0, A2, A3, plus I2C (HARDWARE.md §8).

### 7.4 Authoring tools the framework provides

- **New Puzzle wizard** (`Bomboo → New Puzzle…`): creates the class, a config ScriptableObject, the prefab and an empty field guide card from a template.
- **Puzzle Sandbox scene:** runs one puzzle on its own, with the virtual bomb plus an AR preview. You can set the seed, difficulty and capability profile, and restart instantly.
- **Generic tests:** if the puzzle implements an optional `ISolver` (given a generated puzzle, return the correct inputs), the framework runs it across **10,000 seeds** to check every puzzle is solvable.
- **Test Puzzle** (a framework placeholder): Eyes sees a number on a socket (1 or 2, or a knob position), and Hands presses that button or turns the knob there. It exists only to test the pipeline end to end, and is hidden in release builds.

### 7.5 Checklist for each new puzzle

1. [ ] Generated with the wizard. Rules are written in the field guide card for each difficulty.
2. [ ] `RequiredCaps` (and variants) declared.
3. [ ] LCD content fits the puzzle area, and it uses only glyph slots 0–6.
4. [ ] The AR visual is readable from Eyes' chair: text ≥ 3 cm at 1 m, on the agreed sockets.
5. [ ] Every strike has a clear reason of 16 characters or fewer.
6. [ ] Deterministic from the seed. The `ISolver` fuzz test passes, if a solver exists.
7. [ ] Played in the Sandbox with each relevant profile, then in a full round with the headset.

---

## 8. Onboarding

- **Training mode:** one chosen puzzle, no timer, no strike limit. A "how to talk" card is open: "Hands describes, Eyes decides."
- **Button labels:** each button has a printed label (**B1**, **B2**, or a colour name if you add coloured caps or stickers, always with the label too, for colour-blind players). The labels come from the device profile, so the AR, the LCD and the field guide always match the box.

## 9. Scoring

- **Grade** from time left and strikes: **S** (no strikes and over 50 % of the time left), then **A**, **B**, **C**. "Survived" means defused on the last allowed strike.
- Results show the seed, the time, strikes and time per puzzle. They are also written to CSV for playtest analysis.

## 10. Playtest questions (framework-level)

1. Do players find and read the field guide without being told?
2. Is the LCD readable from Hands' chair, and the twin HUD from Eyes'?
3. Are strike reasons clear enough that players know what went wrong?
4. Does the anchor stay aligned for a whole session?
5. Can a new pair go from the lobby to a result without help?
