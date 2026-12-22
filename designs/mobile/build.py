#!/usr/bin/env python3
"""Builds designs/mobile/nsuosika-mobile.figcraft — the mobile-first design
frames for the NsuoSika PWA (CHIGA-D-122).

Four 390 x 844 phone frames, laid out left to right on one page:

   01 · Overview · phone      the owner's day on a phone: top bar, stats in
                              two columns, panel rows as cards, bottom tabs
   02 · Menu · drawer         the rail as a slide-in sheet behind the Menu button
   03 · Day close · cards     a table screen in stacked-card mode
   04 · Access · phone        sign-in first, shop card second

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
    rect(parent, 0, 0, W, 60, BG, name="top bar")
    rect(parent, 0, 59, W, 1, BORDER, name="top bar border")
    text(parent, 16, 18, "NsuoSika", 17, 600)
    button(parent, W - 76, 12, 60, 36, "Menu", BG, FG, 13, 4, BORDER)


def bottom_tabs(parent: int, active: str, tabs: list[str]) -> None:
    y = H - 68
    rect(parent, 0, y, W, 68, BG, name="tab bar")
    rect(parent, 0, y, W, 1, BORDER, name="tab bar border")
    slot = W / len(tabs)
    for index, tab in enumerate(tabs):
        x = int(index * slot)
        if tab == active:
            rect(parent, x + 6, y + 10, int(slot) - 12, 40, PRIMARY, 4, name="tab active")
            centred(parent, x, y + 24, int(slot), tab, 11, 600, PRIMARY_FG)
        else:
            centred(parent, x, y + 24, int(slot), tab, 11, 500, MUTED_FG)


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
menu = frame("02 · Menu · drawer", W + 40, 0)
dx = 90  # the drawer slides in from the Menu side (right)
rect(menu, 0, 0, W, H, MUTED, name="screen behind")
rect(menu, 0, 0, dx, H, BORDER, name="scrim")
rect(menu, dx, 0, 300, H, MUTED, name="drawer")
rect(menu, dx, 0, 1, H, BORDER, name="drawer edge")
text(menu, dx + 20, 18, "NsuoSika", 19, 600)
text(menu, dx + 20, 44, "nsuo · sika", 10, 400, MUTED_FG)
button(menu, dx + 232, 16, 56, 36, "Close", MUTED, FG, 12, 4, BORDER)

rect(menu, dx + 16, 76, 268, 44, BG, 4, BORDER, name="role badge")
text(menu, dx + 28, 84, "OWNER", 10, 600)
text(menu, dx + 28, 100, "Auntie Akos", 11, 400, MUTED_FG)

button(menu, dx + 16, 132, 268, 44, "Approvals", PRIMARY, PRIMARY_FG, 13)

text(menu, dx + 20, 192, "MONEY", 10, 600, MUTED_FG)
items = [
    ("Overview", True), ("Approvals", False), ("Debtors", False),
    ("Cash book", False), ("Day close", False), ("Reports", False),
]
for index, (label, active) in enumerate(items):
    y = 208 + index * 44
    if active:
        rect(menu, dx + 16, y, 268, 44, BG, 4, name="active item")
    text(menu, dx + 28, y + 14, label, 14, 600 if active else 400,
         FG if active else FG)

text(menu, dx + 20, 486, "OPERATIONS", 10, 600, MUTED_FG)
for index, label in enumerate(["Production", "Load-out", "Dispatch", "Settlement"]):
    text(menu, dx + 28, 502 + index * 44, label, 14, 400)
button(menu, dx + 16, 690, 268, 36, "Setup · 11", MUTED, FG, 12)
text(menu, dx + 16, 754, "Not in this role · ledger reports · accountant", 10, 400, MUTED_FG)
button(menu, dx + 16, 776, 120, 36, "Sign out", MUTED, FG, 12, 4, BORDER)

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
    ("Money check", [("Value loaded", "6,240.00"), ("Variance", "−85.00")], "PASS", None),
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

path = sys.argv[1] if len(sys.argv) > 1 else "/tmp/nsuosika-mobile.script.json"
with open(path, "w", encoding="utf-8") as handle:
    json.dump(script, handle, indent=1)
print(f"wrote {path} · {len(script)} steps · {_next_id - 2} nodes")
