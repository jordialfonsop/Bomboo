# Bomboo — Part 3: Visuals Plan

Every visual the game needs: environments, props, interactive pieces, state changes, effects, UI, the player's hands, and the hardware visuals (LCD icons, backlight and LED strip). The **style direction** is in §0 (a night-time natural-history museum); this plan lists *what* to make and the rules it must meet, and the **style-brief gate** still comes before final art, to confirm the details after the greybox playtests.


## 0. Style direction (given 11 Dec 2026)

**A grand natural-history museum after closing time**, with the feel of the film *Night at the Museum*: marble halls, brass and dark wood, glass display cases, big skeletons and dioramas, Egyptian and Renaissance galleries, all in warm pools of lamplight with the rest of the building in moonlit blue shadow. Playful and full of wonder rather than scary. All designs are **original**: no characters, logos, sets or music taken from the film.

**How it works over passthrough** (Bomboo is mixed reality on the real room, STRUCTURE_PLAN §5–7):

| Layer | What the Explorer sees |
|---|---|
| **The real room, dimmed** | Passthrough darkened and tinted cool blue (the `OVRPassthroughLayer` colour controls) so the room reads as "the museum at night". Brightness is a comfort setting, never black |
| **Museum dressing on the real walls** | Each wing claims a real wall: wainscoting and a marble or painted panel, a carved archway frame with the wing's name on a brass plaque, wall lamps, gilded frames. It sits on the wall and never hides the floor |
| **Windows into the museum** | Where a wall is free, a framed opening shows a deep virtual gallery *behind* the wall (a stencil portal): the whale skeleton, the dinosaur, the Egyptian hall. This gives the museum its scale without needing a big room |
| **Free-standing pieces on the floor** | Display cases, pedestals, the bomb, velvet-rope stanchions, the chasm in Exhibit 4. Kept low and few so the real floor stays readable and safe |
| **Light** | Warm spotlights on whatever is active; the active wing glows, sleeping wings are dark, solved wings get a soft gold light. The bomb has its own red/amber glow |

The wing themes below already match this direction. The environment shells in §2 (Main Hall, 8 × 8 m wings) were written for a fully virtual museum: in MR they become the wall dressing, the portals and the floor pieces above, sized to the real room. The greybox (P2) keeps the colour coding in §1; the style frame (P6) takes one wing to final quality.

**As built (first art pass, 12 Dec 2026).** The greybox is replaced by detailed pieces made entirely in code, so every design is original and no art is imported: `Editor/Art/MeshKit` (bevelled boxes, lathes, mitred mouldings, extrusions, tubes and ropes, the pit), `TextureKit` (tileable marble, walnut, brushed brass, sandstone with carved original glyphs, basalt with ammonite reliefs, rock, papyrus, iron, enamel, an original landscape painting, the safe dial, the four emblem medallions, each with a normal map) and `Look` (URP materials and TextMeshPro text). Footprint rule: **dressing goes on the wall, and the floor keeps only what gameplay needs.**
- **Every wall wing:** a slim gilded arch on the wall framing the set-piece (open, so the real wall shows) with a warm light strip inside it that wakes with the wing, the wing's emblem medallion at the keystone, two brass sconces, and the wing's sign (walnut and brass) with its status text. The display case is a glass **vitrine on a wall shelf** (brass posts, velvet cushion, the emblem coin, a glazed walnut lid on brass hinges) with its brass plaque on the shelf edge. No floor plinths or wall panels any more.
- **Safe:** an original oil landscape in a carved gilt frame hinged over a green-black enamel safe with a gold pinstripe, a silvered dial and steel knob, jewel lamps in brass bezels.
- **Glass wall:** a brass-framed glass partition on a walnut base with a cornice; the red dome button in a brass bezel on the wall; a turned brass ball stand with cups; a brass throw-line inlay; marble balls.
- **Monolith:** a carved basalt stele on a dark marble base with glowing arrow carvings, gem progress studs, an oil-lamp turn light, the eye gem and a ledge with the four colour gems (the separate floor pedestal is gone).
- **Trials of Maat:** a narrower bridge (1.2 m) over a pit that looks sunk into the real floor (rock walls fading to black), carved sandstone tiles, brass stanchions with velvet ropes, two small obelisks with a papyrus banner, Case 4 on a sandstone pedestal, and the question on a lit papyrus tablet.
- **Main Hall:** one turned marble pedestal (about 0.5 m of floor) carries everything: the bomb (iron casing with brass straps and rivets, amber timer behind glass, a caged warning lamp, copper pipes, four socket collars with numerals) and a walnut lectern with the START and RESUME buttons and the finale instructions; the status board is dark glass in a brass frame. The two side pedestals are gone.
- **Wrist menu:** dark glass in a brass frame with brass buttons.
- **Portal windows:** up to two gilded arched windows on free stretches of real wall (`MuseumLayout.PlacePortals`: away from the wings, doors and the Main Hall, with a clear view), each looking into a deep gallery behind the wall: **the Hall of Giants** (a panelled hall with pendant lamps and a mounted long-necked skeleton, an original design) and **the Hall of the Two Lands** (an Egyptian hall of papyrus columns under a starry ceiling, a gilded coffin on a dais and braziers). The window's mask (`Bomboo/Portal Mask`) marks its pixels in the stencil buffer; the galleries are on the "Portal Interior" layer, which a Render Objects feature on every URP renderer draws only there, so they never cover the real room. Set up by `PortalSetup`.
- **Lamps on the Quest:** the Android quality level ("Performant") had additional lights switched off, so the wing lamps, case lights and hall spotlight did nothing on the device. Every URP level now has per-pixel additional lights (3 per object), and the editor pictures render at the Quest's level.
- **Lettering:** EB Garamond (SIL Open Font License 1.1, from the Google Fonts repository; the licence is in `Art/Fonts/EBGaramond-OFL.txt`) for signs, plaques, cards, the papyrus questions and the socket numerals, as a static TextMeshPro atlas of Latin-1 plus the game's punctuation, with slightly thickened strokes for the headset. The bomb's timer and the wrist menu keep the plain sans (LiberationSans), which is also the fallback for any other character.
- **90 Hz and the budget check (§8):** the app now asks the Quest for 90 Hz (`DisplayRate`); it had been running at the default 72. Measured on the device with `PerfTour` (results in §8): every view holds 90 fps with the GPU well inside its 11.1 ms.
- **Still to come:** the same check with someone wearing the headset and moving around (the tour's views are fixed), and fewer draw calls in the Main Hall and on the bridge if later art adds more.

---

## 1. Process

```
Greybox (built with the mechanics) ─► STYLE BRIEF GATE ─► style frame: one wing ─► art bible ─► production by area ─► lighting bake ─► performance pass
        │                                   ▲
        └── playable with blockouts ────────┘  you provide the style here
```

| Step | Output | Notes |
|---|---|---|
| **Greybox** | Every area and interactive piece as simple shapes with correct **size, position and collision** | Done during the mechanics work. Colour coding only: grey = static, cyan = interactive, yellow = floor markings, red = hazard |
| **Style brief gate** | Your style direction: references, mood, realism level, palette, any "night at the museum" tone | **Nothing below this line starts before it** |
| **Style frame** | One wing (suggested: Natural History, as it has the most varied pieces) taken to final quality on the Quest | Proves the look runs at 90 Hz before the rest is built |
| **Art bible** | Palette, materials list, texel density, lighting rules, UI style, icon style | One page, so everything after it is consistent |
| **Production** | Main Hall → wings 1–4 → finale pieces → effects → UI | In the order the game is played, so playtests always have the next piece |
| **Lighting bake + performance pass** | Lightmaps, light probes, occlusion, LODs | Measured on the device (§8) |

**Sourcing** (decided after the brief): each asset is either **custom-made**, from an **asset kit** (Asset Store / Fab), or **procedural/shader-only**. The tables below suggest a likely source; treat it as a starting point.

---

## 2. Environment

### 2.1 Main Hall (central hub, ~12 × 12 m)

| Item | Purpose | Likely source |
|---|---|---|
| Hall shell: floor, columns, ceiling (dome or skylight), archways to the 4 wings | The hub; sightlines into every wing | Custom modular kit |
| **4 glass display cases** | One per wing; locked → unlocking → open (§4) | Custom |
| **Bomb on a pedestal** | Countdown display, 4 numbered/coloured sockets (I–IV), status lights | Custom (hero asset) |
| **Start marker** | Where the Explorer stands in the lobby | Decal + shader |
| Lobby START pedestal | Poke-to-start | Custom |
| Benches, signage frames (blank until a wing is done), rope barriers | Dressing; barriers mark where the walkable floor ends | Kit |

### 2.2 The four wings (~8 × 8 m each)

| Wing | Set-piece | Dressing (theme) |
|---|---|---|
| **1. Renaissance Art** | Large painting on a hinge, hiding a wall safe | Gilded frames, marble busts, velvet ropes, easel |
| **2. Natural History** | Glass wall with a gap and a shutter, red button behind it, ball dispenser | Animal dioramas, taxidermy, specimen jars, a whale skeleton overhead |
| **3. Prehistory** | Stone monolith with carved arrows and 4 colour stones | Dinosaur skeleton, cave wall paintings, fossils in rock |
| **4. Ancient Egypt** | Chasm with the 5-row tile bridge, start/end platforms, question board | Sarcophagi, hieroglyph walls, statues of Maat, torches |

Each wing needs its silhouette **recognisable from the Main Hall**, because the Defuser describes the LCD icon and the Explorer has to match it at a distance (frame, paw, fossil, pyramid).

---

## 3. Interactive pieces (hero props)

| Exhibit | Piece | States / animation | Interaction needs |
|---|---|---|---|
| 1 | Painting | closed, swung open | Grab handle on the frame, hinge |
| 1 | Safe door | locked, opening, open | — |
| 1 | Dial + digit window | rotates to the current digit | Readable digits at 1 m |
| 1 | **Lock lamp** (VR-only clue) | off, green glow on the right digit | Clearly visible, not too bright |
| 1 | 4 digit indicators | blank, entered, wrong flash | — |
| 2 | Glass wall | with a gap; gap narrows (shutter) | Glass must read as glass with little overdraw (§8) |
| 2 | Red button | idle, hit (pressed in) | Big target behind the gap |
| 2 | Ball dispenser | idle, spawning (spheres roll out) | — |
| 2 | Spheres | idle, held, thrown (trail), impact | Grab pose |
| 2 | Hit counter | 0–3 lights near the button | — |
| 3 | Monolith | dormant, awake, carvings visible / faded, red error flash, powered down | — |
| 3 | 4 colour stones | idle, poked, correct, wrong | Poke targets ≥ 10 cm |
| 3 | Turn indicator | Explorer's turn / Defuser's turn | Matches the strip colours (blue / amber) |
| 4 | 10 tiles (5 pairs) | idle, marked (Defuser's pick), solid confirm, crack + collapse | Walked on; plus the lit return path |
| 4 | Question board | question text, row number | Readable at 3 m |
| 4 | Start / end platforms | — | — |
| 5 | Code plaques (4) | hidden, revealed (3 digits + emblem) | Readable at 1.5 m |
| 5 | Cables (4) | inside the case, ejecting, held, plugged | Grab + snap; emblem on each plug |
| 5 | Bomb sockets I–IV | empty, wrong (sparks), correct (locks, lights up) | Snap targets |
| — | Display case doors | locked, unlock beam, sliding open | — |

---

## 4. State visuals ("the museum wakes up")

The GDD's "exhibits activate sequentially" is told through light. Each wing has three lighting states, blended in 1–2 s:

| State | Look (adapt to the style) |
|---|---|
| **Dormant** | Night lighting, cool and dim, the set-piece under a dust cover or behind glass, no interactive highlights |
| **Active** | Spotlights on the set-piece, warm accent light, subtle animated motes or ambient motion, interactive pieces get a soft highlight when pointed at |
| **Done** | Steady warm light, the wing's name appears on its sign, a light beam travels from the wing to its display case |

**Display cases:** locked (dark glass) → beam arrives → lid opens → plaque and cable lit.
**Main Hall:** gets tenser as the timer runs down (red accents under 60 s), and turns warm and green on DEFUSED.

Lighting states are done with **baked lightmaps plus a few real-time accent lights or emissive changes** (Quest budget, §8), not by re-baking.

---

## 5. Effects (VFX)

| Effect | Where | Notes |
|---|---|---|
| Correct-step glint | Everywhere | Small, consistent, matches the "correct" chime |
| Penalty flash + "−15" | Set-piece + bomb display | Red; same look in every exhibit |
| Exhibit-solved burst + light beam to the case | Each wing | The main "reward" moment |
| Sphere trail and impact | Exhibit 2 | Trail helps the Explorer see near misses |
| Gap-closing warning | Exhibit 2 | Shutter edge glows in the last 20 s |
| Monolith error | Exhibit 3 | Red pulse through the carvings |
| Tile crack and collapse | Exhibit 4 | Debris falls; the screen fade is handled by the rig (STRUCTURE_PLAN §5.2) |
| Cable eject, wrong-socket sparks, correct-socket lock | Finale | Sparks short and bright |
| Defuse sequence | Main Hall | Bomb lights go green, the cases glow, confetti or dust motes |
| Explosion | Main Hall | White flash → fade to black → results. No graphic content |
| Under-60 s tension | Main Hall + wings | Red ambient pulse synced with the ticking |
| Chasm rim | Exhibit 4 | Lit edge where the chasm meets the real floor |
| Head-in-wall fade | Player | Black fade |

Particle budget: ≤ 2,000 live particles total, unlit or simple-lit, no soft particles (§8).

---

## 6. UI (all world-space)

| UI | Where | Content |
|---|---|---|
| Connecting panel | In front of the start marker | Bridge found / Arduino found / capability warnings |
| Lobby | Start pedestal | Title, difficulty (mirrors the Defuser's choice), START, comfort settings |
| Wrist menu | Left wrist | Timer readout, room size, resume run, hidden debug page |
| Banners | Head-locked, top of view | Pause causes, "Bomb console disconnected", penalties |
| Exhibit text | On the set-pieces | Digits (safe), hit lights, carvings, the question board, code plaques: **diegetic**, part of the world |
| Results | Above the bomb | Defused / exploded, time left, errors and time per exhibit, replay / lobby |

**Legibility rules (Quest):** text ≥ 3 cm tall per metre of distance; high contrast; no thin fonts; SDF text (TextMeshPro) with an outline; never fully head-locked except banners.

---

## 7. Player

| Item | Notes |
|---|---|
| Controller or hand models | Styled to match; show the grab state |
| Grab poses | Sphere, cable, painting handle |
| Poke pose | For stones and buttons |
| Fall fade | 0.3 s to black and back, then the lit return path |

---

## 8. Quest 3 standalone budgets

| Budget | Target |
|---|---|
| Frame rate | 90 Hz (11.1 ms); 72 Hz only as a fallback |
| Draw calls (batches) | ≤ 150 in view |
| Triangles | ≤ 500 k in view |
| Lighting | **Baked** lightmaps + light probes; ≤ 2 real-time lights (accent spotlights); no real-time shadows except maybe one on the bomb |
| Textures | ASTC compression; atlases per wing; consistent texel density (set in the art bible) |
| Transparency | Glass is the main risk (cases, the glass wall): one simple glass shader, no stacked layers, keep big glass areas off-screen where possible |
| Post-processing | None (no bloom); use emissive materials and baked glow instead |
| Occlusion | Occlusion culling baked; archways hide wings not in view |
| LODs | On every prop over 2 k triangles |

Check with OVR Metrics Tool on the device at every milestone; the style frame (§1) must meet these numbers before production continues.

**Measured (12 Dec 2026, Quest 3, first art pass).** `PerfTour` (launch the app with `--ez bomboo.perf true`; it runs in the lobby) moves the view to where the Explorer stands at each exhibit, the Main Hall, each portal window and four directions from the room's centre, 5.5 s each, in the 7.1 × 3.3 m test room. Results go to the log and to `files/perf.txt` on the headset. GPU time is the headset's own `App=` (VrApi log); Unity's GPU timer reads 0 on the Quest. "Draws" counts each visible renderer's materials, before batching.

| View | FPS | GPU (ms) | Main thread (ms) | Draws | Triangles |
|---|---|---|---|---|---|
| Wing 1, Renaissance Art | 90 | 3.3 | 2.7 | 69 | 14 k |
| Wing 2, Natural History (the glass wall) | 90 | **5.9** | 2.5 | 108 | 40 k |
| Wing 3, Prehistory | 90 | 2.9 | 2.5 | 70 | 16 k |
| Wing 4, Ancient Egypt (the bridge) | 90 | 4.3 | 2.8 | **203** | 47 k |
| Main Hall | 90 | 4.7 | 2.7 | **237** | 54 k |
| Portal: Hall of Giants | 90 | 3.5 | 2.5 | 56 | 27 k |
| Room centre, 4 directions | 90 | 2.5–4.7 | 2.6–2.7 | 105–155 | 25–50 k |
| Passthrough only | 90 | 1.1 | 2.2 | 4 | 1 k |

- **Frame rate and time:** inside budget everywhere, with room to spare: at most 5.9 ms of the 11.1 ms, and the headset kept its GPU at clock level 2 (of 4 or more) at up to 78 % busy.
- **Draw calls:** over the 150 guideline in the Main Hall (237) and on the bridge (203), without costing frame time. The count is before the SRP Batcher, which merges most of them. Worth trimming if later art adds more: combine the hall's and the bridge's static trim into one mesh each.
- **Lighting:** 6 real-time lights (the wing lamps, the case lights, the hall spotlight, the tablet light and the tile glow), not the 2 of the budget. The timings above include them. Since 12 Dec 2026 the bounce light, contact shadows and the galleries' lamps are **baked** too, each wing, the hall and each gallery as its own unit, so the lightmap moves with it when the museum is fitted to a room (`LightBake`, one 1024 px lightmap). The bake adds one lightmap sample per pixel; re-measured on 13 Dec 2026 (below), it costs nothing visible.
- **Glass:** the glass wall is the costliest view (its big transparent panes), as expected.

**Re-measured (13 Dec 2026, Quest 3, with the light bake, the niches and rugs, and the main menu).** Same tour, in a 5.7 × 5.2 m room. The tour now shows the museum while it runs (the main menu hides it in the lobby). GPU time is the headset's own `App=`, averaged over each view's 4 s.

| View | FPS | GPU avg / max (ms) | Main thread (ms) | Draws | Triangles |
|---|---|---|---|---|---|
| Wing 1, Renaissance Art | 90 | 3.1 / 3.7 | 2.9 | 88 | 16 k |
| Wing 2, Natural History (the glass wall) | 90 | 4.4 / 4.7 | 3.1 | 137 | 34 k |
| Wing 3, Prehistory | 90 | 3.0 / 3.6 | 3.0 | 94 | 20 k |
| Wing 4, Ancient Egypt (the bridge) | 90 | 3.6 / 4.0 | 3.2 | **285** | 71 k |
| Main Hall | 90 | 4.0 / 4.4 | 3.2 | **204** | 48 k |
| Portal: Hall of Giants | 90 | 3.9 / 4.7 | 3.1 | 132 | 40 k |
| Portal: Hall of the Two Lands | 90 | 3.7 / 4.5 | 3.1 | 134 | 34 k |
| Room centre, 4 directions | 90 | 3.2–3.6 / 4.6 | 3.0–3.3 | 133–213 | 34–57 k |
| Passthrough only | 90 | 2.0 / 2.6 | 2.6 | 3 | 1 k |

Every view holds 90 fps; the worst GPU frame is 4.7 ms of the 11.1 ms. The bridge view's draws rose with the niches and rugs (285, before batching) without costing frame time.

**Full resolution (13 Dec 2026).** The Quest 3 hands an app a 1680 × 1760 eye buffer unless it asks for more, about 81 % of the panel's 2064 × 2208, and the museum looked pixelated. The URP asset's render scale is now **1.25**, which URP passes to the headset's eye buffers: **2100 × 2200 per eye** (logged at start-up as `Display: eye buffer …`), the panel's own resolution, 1.56× the pixels. MSAA stays at 4×, no foveation. Same tour: every view still holds 90 fps, GPU 6.1–6.9 ms on average and **7.1 ms** at worst (passthrough only: 3.9 ms), so about 4 ms of the 11.1 ms budget is left. If later art needs it back, lower `renderScale` in `Assets/Settings/URP-Performant.asset` (set by `ProjectSetup`).

**Depth occlusion (13 Dec 2026).** Every museum material now uses `Bomboo/Lit` (`Assets/Bomboo/Shaders/BombooLit.shader`): URP's Lit with Meta's environment-depth test added to its forward pass, so real people, moving objects and furniture hide the museum behind them, not only the scanned furniture boxes. An `EnvironmentDepthManager` on the rig runs soft occlusion with the Explorer's hands removed (their own hand models stay visible). Text, glows and particles are not depth-tested. Measured with `PerfTour` in a 5.7 × 5.2 m room: every view still 90 fps; the GPU averages 6.1 ms and peaks at 9.3 ms of the 11.1 ms budget (was 7.1 ms), so the depth test costs about 2 ms at the worst view. If later art needs room, the first lever is `HardOcclusion` (cheaper, jagged edges).

---

## 9. Hardware visuals (the Defuser's side)

These are designed now, because they're part of the mechanics, and restyled after the brief if needed.

### 9.1 LCD navigation icons (5)

Each icon is **4 × 2 character cells = 20 × 16 pixels**, made of 8 custom glyphs (the LCD's maximum), shown on the left of the screen:

```
[icon 4x2] NEXT WING:
[icon 4x2]      14:59
```

| Icon | Wing | Design notes |
|---|---|---|
| FRAME | Renaissance | An ornate frame with a tiny brush stroke |
| PAW | Natural History | 4 toe pads + 1 main pad |
| FOSSIL | Prehistory | A bone or an ammonite spiral |
| PYRAMID | Ancient Egypt | Stepped triangle with the sun |
| BOMB | Main Hall (finale) | Round bomb with a fuse |

- Drawn in a 20 × 16 grid in a small **icon editor** (a spreadsheet or a 20-line Python script that outputs the 8 × 8-byte arrays for `Icons.h`).
- Each icon is tested on the real LCD: some pixel shapes read badly because of the gaps between cells.
- **4 mini emblems** (1 glyph each, 5 × 8) for the finale clues: frame, paw, fossil, pyramid.

### 9.2 Backlight colour language

| Colour | Meaning |
|---|---|
| Amber (default) | Normal play |
| Green | Correct / exhibit solved / defused |
| Red | Penalty / exploded / under 60 s (blinking) |
| Blue | Exhibit 3: the Explorer's turn |
| Sequence colours | Exhibit 3 memorise phase: red, blue, green, yellow |

### 9.3 LED strip patterns

| Pattern | Use |
|---|---|
| Idle "scanner" | Lobby |
| Ping-pong light + dim target zone | Exhibit 2 |
| Turn colour (blue/amber) + progress fill | Exhibit 3 |
| Timer bar (fills down as time runs out) | Default in every other mode |
| Short green sweep / red flash | Correct / penalty |
| Full green fill / solid red | Exhibit solved, defused / exploded |
| Amber breathing | Paused |

All patterns respect the **25 % brightness cap** (HARDWARE §4).

---

## 10. Audio (companion list)

Not part of this plan's scope, but listed so the visuals and sounds line up: music states (lobby, exploring, under 60 s, defused, exploded), per-wing ambience, the voice line in the intro, and a sound for every effect in §5 and every feedback event in GAMEPLAY_PLAN §6. The buzzer patterns live in the firmware.

**As built (12 Dec 2026):** all made in code by `AudioSynth` (no audio files, all original) and played by `MuseumAudio`.
- **Music:** one theme in D minor, four bars (Dm(add9) · B♭maj7 · Gm7 · A7sus4→A) with a pad, a celesta tune and a plucked bass. **Lobby** at 66 bpm with only the pad and a sparse celesta; **exploring** at 84 bpm with the whole tune and the bass on quarters; **the last minute** at 116 bpm with the bass on eighths and a quiet clock tick. The loops crossfade over 2 s and drop to 30 % while the run is paused. **Defused** ends on a rising D-major arpeggio over a bright chord; **exploded** on a deep boom with a falling sub tone, then the theme's first chord, low and fading in.
- **Room sounds**, one per wing and the Main Hall, 3D, fading to nothing within 3.5 m: Renaissance, room tone and an old clock; Natural History, wind high in the roof; Prehistory, a low cave drone with water dripping; Ancient Egypt, desert wind and a low fifth; Main Hall, a deep room tone.
- **Volume:** the game plays at full level and the headset's own volume (its buttons or quick settings) sets the loudness; nothing on the laptop changes it (13 Dec 2026: Bomboo Control's slider and `OP,VOL` were removed, and the level an earlier version saved is forgotten at start). The feedback sounds stay at 0.25 of the music.
- **Not done:** the intro's voice line needs a recorded voice. **Bomboo → Export Sound Previews** saves every sound as a WAV in `unity/Bomboo/Builds/Sounds` to listen to on the laptop.
