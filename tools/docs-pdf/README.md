# docs-pdf

This script rebuilds `docs/Bomboo_Complete_Plan.pdf` from the six plan documents:

- `STRUCTURE_PLAN.md`
- `GAMEPLAY_PLAN.md`
- `VISUALS_PLAN.md`
- `IMPLEMENTATION_PLAN.md`
- `HARDWARE.md`
- `SETUP_GUIDE.md`

The PDF gets a cover page, a clickable contents page and page numbers.

## Requirements

- Python 3.9+ with the `markdown` package (`pip install -r tools/docs-pdf/requirements.txt`)
- Google Chrome or Microsoft Edge. The script finds either one automatically.

## Usage

Run this from the repo root:

```powershell
python tools/docs-pdf/build_pdf.py
```

Options:

| Flag | Default | Meaning |
|---|---|---|
| `--docs DIR` | `docs/` | Folder with the six `.md` files |
| `--out PDF` | `docs/Bomboo_Complete_Plan.pdf` | Output file |
| `--browser EXE` | auto (Chrome, then Edge) | Browser used to print. The `BOMBOO_BROWSER` env var also works |
| `--keep-html` | off | Also writes the HTML it prints from next to the PDF, for debugging the layout |

**Rebuild the PDF after editing any of the six docs**, so it doesn't go out of date.

## How it works

1. It converts each document to HTML with Python-Markdown. Before converting, it:
   - adjusts list nesting, because the docs nest lists with 2 spaces and Python-Markdown expects 4
   - moves code blocks out of lists
   - turns `[ ]` into ☐
2. It makes the section ids unique across the documents, and turns links between the docs into links within the PDF.
3. It shrinks the font of each code block until its longest line fits the A4 width, so ASCII diagrams never get cut off.
4. It prints the combined page to PDF with a headless browser. The page footer and page numbers come from the CSS, which needs Chrome or Edge 131 or later.

The page layout and colours are all in the `CSS` string inside `build_pdf.py`.
