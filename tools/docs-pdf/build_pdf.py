"""Combine the Bomboo docs into one styled HTML, then print it to PDF with headless Chrome or Edge.

Usage (from anywhere):
    python tools/docs-pdf/build_pdf.py [--docs DIR] [--out PDF] [--browser EXE]
    python tools/docs-pdf/build_pdf.py --guide README.md --out "Bomboo guide.pdf"   (one Markdown file, with its pictures)

Defaults: --docs <repo>/docs, --out <repo>/docs/Bomboo_Complete_Plan.pdf,
--browser auto-detects Chrome, then Edge (or set the BOMBOO_BROWSER env var).
"""
import argparse
import datetime
import html
import os
import re
import shutil
import subprocess
import sys
import tempfile
from pathlib import Path

import markdown

REPO = Path(__file__).resolve().parents[2]

BROWSER_CANDIDATES = [
    r"C:\Program Files\Google\Chrome\Application\chrome.exe",
    r"C:\Program Files (x86)\Google\Chrome\Application\chrome.exe",
    r"C:\Program Files (x86)\Microsoft\Edge\Application\msedge.exe",
    r"C:\Program Files\Microsoft\Edge\Application\msedge.exe",
    "/Applications/Google Chrome.app/Contents/MacOS/Google Chrome",
    "/Applications/Microsoft Edge.app/Contents/MacOS/Microsoft Edge",
]


def find_browser(explicit):
    if explicit:
        return explicit
    if os.environ.get("BOMBOO_BROWSER"):
        return os.environ["BOMBOO_BROWSER"]
    for c in BROWSER_CANDIDATES:
        if Path(c).exists():
            return c
    for name in ("google-chrome", "chromium", "chromium-browser", "msedge", "chrome"):
        found = shutil.which(name)
        if found:
            return found
    sys.exit("No Chrome/Edge found. Pass --browser PATH or set BOMBOO_BROWSER.")

DOCS = [
    ("STRUCTURE_PLAN", "Part 1", "Structural Plan"),
    ("GAMEPLAY_PLAN", "Part 2", "Mechanics & Game Logic"),
    ("VISUALS_PLAN", "Part 3", "Visuals Plan"),
    ("IMPLEMENTATION_PLAN", "Part 4", "Implementation Plan"),
    ("HARDWARE", "Part 5", "Hardware & Connectivity"),
    ("SETUP_GUIDE", "Part 6", "Setup Guide"),
]

LIST_RE = re.compile(r"^(\s*)([-*]|\d+\.)\s")


def preprocess(md: str) -> str:
    lines = md.splitlines()
    out = []
    in_fence = False
    fence_indent = 0
    for line in lines:
        stripped = line.lstrip()
        if stripped.startswith("```"):
            if not in_fence:
                in_fence = True
                fence_indent = len(line) - len(stripped)
                # fences can't live inside lists in Python-Markdown: dedent + blank line before
                if out and out[-1].strip():
                    out.append("")
                out.append(stripped)
            else:
                in_fence = False
                out.append(stripped)
                out.append("")
            continue
        if in_fence:
            out.append(line[fence_indent:] if line[:fence_indent].strip() == "" else line)
            continue
        m = LIST_RE.match(line)
        if m:
            indent = m.group(1)
            # Python-Markdown wants 4-space nesting; docs use 2/3 spaces
            if indent:
                line = " " * (len(indent) * 2) + line[len(indent):]
            # a list right after a paragraph needs a blank line
            prev = out[-1] if out else ""
            if prev.strip() and not LIST_RE.match(prev) and not prev.startswith(" ") and not indent:
                out.append("")
        line = line.replace("- [ ] ", "- \u2610 ")
        line = line.replace("- [~] ", "- \u2610 *Partly:* ")
        line = re.sub(r"^(\s*\d+\.\s)\[ \] ", "\\1\u2610 ", line)
        line = line.replace("\U0001F6A6 ", "")
        out.append(line)
    return "\n".join(out)


def fit_pre(html_text: str) -> str:
    """Shrink each code block's font so its longest line fits the A4 text width."""
    def repl(m):
        body = m.group(2)
        text = html.unescape(re.sub(r"<[^>]+>", "", body))
        longest = max((len(l) for l in text.splitlines()), default=1)
        size = min(8.6, 470.0 / (max(longest, 1) * 0.55))
        return f'<pre style="font-size:{size:.2f}pt"{m.group(1)}>{body}</pre>'
    return re.sub(r"<pre([^>]*)>(.*?)</pre>", repl, html_text, flags=re.S)


def convert(name: str, part: str, title: str):
    md_text = Path(DOCS_DIR, f"{name}.md").read_text(encoding="utf-8")
    md_text = preprocess(md_text)
    body = markdown.markdown(
        md_text,
        extensions=["tables", "fenced_code", "sane_lists", "toc"],
        extension_configs={"toc": {"permalink": False}},
    )
    prefix = name.lower()
    body = re.sub(r'id="([^"]+)"', lambda m: f'id="{prefix}-{m.group(1)}"', body)
    # cross-doc links -> in-PDF anchors
    body = re.sub(r'href="([A-Z_]+)\.md"', lambda m: f'href="#doc-{m.group(1).lower()}"', body)
    # drop the doc's own H1 + replace with a part header
    body = re.sub(r"<h1[^>]*>.*?</h1>", "", body, count=1, flags=re.S)
    body = fit_pre(body)
    h2s = re.findall(r'<h2 id="([^"]+)">(.*?)</h2>', body, flags=re.S)
    header = (
        f'<section class="part" id="doc-{prefix}">'
        f'<div class="part-head"><div class="part-num">{part}</div>'
        f'<h1>{title}</h1></div>'
    )
    return header + body + "</section>", h2s


CSS = """
@page { size: A4; margin: 18mm 18mm 20mm 18mm;
  @bottom-left { content: "Bomboo \\2014  Complete Plan"; font: 8pt 'Segoe UI', sans-serif; color: #8a8f98; }
  @bottom-right { content: counter(page); font: 8pt 'Segoe UI', sans-serif; color: #8a8f98; }
}
@page :first { margin: 0; @bottom-left { content: none; } @bottom-right { content: none; } }
* { box-sizing: border-box; }
html { -webkit-print-color-adjust: exact; print-color-adjust: exact; }
body { font-family: 'Segoe UI', 'Segoe UI Symbol', 'Segoe UI Emoji', sans-serif; font-size: 9.8pt;
  line-height: 1.5; color: #1f2430; margin: 0; }
a { color: #c2401f; text-decoration: none; }
h1, h2, h3, h4 { color: #141a26; line-height: 1.25; break-after: avoid; }
h2 { font-size: 15pt; margin: 22pt 0 6pt; padding-bottom: 4pt; border-bottom: 2px solid #e4572e; }
h3 { font-size: 11.5pt; margin: 14pt 0 4pt; color: #2b3242; }
h4 { font-size: 10.5pt; margin: 10pt 0 3pt; }
p { margin: 4pt 0 6pt; }
ul, ol { margin: 3pt 0 7pt; padding-left: 18pt; }
li { margin: 1.5pt 0; }
li > ul, li > ol { margin: 1pt 0 2pt; }
hr { display: none; }
code { font-family: Consolas, 'Cascadia Mono', monospace; font-size: 0.9em; background: #f1f2f5;
  padding: 0.5pt 3pt; border-radius: 3px; color: #8a2b12; }
pre { font-family: Consolas, 'Cascadia Mono', monospace; background: #f6f7f9; border: 1px solid #e3e5ea;
  border-left: 3px solid #e4572e; border-radius: 4px; padding: 7pt 8pt; line-height: 1.32;
  white-space: pre; overflow: hidden; break-inside: avoid; margin: 6pt 0 9pt; }
pre code { background: none; padding: 0; color: #1f2430; font-size: 1em; }
table { width: 100%; border-collapse: collapse; margin: 6pt 0 10pt; font-size: 8.8pt; break-inside: auto; }
thead { display: table-header-group; }
tr { break-inside: avoid; }
th { background: #1f2633; color: #fff; text-align: left; font-weight: 600; padding: 4pt 6pt; }
td { padding: 3.5pt 6pt; border-bottom: 1px solid #e3e5ea; vertical-align: top; }
tbody tr:nth-child(even) td { background: #fafafb; }
td code, th code { white-space: nowrap; }
blockquote { margin: 6pt 0 9pt; padding: 6pt 10pt; background: #fff4ef; border-left: 3px solid #e4572e;
  border-radius: 3px; color: #3a2a24; }
blockquote p { margin: 3pt 0; }
strong { color: #141a26; }
th strong { color: #f2b632; }

/* cover */
.cover { height: 297mm; width: 210mm; position: relative; background: #141a26; color: #fff;
  page-break-after: always; overflow: hidden; }
.cover .band { position: absolute; left: 0; right: 0; top: 0; height: 9mm; background: repeating-linear-gradient(
  -45deg, #f2b632 0 9mm, #141a26 9mm 18mm); }
.cover .band.bottom { top: auto; bottom: 0; }
.cover .inner { position: absolute; left: 22mm; right: 22mm; top: 70mm; }
.cover .kicker { font-size: 11pt; letter-spacing: 3pt; text-transform: uppercase; color: #f2b632; font-weight: 600; }
.cover h1 { font-size: 64pt; margin: 6pt 0 4pt; color: #fff; letter-spacing: -1pt; }
.cover .sub { font-size: 15pt; color: #d5d9e2; max-width: 150mm; line-height: 1.4; }
.cover .rule { width: 40mm; height: 3px; background: #e4572e; margin: 18pt 0; }
.cover .meta { font-size: 10pt; color: #a7aebb; line-height: 1.7; }
.cover .contents { position: absolute; left: 22mm; right: 22mm; bottom: 30mm; display: flex; gap: 6mm; }
.cover .contents div { flex: 1; border-top: 2px solid #e4572e; padding-top: 6pt; font-size: 9pt; color: #d5d9e2; }
.cover .contents b { display: block; color: #fff; font-size: 10.5pt; }

/* TOC */
.toc { page-break-after: always; }
.toc h2 { margin-top: 0; }
.toc .tpart { margin: 12pt 0 3pt; font-weight: 700; font-size: 11pt; color: #141a26; }
.toc .tpart span { color: #e4572e; font-size: 8.5pt; letter-spacing: 1.5pt; text-transform: uppercase; margin-right: 6pt; }
.toc ol { list-style: none; padding-left: 0; margin: 0 0 0 0; columns: 1; }
.toc li { font-size: 9.5pt; padding: 1.5pt 0 1.5pt 14pt; border-bottom: 1px dotted #d8dbe1; }
.toc li a { color: #2b3242; }

/* part headers */
.part { page-break-before: always; }
.part-head { background: #141a26; color: #fff; padding: 14pt 16pt 12pt; border-radius: 4px; margin-bottom: 12pt;
  border-bottom: 4px solid #e4572e; }
.part-head .part-num { color: #f2b632; font-size: 9pt; letter-spacing: 3pt; text-transform: uppercase; font-weight: 600; }
.part-head h1 { color: #fff; font-size: 24pt; margin: 2pt 0 0; }
"""


def guide_html(md_path: Path) -> str:
    """One Markdown file as a printable page: its pictures as file links, a plain cover, no plan contents."""
    md_text = preprocess(md_path.read_text(encoding="utf-8"))
    body = markdown.markdown(md_text, extensions=["tables", "fenced_code", "sane_lists", "toc"],
                             extension_configs={"toc": {"permalink": False}})
    base = md_path.resolve().parent
    body = re.sub(r'src="(?!https?:|data:|file:)([^"]+)"',
                  lambda m: f'src="{(base / html.unescape(m.group(1))).resolve().as_uri()}"', body)
    body = fit_pre(body)
    title = re.search(r"<h1[^>]*>(.*?)</h1>", body, flags=re.S)
    name = re.sub(r"<[^>]+>", "", title.group(1)) if title else md_path.stem
    body = re.sub(r"<h1[^>]*>.*?</h1>", "", body, count=1, flags=re.S)
    today = datetime.date.today().strftime("%d %B %Y").lstrip("0")
    cover = f"""
<div class="cover"><div class="band"></div>
  <div class="inner">
    <div class="kicker">Asymmetric co-op escape room &middot; Quest 3 + Arduino</div>
    <h1>{name}</h1>
    <div class="sub">What it is, how to set it up, and how to play it from start to finish.</div>
    <div class="rule"></div>
    <div class="meta">Built {today}</div>
  </div>
  <div class="band bottom"></div></div>"""
    css = CSS.replace("Complete Plan", "Guide") + "\nimg { max-width: 100%; } td img { max-width: 80mm; }"
    return f"""<!DOCTYPE html><html lang="en"><head><meta charset="utf-8">
<title>{name} - Guide</title><style>{css}</style></head><body>
{cover}
<section class="part">{body}</section>
</body></html>"""


def main():
    global DOCS_DIR
    ap = argparse.ArgumentParser(description="Build the Bomboo complete-plan PDF from docs/*.md")
    ap.add_argument("--docs", default=str(REPO / "docs"))
    ap.add_argument("--out", default=str(REPO / "docs" / "Bomboo_Complete_Plan.pdf"))
    ap.add_argument("--browser", default=None)
    ap.add_argument("--keep-html", action="store_true", help="also write the intermediate HTML next to the PDF")
    ap.add_argument("--guide", default=None, help="render this one Markdown file instead of the plan")
    args = ap.parse_args()
    DOCS_DIR, out_pdf, chrome = args.docs, Path(args.out), find_browser(args.browser)
    if args.guide:
        print_pdf(guide_html(Path(args.guide)), out_pdf, chrome, args.keep_html)
        return
    today = datetime.date.today().strftime("%d %B %Y").lstrip("0")
    parts, toc = [], []
    for name, part, title in DOCS:
        body, h2s = convert(name, part, title)
        parts.append(body)
        items = "".join(
            f'<li><a href="#{hid}">{re.sub(r"<[^>]+>", "", txt)}</a></li>' for hid, txt in h2s
        )
        toc.append(
            f'<div class="tpart"><span>{part}</span><a href="#doc-{name.lower()}">{title}</a></div><ol>{items}</ol>'
        )

    cover = f"""
<div class="cover"><div class="band"></div>
  <div class="inner">
    <div class="kicker">Asymmetric co-op escape room &middot; Quest 3 + Arduino</div>
    <h1>Bomboo</h1>
    <div class="sub">Complete plan: structure, mechanics &amp; game logic, visuals, implementation, hardware and setup. Design source: Game Design Document_Bomboo.pdf</div>
    <div class="rule"></div>
    <div class="meta">Plan version 2 &middot; built {today}<br>
      Unity 6 (Quest 3 standalone) &middot; laptop bridge over Wi-Fi &middot; Arduino Uno + Grove</div>
  </div>
  <div class="contents">
    <div><b>Part 1</b>Structure</div>
    <div><b>Part 2</b>Mechanics &amp; Logic</div>
    <div><b>Part 3</b>Visuals</div>
    <div><b>Part 4</b>Implementation</div>
    <div><b>Part 5</b>Hardware</div>
    <div><b>Part 6</b>Setup Guide</div>
  </div>
  <div class="band bottom"></div></div>"""

    doc = f"""<!DOCTYPE html><html lang="en"><head><meta charset="utf-8">
<title>Bomboo - Complete Plan</title><style>{CSS}</style></head><body>
{cover}
<div class="toc"><h2>Contents</h2>{''.join(toc)}</div>
{''.join(parts)}
</body></html>"""
    print_pdf(doc, out_pdf, chrome, args.keep_html)


def print_pdf(doc: str, out_pdf: Path, chrome: str, keep_html: bool):
    out_pdf.parent.mkdir(parents=True, exist_ok=True)
    # A fresh browser profile in a temp dir, so the build doesn't touch the user's own profile.
    # Removed with ignore_errors because Windows can keep the profile locked for a moment after exit.
    tmp = tempfile.mkdtemp(prefix="bomboo-pdf-")
    try:
        html_path = Path(tmp, "bomboo_plan.html")
        html_path.write_text(doc, encoding="utf-8")
        if keep_html:
            shutil.copy(html_path, out_pdf.with_suffix(".html"))
        subprocess.run(
            [chrome, "--headless=new", "--disable-gpu", "--no-pdf-header-footer", "--allow-file-access-from-files",
             "--print-to-pdf-no-header", f"--user-data-dir={Path(tmp, 'profile')}",
             f"--print-to-pdf={out_pdf.resolve()}", html_path.resolve().as_uri()],
            check=True, capture_output=True, timeout=120,
        )
    finally:
        shutil.rmtree(tmp, ignore_errors=True)
    print("wrote", out_pdf)


if __name__ == "__main__":
    main()
