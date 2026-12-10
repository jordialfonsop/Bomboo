# Bomboo — Game Design Document

> Working title. Two-player asymmetric co-op bomb defusal: one player has a **real** bomb (Arduino), the other sees its **X-ray twin** in mixed reality (Quest 3 passthrough over Link).

---

## 1. Pitch

A cardboard box on a table. It has a tiny LCD, a buzzer, four coloured buttons, a dial and four jumper wires sticking out of it. It is ticking.

- **Hands** (Arduino player) can touch the bomb, read its LCD and hear it, but has no idea what's inside it.
- **Eyes** (headset player) sees the same box in passthrough, overlaid with a holographic **X-ray twin**. It shows the internal wiring, hidden markings, live gauges and a field guide of defusal rules. Eyes can't touch the hardware.

The only way to win is to talk. Every module is built so that **neither player can solve it alone**.

### Design pillars

1. **Split information, shared action.** Every module needs at least one fact from each side. Hands always performs the final physical action.
2. **The real thing is the controller.** Physical inputs (dial, wires, buttons) carry the tension. AR shows what you can't see, not what you could already see.
   Hands sees the front; Eyes sees the back and inside.
3. **AR has to earn its place.** Each module uses something only AR can do: seeing inside the box, data placed in space around it, or a live overlay on the real object.
4. **Readable chaos.** Short rounds (3–5 min), loud feedback, and each strike clearly explained.

---

## 2. Roles and information split

| | **Hands** (Arduino) | **Eyes** (Quest 3) |
|---|---|---|
| Sees | 16×2 LCD text and custom glyphs, physical wires, button colours | X-ray twin: internals, wire colours and routing, gauges, scopes, glyph panels on each face, **field guide** rule cards, strikes, active module |
| Hears | Buzzer (ticks, chirps, alarms) | Buzzer in the room, plus spatial game audio in the headset |
| Does | Presses and holds buttons, turns the dial, pulls wires | Reads rules, walks around the twin, calls timings. Can poke a few virtual elements in optional modules |
| Cannot | See inside the bomb or read the rules | Touch the hardware or see the LCD (it faces away from them) |

The table layout keeps the information split honest: the LCD and buttons face Hands, and Eyes only ever sees the **back** of the box.

---

## 3. Physical setup — face to face

```
   [ PC ]──Link cable──┐
   [ USB to Arduino ]──┼──────────────┐
                       │              │
        EYES (seated, Quest 3)        │
                 │  looks at BACK panel
                 ▼                    │
        ┌──────────── BACK ─────────┐ │
        │      [ QR code 10 cm ]    │◄┘ USB exits the back
        │                           │
  LEFT  │  TOP LID: 4 jumper wires  │  RIGHT
        │                           │
        │ LCD · R B Y G · dial · LED│
        └──────────── FRONT ────────┘
                 ▲
                 │  looks at FRONT panel
        HANDS (seated)
```

**Box faces**

| Face | What's on it | Who sees it |
|---|---|---|
| **Front** | 16×2 LCD, 4 buttons (R B Y G), dial, strike/solved LEDs | Hands only |
| **Top lid** | 4 removable black jumper wires, numbered 1–4 | Both. Hands reaches over to pull them, and Eyes sees the X-ray overlay on them |
| **Back** | Printed **QR code** (~10 cm, matte), USB cable exit | Eyes (tracking + "maintenance hatch" in AR) |
| **Left / Right** | Blank. AR glyph panels are drawn here | Eyes, by leaning to the side |

**Rules of the table**
- The players sit facing each other across a table, about 0.8–1.2 m apart. Eyes **sits**, which keeps the Link cable safe and the QR view stable.
- The box is fixed to the table with velcro or putty, back panel square to Eyes. The QR pose is scanned once and locked (see TECHNICAL_PLAN §3.4).
- The PC sits on Eyes' side. Both the Link cable and the Arduino USB run there, so Hands' side stays clean.
- Eyes may lean and look around the sides and top, but never reaches over to the front. Hands may only touch the front panel and the wires on the lid.
- **What Eyes sees in AR:** the back panel turns into a holographic "maintenance hatch". Through it you see the glowing internals: circuit traces, the module gauges and the wire routing. Holograms rise above the lid (the oscilloscope, the pressure gauge), the side faces carry glyph panels, and the field guide floats beside the box on Eyes' side.
- The one shared physical element is the wires on the lid. That's where the twin lines up with the real hardware: Eyes sees the X-ray colours painted onto the real black jumpers that Hands is about to pull.

---

## 4. Round structure

```
BOOT → LINKING → LOBBY → ARMING (3-2-1) → ACTIVE → DEFUSED | EXPLODED → RESULTS → LOBBY
```

| State | Hands (LCD/buzzer) | Eyes (AR) |
|---|---|---|
| LINKING | `BOMBOO v1` / `WAITING FOR PC` | "Look at the QR code" prompt, scan reticle |
| LOBBY | Difficulty menu: ◄/► with RED/BLUE, confirm with GREEN. `INSERT ALL WIRES` if any wire is out | Twin visible and idle, status: Arduino ✓, Anchor ✓ |
| ARMING | `ARMING... 3` with rising beeps | Twin shell closes, lights go red |
| ACTIVE | Current module's screen, timer on row 2, tick every second | Twin with all modules, active one highlighted, field guide panel |
| DEFUSED | `DEFUSED  02:13` + victory jingle | Shell opens, confetti and green glow |
| EXPLODED | `* * BOOM * *` + noise burst | Flash and particles, red-tinted passthrough for 1 s |
| RESULTS | Grade, time and strikes | Same, plus the **seed** so a bomb can be replayed |

### Bomb-wide rules
- **Timer:** counts down on both the LCD and the twin. Under 30 s the ticks double and the twin's lights strobe.
- **Strikes:** 3 strikes = explosion. Each strike plays a harsh buzz, shows `STRIKE 1/3` on the LCD for 1 s, and speeds the timer up by 25 %.
- **Serial tag:** while arming, the LCD shows a 5-character tag (e.g. `K7-QE`) and keeps it in the corner of the module screens. Eyes only sees it as `TAG: ?????` and must ask for it, because several rules depend on it (vowel or not, last digit odd or even…). That forces the first conversation.
- **Module order:** modules run **one at a time** in a fixed sequence, because a 16×2 LCD can't show several at once. The twin shows every module, with the active one lit and the solved ones green.

### Difficulty

| | Easy | Normal | Hard |
|---|---|---|---|
| Modules | 3 | 4 | 5 |
| Timer | 5:00 | 4:00 | 3:30 |
| Strikes allowed | 3 | 3 | 2 |
| Rule complexity | 1 condition | 2 conditions | 2 conditions + a twist (see each module) |
| Global event | — | — | *Interference* (§6) |

Each round is generated from a **seed**, so the same seed gives the same bomb. That makes rematches and debugging easy.

---

## 5. Modules

Each module lists the hardware it uses, what each player gets, how it's solved, what causes a strike, and how it scales.

### 5.1 Frequency Lock — *dial + buzzer + AR oscilloscope*
- **Hands:** LCD shows `FREQ LOCK  [TAG]` / `TUNE & COMMIT`. Turning the dial changes the buzzer's chirp pitch, played every 0.4 s while the dial moves.
- **Eyes:** a holographic oscilloscope rises out of the twin. It shows a **target waveform** in white and the **live waveform** in red, which follows the dial in real time. When they match within tolerance, the trace turns green.
- **Solve:** Eyes talks Hands in ("left… slower… stop"). Then Hands presses the commit button. *Which* button comes from the field guide, e.g. "Tag has a vowel → BLUE, otherwise RED".
- **Strike:** committing outside tolerance, or with the wrong button.
- **Scaling:** tolerance narrows. On Hard the target drifts slowly, so you have to commit fast.
- **No-dial variant:** RED/BLUE step the frequency down/up.

### 5.2 Glyph Relay — *LCD custom characters + walking around the twin*
- **Hands:** the LCD shows 4 strange glyphs. They are custom 5×8 characters from an original pool of ~12 easy-to-describe shapes (fork, ladder, eye, hook, comb…). Hands must describe them out loud.
- **Eyes:** 4 engraved panels appear on the faces Eyes can see: **back, left, right and the top lid** (never the front, which is Hands' side). Each panel lists 6 glyphs, each with a colour. Only **one panel** contains all 4 described glyphs. Eyes has to lean left, right and over the box to check them all, which uses AR space in a way a flat screen can't.
- **Solve:** Hands presses the buttons in LCD order (left to right), using the colours from the correct face.
- **Strike:** a wrong button. Correct presses so far are kept.
- **Scaling:** Normal adds decoy faces with 3 of the 4 glyphs. On Hard, one glyph blinks, meaning "reverse the order".

### 5.3 Live Wires — *physical jumper wires + X-ray overlay*
- **Hardware:** 4 removable jumper wires on the **top lid**, physically **all the same colour** (black), numbered 1–4 on stickers that face both players.
- **Hands:** sees four identical wires. LCD: `LIVE WIRES` / `PULL ONE  [TAG]`.
- **Eyes:** the X-ray paints each real jumper with its *internal* colour and shows where it runs (detonator, capacitor, decoy) as glowing traces down into the box.
- **Solve:** the field guide gives a short rule table over colours, routing and the serial tag. Eyes works out which number to pull, and Hands pulls it.
- **Strike:** pulling the wrong wire. That wire stays out, and the module picks a new rule from the remaining wires.
- **Reset:** in the lobby, all 4 wires must be plugged back in, or the round won't start.
- **No-wire variant:** the wires are virtual. Eyes "cuts" one with a controller or pinch while Hands holds the button named by the guide (the "safety").

### 5.4 Pressure Valve — *hold a button + buzzer ticks + AR gauge*
- **Hands:** LCD shows `PRESSURE VALVE` / `HOLD: ?`. Eyes says which button to hold (from a rule). While it's held, the buzzer ticks faster and faster.
- **Eyes:** a big pressure gauge on the twin. The needle rises non-linearly with some wobble, and there is a green **release band**.
- **Solve:** Eyes shouts "release!" while the needle is in the band. Hands hears only the ticks, which give a rough sense of timing, so trust matters.
- **Strike:** holding the wrong button, releasing outside the band, or letting the needle reach the top.
- **Scaling:** the band gets narrower. On Hard the band moves while the needle rises.

### 5.5 Sync Window — *changing LCD number + hidden AR rule*
- **Hands:** the LCD shows a 2-digit number that changes every 1.2 s.
- **Eyes:** the twin shows a **divisor** and a **button colour**. The rule is "Press GREEN when the number is divisible by 7." Eyes can't see the number, and Hands doesn't know the rule.
- **Solve:** Hands reads each number aloud, and Eyes calls "now!". It takes 3 correct presses in a row.
- **Strike:** pressing on a wrong number. The streak resets.
- **Scaling:** the numbers change faster, and Hard needs 4 in a row.

### 5.6 (Optional, later) Bonus module slot
Keep the module system open for ideas such as a light-sensor module ("cover the sensor when…") or a tilt switch ("don't move the bomb while…").

---

## 6. Global events (Hard)

- **Interference:** about every 60 s, the LCD shows garbage characters for 3 s *and* the twin fills with static. Nobody can read anything. The players have to pause, which keeps them from settling into a calm rhythm.

---

## 7. Feedback table ("juice")

| Event | LCD | Buzzer | LEDs (optional) | AR / headset audio |
|---|---|---|---|---|
| Tick | timer updates | short click each 1 s (0.5 s under 30 s) | — | soft tick at the twin |
| Correct input | `OK` flashes | high blip | green blink | module part lights green |
| Module solved | `MODULE CLEAR` 1 s | rising 3 notes | green 1 s | panel locks, small particles |
| Strike | `STRIKE n/3` 1 s | harsh 0.6 s buzz | red LED n on | red flash, the shell shakes |
| < 30 s | timer blinks | double ticks | red pulses | lights strobe, heartbeat audio |
| Defused | `DEFUSED mm:ss` | victory jingle | all green | shell opens, confetti |
| Exploded | `* * BOOM * *` | 1.5 s noise sweep | all red flash | explosion VFX, red passthrough tint |
| Link lost | `LINK LOST` | 3 low beeps | — | "Arduino disconnected" banner, game paused |

---

## 8. Onboarding

- **Training bomb:** 1 module (Pressure Valve), no timer and no strikes. The field guide opens with a "how to talk" card ("Hands describes, Eyes decides").
- **Field guide** in AR: a panel floating beside the twin with one card per module. Only the active module's card is expanded. Text is large, because passthrough plus small text is hard to read.
- **Button labels:** each button has a coloured cap *and* a printed letter (R/B/Y/G) for colour-blind players. The AR twin uses the same letters.

---

## 9. Scoring

- **Grade** comes from time left and strikes: S (no strikes, > 50 % time left), then A, B, C. "Survived" means defused on the last strike.
- Results show the seed, time, strikes and per-module solve times. These are also logged to CSV on the PC for playtest analysis.

---

## 10. Playtest questions

1. Do players talk in the first 10 s? (The serial tag should make them.)
2. Which module causes the most strikes, and is it the rules' fault or the hardware's?
3. Does Eyes actually lean around the box in Glyph Relay, or are the side panels too hard to see?
4. Can Eyes read the field guide comfortably through passthrough at arm's length?
5. Does the wire overlay stay on the real wires for a whole round, with no visible drift?
6. Is the round length right, i.e. do pairs want to play again immediately?

---

## 11. Rule sheets v1

These are the exact rules to implement. Each module's **field guide card** in AR shows the rules for the current difficulty, and the generator has to produce bombs where the rules always resolve to exactly one correct answer.

### 11.1 Shared facts

- **Serial tag:** format `L D - L D` (letter, digit, dash, letter, digit), e.g. `K7-Q2`. Letters exclude I and O, so they can't be confused with 1 and 0. "Vowel" means A, E or U.
  - Hands sees it on the LCD during arming, and in the top-right corner of every module screen.
  - Eyes sees only `TAG: ?????` on the twin.
- **Buttons:** R (red), B (blue), Y (yellow), G (green). The LCD, field guide and twin always use these letters.
- **Timer speed:** each strike multiplies it by 1.25, and the effect stacks.
- **Module pick:** the seed picks N modules from the pool without repeats and orders them randomly. Live Wires is left out if `hasWires = false` in the config.

### 11.2 Frequency Lock

| Parameter | Easy | Normal | Hard |
|---|---|---|---|
| Dial → pitch | 200–2000 Hz, log scale | same | same |
| Tolerance | ±6 % | ±4 % | ±3 % |
| Target drift | none | none | 1 %/s, bounces between limits |

- The scope frame on the twin is drawn in one random colour (R/B/Y/G). Only Eyes sees it.
- **Commit rule** (first match wins):
  1. The tag contains a vowel → **B**
  2. The scope frame is yellow → **Y**
  3. Otherwise → **R**
  - *Hard twist:* if the bomb already has a strike, press **G** instead.
- **Strike:** committing with the wrong button, or while out of tolerance.

### 11.3 Glyph Relay

- **Glyph pool** (5×8 LCD characters, original pixel art): fork, ladder, eye, hook, comb, key, bell, moon, house, snake, tree, anchor. The names are for us; players will invent their own, which is half the fun.
- **The LCD** shows 4 distinct glyphs.
- **The panels:** 4 panels (back, left, right, top), each with 6 glyphs and a colour per glyph.
  - **Easy:** exactly one panel has all 4, and the others share at most 2.
  - **Normal/Hard:** decoy panels with exactly 3 of the 4.
- **Solve:** press the colour of each LCD glyph, as given on the correct panel, in LCD order from left to right.
  - *Hard twist:* if any glyph on the LCD is blinking, go right to left.
- **Strike:** a wrong button. Correct presses so far are kept.

### 11.4 Live Wires

- **Internal colours:** Red, Blue, Yellow, White. **Routes:** DET (detonator), CAP (capacitor), DECOY.
- Wire numbers 1–4 are printed on the lid, left to right as Hands sees them. The twin uses the same numbers.

**Easy** (first match wins):
1. No red wires → pull **wire 2**
2. Exactly one white wire → pull **the white wire**
3. Otherwise → pull **the last red wire**

**Normal / Hard** (first match wins):
1. The tag's last digit is odd **and** there is more than one blue wire → pull **the last blue wire**
2. Exactly one wire runs to CAP → pull **that wire**
3. No red wires → pull **wire 2**
4. Wire 1 is yellow **and** the tag has a vowel → pull **wire 4**
5. Otherwise → pull **the first wire that runs to DECOY**, or **wire 3** if none do

*Hard twist:* never pull a wire that runs to DET. If the rule points at one, pull the next wire to its right that is still in and doesn't run to DET (after wire 4 comes wire 1). The generator never makes more than 2 DET wires.

**Strike:** pulling the wrong wire. The module then re-evaluates the rules using only the wires still in.

### 11.5 Pressure Valve

- **The valve plate** on the twin shows a word (VENT / SEAL / PURGE) and a valve colour.
- **Hold rule:**
  - VENT → hold **the valve's colour**
  - SEAL → hold **G**
  - PURGE → hold **B** if the tag's *first* digit is even, otherwise **Y**
- **The needle** rises along a random curve, reaching the top in 4–7 s.

| Parameter | Easy | Normal | Hard |
|---|---|---|---|
| Release band (share of the gauge) | 25 % | 15 % | 10 %, slides slowly |

- **Strike:** holding the wrong button for more than 300 ms (shorter presses are ignored as accidents), releasing outside the band, or the needle reaching the top.

### 11.6 Sync Window

- **The LCD** shows a number from 10 to 99.
- **The twin** shows a divisor d (from 3 to 9) and a button colour C.
- **Rule:** press **C** while the number is divisible by **d**. There is a 200 ms grace period after the number changes.
  - *Hard twist:* never press on a number whose two digits are the same (e.g. 33, 77).
- **Guarantee:** the generator makes a valid number appear at least once every 4 numbers.
- **Strike:** pressing on an invalid number or with the wrong button. This resets the streak. Missing a valid number has no penalty.

| Parameter | Easy | Normal | Hard |
|---|---|---|---|
| Number changes every | 1.2 s | 1.0 s | 0.8 s |
| Correct presses in a row needed | 3 | 3 | 4 |

### 11.7 Interference (Hard)

- Every 50–70 s, for 3 s: the LCD shows random characters, the twin fills with static, and inputs are ignored.
- Strikes can't happen during interference, and the timer keeps running.
