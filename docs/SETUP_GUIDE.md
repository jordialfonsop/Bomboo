# Bomboo — Setup Guide

How to set up and run Bomboo, from installing the software once to running a game session. It describes the finished v1.0 game (IMPLEMENTATION_PLAN, phase B5). Update it whenever a step changes during development.

> **No Arduino yet?** Bomboo also runs in **virtual bomb mode**: Hands plays on the PC screen and a cardboard box stands in for the bomb. Steps that only apply to the real Arduino are marked *(hardware)*. Virtual mode has its own start-up list in §4b.

---

## 1. What you need

| Item | Notes |
|---|---|
| Windows PC that can run Link | USB 3 port for the Link cable, plus a second USB port for the Arduino |
| Meta Quest 3 + **Link cable** (USB-C, at least 3 m) | Charged, with Developer Mode on |
| The **bomb box** | Arduino inside; LCD, buttons, dial, LEDs on the front; wires on top; QR on the back |
| USB cable for the Arduino (2–3 m) | Plugged into the box's back notch |
| 4 black jumper wires | Plugged into the lid, numbered 1–4 |
| Table, about 80–120 cm across, and 2 chairs | Players sit facing each other |
| Velcro strips | Already on the box's base. Put the matching strips on the table |
| Spare kit | Extra jumpers, a spare printed QR, a spare USB cable, a spare button |

---

## 2. One-time setup (on a new PC)

### 2.1 Headset and Link
1. In the **Meta Horizon** phone app, turn on **Developer Mode** for the headset (this needs a Meta developer account).
2. Install the **Meta Horizon Link** app on the PC and sign in with the same developer account.
3. Connect the Link cable and run the cable test in the Link app. It should report a USB 3 connection.
4. In the Link app go to **Settings → Developer** (called *Beta* in older versions) and turn on:
   - **Developer Runtime Features**
   - **Passthrough over Meta Quest Link**
   - **Spatial data over Meta Quest Link** (QR detection needs this)
5. Accept the one-time passthrough consent prompt in the headset.

> Passthrough and spatial data over Link are developer-only features. They only work while the developer account is signed in on both the PC and the headset.

### 2.2 Game software
1. Download `Bomboo-v1.0-win64.zip` from the GitHub release and unzip it to a folder, e.g. `C:\Games\Bomboo`.
2. Run `Bomboo.exe` once. It creates the settings file `config.json` in its data folder; the desktop panel shows where.
3. Close the Arduino IDE if it's installed. It can hold the COM port open.

### 2.3 Arduino firmware (only if the box is new or was reflashed)
1. Install **Arduino IDE 2.x** and the **hd44780** library (by Bill Perry).
2. Open `firmware/BombooBomb/BombooBomb.ino`, select **Arduino Uno** and the right COM port, then **Upload**.
3. Run the self-test: hold **R + G** while plugging the box in. It cycles through the LCD, buttons, dial, wires, LEDs and buzzer. Check every part reacts.
4. **Close the Arduino IDE** afterwards.

### 2.4 Print the tracking assets
1. Print `hardware/bomboo-qr-and-crosshairs.pdf` at **100 % scale** (no "fit to page"). Use matte paper.
2. Measure the QR: it must be exactly **10 cm** wide. If it isn't, fix the printer scaling and print again.
3. Glue it **perfectly flat** to the back panel. Use the spare copy if the original gets bent or dirty.

### 2.5 Audio output
- **Virtual bomb mode:** in the Link app's audio settings, send VR audio to the **PC speakers** (or a speaker on the table). Over Link, game audio otherwise plays only in the headset, and Hands would never hear the buzzer.
- **Real Arduino:** the piezo makes its own sound, so switch VR audio back to the **headset** for spatial sound.

### 2.6 `config.json` settings

| Key | Default | Meaning |
|---|---|---|
| `device` | `"virtual"` | `"virtual"` = the bomb on the PC screen; `"serial"` = the real Arduino |
| `virtualProfile` | `"Kit-Full"` | Which hardware the virtual bomb pretends to have: `Kit-Minimum`, `Kit-Dial` or `Kit-Full`. With the real Arduino this is ignored, and the Arduino reports its own parts |
| `comPort` | `"auto"` | *(hardware)* `"auto"` scans the ports, or set e.g. `"COM5"` |
| `defaultMode` | `"Easy"` | Training / Easy / Normal / Hard |
| `volumes` | `{ "master": 1.0 }` | Headset audio volume |
| `boxDimensionsOverride` | `null` | Only if the box was rebuilt. Enter the new measurements (cm) |

---

## 3. Table layout

```
          [ PC ]   ← Link cable + Arduino USB both go here
             │
     ┌──── EYES (seated, Quest 3) ────┐
     │                                │
     │   ┌───────── BACK ─────────┐   │
     │   │      QR code (10 cm)   │   │
     │   │  TOP: wires 1 2 3 4    │   │
     │   │ LCD · R B Y G · dial   │   │
     │   └───────── FRONT ────────┘   │
     │                                │
     └──── HANDS (seated) ────────────┘
```

- The box sits in the **middle of the table**, velcroed down, with its **back panel squarely facing Eyes' chair**.
- Eyes sits about **0.5–0.8 m** from the box. Hands sits on the other side, close enough to reach the buttons and the lid.
- The PC goes **behind Eyes**. Run the Link cable so it can't be pulled when Eyes turns, and keep the Arduino USB cable along the table edge.
- Light the room evenly, with no strong backlight behind the box. Passthrough and QR detection both work best that way.
- Keep the Guardian/boundary set up for a **seated** play area at this spot.

---

## 4. Starting a session (about 5 minutes)

| # | Step | You should see |
|---|---|---|
| 1 | Velcro the box to the table, back panel facing Eyes' chair | — |
| 2 | Plug all 4 jumper wires into the lid | — |
| 3 | Plug the Arduino USB into the PC | LCD: `BOMBOO v1` / `WAITING FOR PC` |
| 4 | Connect the Link cable, put the headset on and **enable Link** from the headset's quick settings | Link home environment |
| 5 | On the PC, start the **Meta Horizon Link** app if it isn't running, then launch **`Bomboo.exe`** | Desktop panel: **Arduino ✓**. LCD switches to the lobby menu |
| 6 | Eyes sits down and looks at the **back of the box** | Headset: scan reticle → "Locked ✓", and the twin appears on the box |
| 7 | Check the alignment: the coloured wire overlay should sit **on** the real jumpers | If it's off by more than about 1 cm, press **B** (or **F5** on the PC) to re-scan |
| 8 | Hands picks a difficulty on the LCD (**R/B** to change, **G** to confirm) | LCD: `WAITING FOR EYES` |
| 9 | Eyes presses the **READY** hologram (trigger or pinch) | 3-2-1 arming → the round starts |

**First time playing?** Pick **Training**. It's a single puzzle of your choice, with no timer and no strike limit, and the "how to talk" card is open.

---

## 4b. Starting a session with the virtual bomb (no Arduino)

| # | Step | You should see |
|---|---|---|
| 1 | Tape the **cardboard bomb** to the table, back panel (QR) facing Eyes' chair | — |
| 2 | Place the PC screen (or a turned-around laptop) facing **Hands' chair**, on the other side of the box | — |
| 3 | In `config.json`, set `device` to `"virtual"` and pick a `virtualProfile` | — |
| 4 | Set VR audio to the **PC speakers** (§2.5) | — |
| 5 | Connect Link and launch `Bomboo.exe` | The PC screen shows the **virtual bomb** full-screen, with its LCD on the lobby menu |
| 6 | Eyes sits down and looks at the back of the cardboard box | "Locked ✓", and the twin appears on the box |
| 7 | Hands picks a difficulty with the on-screen R/B buttons and confirms with G (or keys `1`–`4`) | `WAITING FOR EYES` |
| 8 | Eyes presses **READY** | 3-2-1 arming → the round starts |

**Controls for Hands:** click the buttons, or use `R B Y G` / `1`–`4`. Mouse wheel or drag turns the dial. Click a wire to pull it. **F1** opens the game-master panel, so keep it closed while playing, because it can show spoilers.

---

## 5. Quick rules card (read this to the players)

> **Hands**, you hold the bomb. You can see the screen, press the buttons, turn the dial and pull the wires. You don't know the rules.
>
> **Eyes**, you can see *inside* the bomb and you have the rulebook floating next to it. You can't touch anything.
>
> Talk to each other. Hands: describe what you see. Eyes: decide what to do. Solve every module before the timer hits zero. Three mistakes and it explodes.
>
> Hands, if your screen shows a code like `K7-Q2` while arming, that's the bomb's **serial tag**. Read it out loud, because some puzzles may need it.

**Between rounds**
- **Plug all 4 wires back in.** The lobby won't start until they're in.
- Results show the **seed**. Note it down if you want to replay the same bomb.

---

## 6. Ending a session

1. Close `Bomboo.exe`. The round logs are already saved in `Documents\Bomboo\logs`.
2. Disable Link in the headset, then unplug the Link cable.
3. Unplug the Arduino USB.
4. Check the wires, QR and buttons, and swap in spares if anything is damaged.

---

## 7. Troubleshooting

| Problem | Fix |
|---|---|
| LCD stays on `WAITING FOR PC` | Check the USB cable. Close the **Arduino IDE** or any serial monitor (they lock the port). On the desktop panel, set the port by hand (`comPort` in config). |
| Desktop panel: "COMx busy" | Another program has the port. Close the Arduino IDE, Processing or Cura, then click **Reconnect**. |
| `LINK LOST` on the LCD mid-round | USB cable bumped or the PC stalled. The round pauses. Re-seat the cable and it resumes on its own. |
| Headset shows black instead of the room | Passthrough over Link is off. Check the Link app's **Settings → Developer** toggles and restart `Bomboo.exe`. |
| QR never detected | Make sure the QR is flat, clean, evenly lit and 10 cm wide. Make sure **Spatial data over Link** is on. Then **reboot the headset**: over Link, QR detection can stop working after the app is relaunched, and a reboot fixes it. |
| QR still not detected | Use **calibration**: touch the **two crosshairs** on the back panel with the tip of the right controller and pull the trigger on each. |
| Twin is offset from the box | Press **B** or **F5** to re-scan. If it's always offset the same way, the box measurements in `BoxDimensions` / `boxDimensionsOverride` are wrong. Re-measure. |
| Twin drifts during a round | The box moved (re-velcro it) or tracking lost the room (improve the lighting). Re-scan. |
| A wire pull isn't registered | Re-seat the jumper fully. Run the self-test (R + G at power-up) to find a loose connection. |
| Buzzer silent | Run the self-test. If it's still silent, check the buzzer lead inside the box. |
| Game won't start from the lobby | Not all 4 wires are in (LCD says `INSERT ALL WIRES`), or Eyes hasn't pressed READY. |
| Hands can't hear the buzzer (virtual mode) | VR audio is going to the headset. Switch the Link app's audio output to the PC speakers (§2.5). |
| PC screen shows the headset view instead of the virtual bomb | The desktop window must show only the virtual bomb. Check `device` is `"virtual"`, and close the F1 panel. |
| Field guide text hard to read | Clean the headset lenses, adjust the headset fit and IPD, and make the room lighting brighter. |

---

## 8. Pre-session checklist

- [ ] Headset charged (above 80 %), lenses clean
- [ ] Link cable test passes
- [ ] Developer toggles on (passthrough + spatial data)
- [ ] Box velcroed, back panel facing Eyes' chair
- [ ] All 4 wires in, self-test passes
- [ ] QR flat and undamaged, spare QR in the kit
- [ ] Arduino IDE **closed**
- [ ] `Bomboo.exe` shows Arduino ✓, and the anchor locks
- [ ] One Training round played to check everything end to end
