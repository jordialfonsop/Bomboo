# Bomboo

Two-player asymmetric bomb-defusal game. The players sit face to face across the bomb: one handles the physical Arduino bomb (LCD, buzzer, buttons, wires) from the front, and the other wears a Quest 3 and sees, from the back, an X-ray twin of the bomb anchored to a QR code, in passthrough (Unity on PC over Link).

- [Core game & UI](docs/GAME_DESIGN.md): roles, layout, round loop, every UI screen, puzzle framework
- [Technical plan](docs/TECHNICAL_PLAN.md): architecture, protocol, pin map, risks
- [Implementation plan](docs/IMPLEMENTATION_PLAN.md): phase-by-phase tasks from zero to v1.0
- [Hardware & connectivity](docs/HARDWARE.md): what's wired to the Arduino (Grove kit), pin map, how every link is checked and recovered, bring-up checklist
- [Setup guide](docs/SETUP_GUIDE.md): installing, table layout, starting a session, troubleshooting
- [Complete plan PDF](docs/Bomboo_Complete_Plan.pdf): all five docs in one document. Rebuild it after editing them with `python tools/docs-pdf/build_pdf.py` (see [tools/docs-pdf](tools/docs-pdf/README.md)).
