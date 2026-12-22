#!/usr/bin/env python3
"""Builds designs/mobile/nsuosika-mobile.figcraft — the mobile-first design
frames for the NsuoSika PWA (CHIGA-D-122).

Five 390 x 844 phone frames, laid out left to right on one page:

   01 · Overview · phone      the owner's day on a phone: sticky top bar, stats
                              in two columns, panel rows as cards, tab bar
   02 · More sheet            the More tab's list of every function, Pinned + All
   03 · Day close · cards     a table screen in stacked-card mode
   04 · Access · phone        sign-in first, shop card second
   05 · Setup · step 1        the four steps above a full-width step form

Run:
    python3 designs/mobile/build.py
    figcraft-cli run /tmp/nsuosika-mobile.script.json --out designs/mobile/nsuosika-mobile.figcraft
    figcraft-cli export --out designs/mobile/renders designs/mobile/nsuosika-mobile.figcraft

Colours are the app.css tokens: --bg #ffffff, --fg #0a0a0a, --muted #f5f5f5,
--border #e4e4e7, --muted-fg #52525b, --primary #18181b, --primary-fg #fafafa.
"""
from __future__ import annotations

import json
import sys

W, H = 390, 844
BG = "#ffffff"
FG = "#0a0a0a"
MUTED = "#f5f5f5"
BORDER = "#e4e4e7"
MUTED_FG = "#52525b"
PRIMARY = "#18181b"
PRIMARY_FG = "#fafafa"
WARN = "#b45309"

script: list[dict] = []
_next_id = 2  # Page 1 is id 1; every create takes the next id


def _add(command: str, params: dict) -> int:
    global _next_id
    node_id = _next_id
    _next_id += 1
    params = {"parent": params.pop("parent", None), **params}
    params = {k: v for k, v in params.items() if v is not None}
    script.append({"command": command, "params": params})
    return node_id


def frame(name: str, x: int, y: int) -> int:
    return _add("frame.create", {
        "name": name, "x": x, "y": y, "width": W, "height": H,
        "props": {"fills": [BG]},
    })


def rect(parent: int, x: int, y: int, w: int, h: int, fill: str = BG,
         radius: int = 0, stroke: str | None = None, name: str = "box") -> int:
    props: dict = {"fills": [fill]}
    if radius:
        props["cornerRadius"] = radius
    if stroke:
        props["strokes"] = [stroke]
    return _add("shape.rectangle", {
        "parent": parent, "name": name, "x": x, "y": y, "width": w, "height": h,
        "props": props,
    })


def text(parent: int, x: int, y: int, value: str, size: int = 13,
         weight: int = 400, color: str = FG, width: int | None = None,
         name: str | None = None) -> int:
    props: dict = {"fontSize": size, "fontWeight": weight, "fills": [color]}
    return _add("text.create", {
        "parent": parent, "x": x, "y": y, "text": value, "width": width,
        "props": props, "name": name or value[:24],
    })


def centred(parent: int, x: int, y: int, w: int, value: str, size: int = 13,
            weight: int = 500, color: str = FG) -> None:
    # Approximate centring by character count; good enough for a design frame.
    estimate = len(value) * size * 0.56
    text(parent, int(x + max(0, (w - estimate) / 2)), y, value, size, weight, color)


def button(parent: int, x: int, y: int, w: int, h: int, label: str,
           fill: str = MUTED, fg: str = FG, size: int = 13, radius: int = 4,
           stroke: str | None = None) -> None:
    rect(parent, x, y, w, h, fill, radius, stroke, name=f"button · {label}")
    centred(parent, x, y + (h - size) // 2 - 1, w, label, size, 500, fg)


def chip(parent: int, x: int, y: int, w: int, h: int, label: str,
         fill: str = MUTED, fg: str = FG, stroke: str | None = None) -> None:
    rect(parent, x, y, w, h, fill, 4, stroke, name=f"chip · {label}")
    centred(parent, x, y + (h - 10) // 2, w, label, 10, 600, fg)


def phone_topbar(parent: int) -> None:
    rect(parent, 0, 0, W, 44, BG, name="top bar")
    rect(parent, 0, 43, W, 1, BORDER, name="top bar border")
    text(parent, 16, 13, "NsuoSika", 17, 600)


def bottom_tabs(parent: int, active: str, tabs: list[str]) -> None:
    """The floating tab bar: icon above a small label, four tabs + More."""
    x, y, w, h = 10, H - 76, W - 20, 66
    rect(parent, x, y, w, h, BG, 8, BORDER, name="tab bar")
    slot = (w - 12) / len(tabs)
    for index, tab in enumerate(tabs):
        sx = int(x + 6 + index * slot)
        cy = y + 6
        glyph = PRIMARY_FG if tab == active else MUTED_FG
        if tab == active:
            rect(parent, sx + 3, cy, int(slot) - 6, 54, PRIMARY, 4, name="tab active")
        cx = int(sx + slot / 2)
        if tab == "More":
            for k in (-6, 0, 6):
                rect(parent, cx + k - 1, cy + 18, 3, 3, glyph, 2, name="more dot")
        else:
            rect(parent, cx - 8, cy + 10, 16, 16, BG, 4, glyph, name=f"icon · {tab}")
        centred(parent, sx, cy + 32, int(slot), tab, 9, 600 if tab == active else 500, glyph)


def status_strip(parent: int, y: int, chip_label: str, detail: str,
                 warning: bool = False) -> None:
    rect(parent, 16, y, W - 32, 44, MUTED, 4, name="status strip")
    chip(parent, 24, y + 11, max(56, len(chip_label) * 7 + 12), 22, chip_label,
         BORDER if not warning else "#fde68a", FG, WARN if warning else None)
    text(parent, 24 + max(56, len(chip_label) * 7 + 12) + 8, y + 15, detail, 12, 400, MUTED_FG)


# --------------------------------------------------------------------------- 1
overview = frame("01 · Overview · phone", 0, 0)
phone_topbar(overview)
text(overview, 16, 72, "Overview", 22, 600)
text(overview, 16, 100, "Ashaiman Pure Water · 1 Dec 2026", 12, 400, MUTED_FG)
button(overview, 16, 124, 44, 44, "‹", BG, FG, 20, 4, BORDER)
rect(overview, 64, 124, 142, 44, MUTED, 4, name="business date field")
text(overview, 76, 131, "BUSINESS DATE", 9, 600, MUTED_FG)
text(overview, 76, 145, "1 Dec 2026", 13, 500)
button(overview, 210, 124, 44, 44, "›", BG, FG, 20, 4, BORDER)
button(overview, W - 120, 124, 104, 44, "Refresh", MUTED, FG, 13, 4, BORDER)
status_strip(overview, 180, "BALANCED", "Bags and money agree")

# stats · two columns at phone width
cards = [
    ("In stock", "GH¢4,243.40", "503 bags · 18.5 kg"),
    ("In cash", "GH¢5,375.00", "3 accounts"),
    ("In debt", "GH¢240.00", "2 customers"),
]
for index, (label, value, note) in enumerate(cards):
    col, row = index % 2, index // 2
    x = 16 + col * (175 + 8)
    y = 236 + row * (86 + 8)
    rect(overview, x, y, 175, 86, BG, 8, BORDER, name=f"stat · {label}")
    text(overview, x + 12, y + 10, label.upper(), 9, 600, MUTED_FG)
    text(overview, x + 12, y + 28, value, 19, 600)
    text(overview, x + 12, y + 58, note, 11, 400, MUTED_FG)

button(overview, 16, 424, 118, 44, "Stock position", BG, FG, 13, 4, BORDER)
button(overview, 142, 424, 100, 44, "Cash book", BG, FG, 13, 4, BORDER)
button(overview, 250, 424, 80, 44, "Debtors", BG, FG, 13, 4, BORDER)

# panel with table rows as cards
rect(overview, 16, 482, W - 32, 186, BG, 8, BORDER, name="panel · Production")
text(overview, 28, 494, "Production", 14, 600)
text(overview, 28, 512, "Runs · good bags · cost per good bag", 11, 400, MUTED_FG)
for index, (run, batch, bags, cost) in enumerate([
    ("R-0411", "B-0412-A", "489", "5.60"),
    ("R-0412", "B-0412-B", "500", "5.80"),
]):
    y = 538 + index * 40
    rect(overview, 28, y, W - 56, 1 if index == 0 else 0, BORDER)
    text(overview, 28, y + 8, f"{run} · {batch}", 13, 500)
    text(overview, 200, y + 8, f"{bags} bags · GH¢{cost}", 12, 400, MUTED_FG)
    rect(overview, 28, y + 32, W - 56, 1, BORDER)
text(overview, 28, 640, "Cost per good bag · blended 571 reporting only", 10, 400, MUTED_FG)

bottom_tabs(overview, "Overview", ["Overview", "Approvals", "Debtors", "Day close", "More"])

# --------------------------------------------------------------------------- 2
# Frame 02 follows the Teams pattern (CHIGA-D-124): the three-dot More tab
# raises a sheet titled "More" — close button, Pinned, then every function by
# group, with the current screen marked.
menu = frame("02 · More sheet", W + 40, 0)
rect(menu, 0, 0, W, H, BORDER, name="scrim")
sheet_y = 40
rect(menu, 0, sheet_y, W, H - sheet_y + 16, BG, 8, name="sheet")
rect(menu, 16, sheet_y + 16, 40, 40, BG, 4, BORDER, name="close button")
text(menu, 30, sheet_y + 24, "✕", 15, 500)
text(menu, 150, sheet_y + 22, "More", 17, 600)


def sheet_row(parent: int, y: int, label: str, active: bool = False) -> None:
    if active:
        rect(parent, 17, y, W - 34, 50, MUTED, name="active row")
    rect(parent, 22, y + 16, 16, 16, BG, 4, BORDER, name=f"icon · {label}")
    text(parent, 46, y + 15, label, 15, 600 if active else 400)


text(menu, 20, sheet_y + 72, "PINNED", 10, 600, MUTED_FG)
rect(menu, 16, sheet_y + 88, W - 32, 50, BG, 8, BORDER, name="pinned card")
sheet_row(menu, sheet_y + 88, "Approvals")

text(menu, 20, sheet_y + 156, "ALL", 10, 600, MUTED_FG)
text(menu, 20, sheet_y + 180, "MONEY", 9, 600, MUTED_FG)
rect(menu, 16, sheet_y + 196, W - 32, 300, BG, 8, BORDER, name="money card")
for index, (label, active) in enumerate([
    ("Overview", True), ("Approvals", False), ("Debtors", False),
    ("Cash book", False), ("Day close", False), ("Reports", False),
]):
    sheet_row(menu, sheet_y + 196 + index * 50, label, active)

text(menu, 20, sheet_y + 512, "OPERATIONS", 9, 600, MUTED_FG)
rect(menu, 16, sheet_y + 528, W - 32, 150, BG, 8, BORDER, name="operations card")
for index, label in enumerate(["Production", "Load-out", "Dispatch"]):
    sheet_row(menu, sheet_y + 528 + index * 50, label)

text(menu, 20, sheet_y + 692, "Not in this role · ledger reports · accountant", 10, 400, MUTED_FG)
button(menu, 16, sheet_y + 716, W - 32, 48, "Sign out", BG, FG, 14, 4, BORDER)

# --------------------------------------------------------------------------- 3
day_close = frame("03 · Day close · cards", (W + 40) * 2, 0)
phone_topbar(day_close)
text(day_close, 16, 72, "Day close", 22, 600)
text(day_close, 16, 100, "Ashaiman Pure Water · 1 Dec 2026", 12, 400, MUTED_FG)
rect(day_close, 16, 124, W - 32, 44, MUTED, 4, name="business date field")
text(day_close, 28, 131, "BUSINESS DATE", 9, 600, MUTED_FG)
text(day_close, 28, 145, "1 Dec 2026", 13, 500)
button(day_close, W - 120, 124, 104, 44, "Refresh", MUTED, FG, 13, 4, BORDER)
status_strip(day_close, 180, "BALANCED", "Bags and money agree")

# stacked card rows replacing a five-column table
cards3 = [
    ("Bags check", [("Bags left", "1,000"), ("Bags right", "1,000"), ("Difference", "0")], "PASS", None),
    ("Money check", [("Value loaded", "6,240.00"), ("Variance · short", "85.00")], "PASS", None),
    ("MoMo wallets reconciled", [("Check", "2 of 3")], "OPEN", WARN),
]
y = 236
for title, rows, state, tone in cards3:
    height = 44 + len(rows) * 28
    rect(day_close, 16, y, W - 32, height, BG, 8, tone or BORDER, name=f"row card · {title}")
    text(day_close, 28, y + 12, title, 13, 600, FG, width=200)
    chip(day_close, W - 28 - 56, y + 10, 56, 22, state, MUTED,
         tone or FG, tone)
    for index, (label, value) in enumerate(rows):
        line_y = y + 42 + index * 28
        text(day_close, 28, line_y, label, 11, 400, MUTED_FG)
        text(day_close, W - 140, line_y, value, 12, 500, FG)
    y += height + 10

button(day_close, 16, y, W - 32, 44, "Sign the day close", BG, FG, 13, 4, BORDER)
bottom_tabs(day_close, "Day close", ["Overview", "Approvals", "Debtors", "Day close", "More"])

# --------------------------------------------------------------------------- 4
access = frame("04 · Access · phone", (W + 40) * 3, 0)
text(access, 16, 20, "Access", 24, 600)
text(access, 16, 52, "Ashaiman Pure Water · factory operations", 12, 400, MUTED_FG)
chip(access, W - 16 - 132, 24, 132, 30, "SESSION · SIGNED OUT", MUTED, FG)

rect(access, 16, 96, W - 32, 380, BG, 8, BORDER, name="sign-in card")
text(access, 32, 114, "Access", 22, 600)
text(access, 32, 144, "Ashaiman Pure Water", 12, 400, MUTED_FG)
text(access, 32, 174, "PHONE OR EMAIL", 10, 600, MUTED_FG)
rect(access, 32, 190, W - 64, 46, BG, 4, BORDER, name="login input")
text(access, 44, 204, "owner@nsuosika.local", 14, 400, MUTED_FG)
text(access, 32, 250, "PASSWORD", 10, 600, MUTED_FG)
rect(access, 32, 266, W - 64, 46, BG, 4, BORDER, name="password input")
rect(access, W - 32 - 58, 266, 58, 46, BG, 4, name="show button")
centred(access, W - 32 - 58, 282, 58, "Show", 13, 500, FG)
text(access, 32, 324, "Session · signed out", 11, 400, MUTED_FG)
button(access, 32, 346, W - 64, 48, "Sign in", PRIMARY, PRIMARY_FG, 14, 4)
text(access, 32, 406, "Reset · ask the owner", 11, 400, MUTED_FG)
text(access, 32, 430, "NsuoSika · v1.4.0", 10, 400, MUTED_FG)

rect(access, 16, 492, W - 32, 168, MUTED, 8, name="shop card")
text(access, 32, 504, "NsuoSika", 16, 600)
text(access, 32, 526, "nsuo · sika", 11, 400, MUTED_FG)
text(access, 32, 548, "Ashaiman · sachet water", 12, 400, MUTED_FG)
text(access, 32, 566, "Runs · Stock · Routes · Cash", 12, 400, MUTED_FG)
button(access, 32, 592, W - 64, 44, "New shop · Set up", BG, FG, 13, 4, BORDER)

# --------------------------------------------------------------------------- 5
# Setup (CHIGA-D-127): the four steps as a card above the form, then the
# current step's form card full width — field label above a 44px input, the
# back/continue row inside the card.
setup = frame("05 · Setup · step 1", (W + 40) * 4, 0)
text(setup, 16, 20, "Setup", 24, 600)
text(setup, 16, 52, "New shop · step 1 of 4", 12, 400, MUTED_FG)
chip(setup, W - 16 - 108, 24, 108, 30, "STEP 1 OF 4", MUTED, FG)

rect(setup, 16, 84, W - 32, 216, MUTED, 8, name="steps card")
text(setup, 28, 96, "STEPS", 10, 600, MUTED_FG)
for index, label in enumerate(["Shop", "Owner", "Sachet line", "Money"]):
    row_y = 116 + index * 44
    if index == 0:
        rect(setup, 24, row_y, W - 48, 44, BG, 4, name="step current")
    tone = FG if index == 0 else MUTED_FG
    text(setup, 36, row_y + 14, str(index + 1), 11, 600 if index == 0 else 400, tone)
    text(setup, 58, row_y + 12, label, 13, 600 if index == 0 else 400, tone)

rect(setup, 16, 312, W - 32, 424, BG, 8, BORDER, name="shop form card")
text(setup, 32, 328, "Shop", 20, 600)
text(setup, 32, 356, "Trading name · manifest name", 12, 400, MUTED_FG)
setup_fields = [
    ("TRADING NAME", "Adom Nsuo Pure Water"),
    ("SHOP CODE", "adom-nsuo"),
    ("MANIFEST NAME", "Adom Nsuo"),
    ("PAYMENT INSTRUCTION", "Pay MTN MoMo · 024 400 0001"),
]
for index, (label, placeholder) in enumerate(setup_fields):
    label_y = 384 + index * 72
    text(setup, 32, label_y, label, 10, 600, MUTED_FG)
    rect(setup, 32, label_y + 16, W - 64, 44, BG, 4, BORDER, name=f"input · {label}")
    text(setup, 44, label_y + 31, placeholder, 14, 400, MUTED_FG)
button(setup, 32, 676, 96, 44, "Access", BG, FG, 13, 4, BORDER)
button(setup, 138, 676, W - 64 - 106, 44, "Continue", PRIMARY, PRIMARY_FG, 14, 4)

path = sys.argv[1] if len(sys.argv) > 1 else "/tmp/nsuosika-mobile.script.json"
with open(path, "w", encoding="utf-8") as handle:
    json.dump(script, handle, indent=1)
print(f"wrote {path} · {len(script)} steps · {_next_id - 2} nodes")
