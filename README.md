# Bomboo

Two-player asymmetric co-op escape room. The **Explorer** wears a Quest 3 (standalone) in **passthrough mixed reality**: a museum with four themed wings and a bomb is placed onto their real room, using the headset's room layout (Space Setup). No Guardian, no teleport: they walk the room for real. The **Defuser** operates a physical Arduino bomb console (LCD, knob, buttons, LED strip) connected to a laptop, which relays it to the headset over Wi-Fi. They solve five exhibits together before the countdown ends.

- [Game Design Document](docs/Game%20Design%20Document_Bomboo.pdf): the design source
- [Part 1 – Structural plan](docs/STRUCTURE_PLAN.md): standalone build, laptop bridge, networking, tracking, locomotion, room and museum layout
- [Part 2 – Mechanics & game logic](docs/GAMEPLAY_PLAN.md): run state machine, timer, every exhibit in detail, protocol, firmware
- [Part 3 – Visuals plan](docs/VISUALS_PLAN.md): every visual to make, the style-brief gate, Quest budgets, LCD icons and LED patterns
- [Implementation plan](docs/IMPLEMENTATION_PLAN.md): phases P0–P8 from today to v1.0
- [Hardware & connectivity](docs/HARDWARE.md): what's wired to the Arduino, parts to buy, pin map, the connectivity chain, bring-up checklist
- [Setup guide](docs/SETUP_GUIDE.md): installing, room layout, starting a session, troubleshooting
- [Complete plan PDF](docs/Bomboo_Complete_Plan.pdf): all six docs in one document. Rebuild it after editing them with `python tools/docs-pdf/build_pdf.py` (see [tools/docs-pdf](tools/docs-pdf/README.md)).

## Repository layout

```
unity/Bomboo/          Unity 6.3 project: Quest 3 standalone (Android, OpenXR, Meta XR SDK v210)
bridge/                BombooBridge: .NET 8 console app on the laptop (Quest ⇄ Arduino relay) + tests
firmware/              Arduino sketches: BombooBomb/ (game firmware v2), conformance.txt, probe/, tests/, spikes/
docs/                  plans, hardware notes, setup guide, GDD
tools/docs-pdf/        builds the complete plan PDF
tools/lcd-icons/       the LCD navigation icons as pixel art; writes firmware/BombooBomb/Icons.h
```

Binary assets (images, audio, models, fonts, video) are stored with **Git LFS**. Run `git lfs install` once after cloning.

## Building

**Bridge** (needs the .NET 8 SDK):

```powershell
dotnet test bridge
```

```powershell
dotnet run --project bridge/BombooBridge -- --list-ports
```

**Running the bridge** (finds the Arduino by itself; type `help` in its console):

```powershell
dotnet run --project bridge/BombooBridge
```

Without the board, `--virtual` puts a fake one in the console (arrow keys = buttons, `[` `]` = knob, `unplug`/`plug` to test disconnects):

```powershell
dotnet run --project bridge/BombooBridge -- --virtual
```

**Quest APK** (needs Unity 6000.3.29f1 with Android Build Support):
- Open `unity/Bomboo` in Unity Hub. The **Bomboo** menu has:
  - **Setup → Configure Project for Quest**: build target, player settings, OpenXR/Meta features, URP for Quest, and the known workarounds. Safe to run again.
  - **Setup → Create P0 Hello Scene**: the P0 test scene.
  - **Setup → Create P1 Spikes Scene**: the spike tests (S1/S2/S4/S5) fitted to your room.
  - **Setup → Create P2 Museum Scene**: the game as a greybox. It also makes this the scene the APK starts in. Each wing sits on one of your real walls, and the bomb with START is on free floor. For now every exhibit is a placeholder: walk to the lit wing, then press RIGHT on the bomb console to solve it or LEFT for a wrong answer.
  - **Link → Fake Bomb Console**: an in-editor bomb console and bridge, so Play mode works without the laptop bridge or the board.
  - **Build → Quest APK (dev)**: writes `unity/Bomboo/Builds/Bomboo-dev.apk`.
- Install with `adb install -r unity/Bomboo/Builds/Bomboo-dev.apk` or drag it into Meta Quest Developer Hub. It appears under **Library → Unknown Sources**.
- Don't apply Meta's Project Setup Tool item *"Disable hand pinch detection through OVRInput"*: it crashes Unity 6.3 on startup (see [IMPLEMENTATION_PLAN P0 notes](docs/IMPLEMENTATION_PLAN.md)). **Setup → Apply Known Workarounds** undoes it.

