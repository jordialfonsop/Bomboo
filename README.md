# Bomboo

Two-player asymmetric co-op escape room. The **Explorer** wears a Quest 3 (standalone) and walks a night-time museum with four themed wings and a bomb in the Main Hall. The **Defuser** operates a physical Arduino bomb console (LCD, knob, buttons, LED strip) connected to a laptop, which relays it to the headset over Wi-Fi. They solve five exhibits together before the countdown ends.

- [Game Design Document](docs/Game%20Design%20Document_Bomboo.pdf): the design source
- [Part 1 – Structural plan](docs/STRUCTURE_PLAN.md): standalone build, laptop bridge, networking, tracking, locomotion, room and museum layout
- [Part 2 – Mechanics & game logic](docs/GAMEPLAY_PLAN.md): run state machine, timer, every exhibit in detail, protocol, firmware
- [Part 3 – Visuals plan](docs/VISUALS_PLAN.md): every visual to make, the style-brief gate, Quest budgets, LCD icons and LED patterns
- [Implementation plan](docs/IMPLEMENTATION_PLAN.md): phases P0–P8 from today to v1.0
- [Hardware & connectivity](docs/HARDWARE.md): what's wired to the Arduino, parts to buy, pin map, the connectivity chain, bring-up checklist
- [Setup guide](docs/SETUP_GUIDE.md): installing, room layout, starting a session, troubleshooting
- [Complete plan PDF](docs/Bomboo_Complete_Plan.pdf): all six docs in one document. Rebuild it after editing them with `python tools/docs-pdf/build_pdf.py` (see [tools/docs-pdf](tools/docs-pdf/README.md)).
