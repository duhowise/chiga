#!/usr/bin/env python3
"""Builds designs/backoffice/chiga-backoffice.figcraft — the desktop back-office
design frames (CHIGA-D-141 · CHIGA-D-142).

Nine frames on one page: eight 1448-wide platform screens over the 232 px rail
and one 760-wide public status page:

   01 · Due list              open follow-ups, bills, queries and service issues (design §5.11, §6.11)
   02 · Shops                 shop register + the setup attempts panel (CHIGA-D-142)
   03 · Shop · detail         shop, state, audit trail, bills, setup, health
   04 · Shop bills            bills, grace periods, payments and confirmation
   05 · Shop queries          one ledger per shop query, reply times, states
   06 · Platform settings · effective dating   settings versions, history, roles, operators
   07 · Shop setup            stage pipeline and invite codes
   08 · Audit trail           append-only platform audit rows
   09 · Status · public       the plain public /status page

Run:
    python3 designs/backoffice/build.py
    figcraft-cli run /tmp/chiga-backoffice.script.json --out designs/backoffice/chiga-backoffice.figcraft
    figcraft-cli export --out designs/backoffice/renders designs/backoffice/chiga-backoffice.figcraft

Colours are the app.css tokens: --bg #ffffff, --fg #0a0a0a, --muted #f5f5f5,
--border #e4e4e7, --muted-fg #52525b, --primary #18181b, --primary-fg #fafafa,
--warning #b45309.
"""
from __future__ import annotations

import json
import sys

W = 1448
RAIL = 232
CX = RAIL + 32          # content left edge
CW = W - CX - 32        # content width (1152)
GAP = 80
MIN_H = 900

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
_cursor_x = 0


def _add(command: str, params: dict) -> int:
    global _next_id
    node_id = _next_id
    _next_id += 1
    params = {"parent": params.pop("parent", None), **params}
    params = {k: v for k, v in params.items() if v is not None}
    script.append({"command": command, "params": params})
    return node_id


def frame(name: str, width: int = W, height: int = MIN_H) -> int:
    global _cursor_x
    x = _cursor_x
    _cursor_x += width + GAP
    return _add("frame.create", {
        "name": name, "x": x, "y": 0, "width": width, "height": height,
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
    props = {"fontSize": size, "fontWeight": weight, "fills": [color]}
    return _add("text.create", {
        "parent": parent, "x": x, "y": y, "text": value, "width": width,
        "props": props, "name": name or value[:24],
    })


def text_w(value: str, size: int) -> float:
    return len(value) * size * 0.56


def centred(parent: int, x: int, y: int, w: int, value: str, size: int = 13,
            weight: int = 500, color: str = FG) -> None:
    estimate = text_w(value, size)
    text(parent, int(x + max(0, (w - estimate) / 2)), y, value, size, weight, color)


def button(parent: int, x: int, y: int, w: int, h: int, label: str,
           fill: str = BG, fg: str = FG, size: int = 13, stroke: str | None = BORDER) -> None:
    rect(parent, x, y, w, h, fill, 4, stroke, name=f"button · {label}")
    centred(parent, x, y + (h - size) // 2 - 1, w, label, size, 500, fg)


def state_chip(parent: int, x: int, y: int, label: str, warning: bool = False) -> int:
    w = max(56, int(text_w(label.upper(), 11)) + 20)
    rect(parent, x, y, w, 22, MUTED, 4, WARN if warning else BORDER, name=f"chip · {label}")
    centred(parent, x, y + 5, w, label.upper(), 11, 600, FG)
    return w


def filter_chip(parent: int, x: int, y: int, label: str, active: bool = False) -> int:
    w = int(text_w(label, 13)) + 24
    rect(parent, x, y, w, 32, MUTED if active else BG, 4, FG if active else BORDER,
         name=f"filter chip · {label}")
    centred(parent, x, y + 8, w, label, 13, 600 if active else 400, FG)
    return w


def rail(parent: int, height: int, active: str) -> None:
    rect(parent, 0, 0, RAIL, height, MUTED, name="rail")
    text(parent, 20, 28, "Chiga", 20, 600)
    rect(parent, 20, 62, 192, 44, BG, 4, BORDER, name="role badge")
    text(parent, 28, 70, "BACK OFFICE", 11, 600)
    text(parent, 28, 86, "Chiga operator", 11, 400, MUTED_FG)
    groups = [
        ("Desk", ["Due list"]),
        ("Shops", ["Shops", "Shop setup", "Shop bills", "Shop queries"]),
        ("Operations", ["Service issues", "Alerts", "Errors", "Health", "Telemetry", "Verification", "Backup"]),
        ("Platform", ["Audit trail", "Data rights", "Mail", "Platform settings"]),
    ]
    y = 122
    for label, items in groups:
        text(parent, 24, y, label.upper(), 11, 500, MUTED_FG)
        y += 18
        for item in items:
            if item == active:
                rect(parent, 20, y, 192, 36, PRIMARY, 4, name=f"rail item · {item}")
                text(parent, 32, y + 9, item, 14, 500, PRIMARY_FG)
            else:
                text(parent, 32, y + 9, item, 14, 400, FG)
            y += 38
        y += 8
    rect(parent, 20, height - 44, 192, 1, BORDER, name="rail foot rule")
    text(parent, 32, height - 32, "Sign out", 13, 400, MUTED_FG)


def page_head(parent: int, title: str, subtitle: str) -> None:
    text(parent, CX, 24, title, 22, 600)
    text(parent, CX, 62, subtitle, 14, 400, MUTED_FG)


def stats(parent: int, y: int, cards: list[tuple[str, str, str, bool]]) -> int:
    gap = 12
    w = (CW - gap * (len(cards) - 1)) // len(cards)
    for index, (label, value, note, warning) in enumerate(cards):
        x = CX + index * (w + gap)
        rect(parent, x, y, w, 86, BG, 8, BORDER, name=f"stat · {label}")
        if warning:
            rect(parent, x, y + 1, 3, 84, WARN, 1, name="stat warning bar")
        text(parent, x + 16, y + 14, label.upper(), 11, 600, MUTED_FG)
        text(parent, x + 16, y + 32, value, 22, 600)
        text(parent, x + 16, y + 62, note, 12, 400, MUTED_FG)
    return y + 86


def filter_row(parent: int, y: int, labels: list[tuple[str, bool]]) -> int:
    x = CX
    for label, active in labels:
        x += filter_chip(parent, x, y, label, active) + 8
    return y + 32


def panel_box(parent: int, x: int, y: int, w: int, h: int, title: str,
              note: str | None = None) -> int:
    rect(parent, x, y, w, h, BG, 8, BORDER, name=f"panel · {title}")
    text(parent, x + 16, y + 14, title, 14, 600)
    if note:
        text(parent, x + 16, y + 34, note, 12, 400, MUTED_FG)
        return y + 58
    return y + 40


def kv_row(parent: int, x: int, y: int, label: str, value: str) -> None:
    text(parent, x, y, label, 12, 400, MUTED_FG)
    text(parent, x + 150, y, value, 13, 400)


def table_block(parent: int, x: int, y: int, w: int, columns: list[tuple[str, int, str]],
                rows: list[list[object]], footer: list[str] | None = None,
                row_h: int = 42) -> int:
    """columns: (label, width, 'l' | 'n'). Cells: str, ('muted', s),
    ('strong', s), ('chip', s, warning), ('button', s), ('buttons', [(label, w)])."""
    rect(parent, x, y, w, 30, MUTED, 4, name="table head")
    col_x = []
    cursor = 0
    for label, cw, align in columns:
        col_x.append(cursor)
        if align == "n":
            label_x = x + cursor + cw - 18 - int(text_w(label.upper(), 11))
        else:
            label_x = x + cursor + 14
        text(parent, label_x, y + 9, label.upper(), 11, 600, MUTED_FG)
        cursor += cw
    row_y = y + 30
    for row in rows:
        rect(parent, x, row_y, w, 1, BORDER, name="row rule")
        for index, cell in enumerate(row):
            cx = x + col_x[index] + 10
            cw = columns[index][1] - 20
            cy = row_y + 10
            if isinstance(cell, str):
                text(parent, cx, cy + 2, cell, 13, 400)
            elif cell[0] == "muted":
                text(parent, cx, cy + 2, cell[1], 13, 400, MUTED_FG)
            elif cell[0] == "strong":
                text(parent, cx, cy + 2, cell[1], 13, 600)
            elif cell[0] == "chip":
                state_chip(parent, cx, cy, cell[1], len(cell) > 2 and bool(cell[2]))
            elif cell[0] == "button":
                button(parent, cx, cy, min(cw, int(text_w(cell[1], 12)) + 24), 30,
                       cell[1], BG, FG, 12)
            elif cell[0] == "buttons":
                bx = cx
                for label, bw in cell[1]:
                    button(parent, bx, cy, bw, 30, label, BG, FG, 12)
                    bx += bw + 8
        row_y += row_h
    if footer is not None:
        rect(parent, x, row_y, 1, 1, BG, name="footer anchor")
        rect(parent, x, row_y, w, 36, MUTED, 0, name="table foot")
        cursor = 0
        for index, (label, cw, align) in enumerate(columns):
            value = footer[index] if index < len(footer) else ""
            if value:
                text(parent, x + cursor + 10, row_y + 11, value, 13, 600)
            cursor += cw
        row_y += 36
    return row_y


def chips_row(parent: int, x: int, y: int, labels: list[tuple[str, bool]]) -> None:
    cx = x
    for label, active in labels:
        cx += filter_chip(parent, cx, y, label, active) + 8


def field(parent: int, x: int, y: int, label: str, value: str, w: int) -> int:
    text(parent, x, y, label.upper(), 11, 600, MUTED_FG)
    rect(parent, x, y + 16, w, 36, BG, 4, BORDER, name=f"input · {label}")
    text(parent, x + 12, y + 27, value, 13, 400)
    return y + 62


# --------------------------------------------------------------------------- 1
# Due list (design §5.11): one row per open record condition, nothing stored.
due = frame("01 · Due list", W, MIN_H)
rail(due, MIN_H, "Due list")
page_head(due, "Due list", "Open follow-ups · shop bills · queries · service issues")
stats(due, 100, [
    ("Overdue", "2", "past due", True),
    ("Today", "3", "due by 18:00", False),
    ("Next 7 days", "4", "this week", False),
    ("Recurring", "1", "month start", False),
])
filter_row(due, 202, [
    ("All 9", True), ("Queries 3", False), ("Bills 4", False),
    ("Setup 1", False), ("Access review 1", False),
])
top = panel_box(due, CX, 252, CW, 350, "Due list",
                "From open records · no separate list")
table_block(due, CX + 16, top, CW - 32, [
    ("Record", 300, "l"), ("Shop", 230, "l"), ("Due", 160, "l"),
    ("State", 110, "l"), ("Urgency", 100, "l"), ("Actions", 220, "l"),
], [
    ["Shop reply · SC-0003", "Adom Nsuo Pure Water", "22 Dec 09:00",
     ("chip", "Overdue", True), "Urgent", ("button", "Reply to shop")],
    ["Payment confirm · SP-0002", "Tema Sachet Co", "22 Dec 14:00",
     ("chip", "Today"), "Normal", ("button", "Confirm payment")],
    ["Grace period · SB-0004", "Osu Water Works", "12 Jan 2027",
     ("chip", "Today"), "High", ("button", "Restrict shop")],
    ["Setup follow-up · a***@adomnsuo.gh", "—", "Today",
     ("chip", "Today"), "Normal", ("button", "Send follow-up")],
    ["Postmortem · INC-0002", "All shops", "14 Jan 2027",
     ("chip", "Later"), "High", ("button", "Write postmortem")],
], footer=["Check · 1 overdue + 3 today + 1 later = 5 due", "", "", "", "", ""])

# --------------------------------------------------------------------------- 2
# Shops: the shop register and the shipped setup attempts panel (CHIGA-D-142).
shops = frame("02 · Shops", W, MIN_H)
rail(shops, MIN_H, "Shops")
page_head(shops, "Shops", "Shop register · every shop on this installation")
rect(shops, CX, 100, 340, 36, BG, 4, BORDER, name="search input")
text(shops, CX + 12, 111, "Search shop, code or plan", 13, 400, MUTED_FG)
button(shops, CX + 352, 100, 84, 36, "Search")
filter_row(shops, 148, [("All 3", True), ("Active 2", False), ("Suspended 1", False)])
top = panel_box(shops, CX, 196, CW, 264, "Shops",
                "Suspended · every shop sign-in refused · no shop data deleted")
table_block(shops, CX + 16, top, CW - 32, [
    ("Trading name", 230, "l"), ("Shop code", 170, "l"), ("Plan", 100, "l"),
    ("State", 130, "l"), ("Last close", 160, "l"), ("Owner", 330, "l"),
], [
    [("strong", "Adom Nsuo Pure Water"), "adom-nsuo", "standard",
     ("chip", "Active"), "21 Dec 2026", "Ama Mensah · owner@adomnsuo.gh"],
    [("strong", "Tema Sachet Co"), "tema-sachet", "pro",
     ("chip", "Suspended", True), "20 Dec 2026", "Kofi Boateng · owner@temasachet.gh"],
    [("strong", "Osu Water Works"), "osu-water", "standard",
     ("chip", "Active"), "22 Dec 2026", "Esi Owusu · owner@osuwater.gh"],
], footer=["Check · 2 Active + 1 Suspended = 3 shops", "", "", "", "", ""])

top = panel_box(shops, CX, 476, CW, 222, "Setup attempts",
                "Code requested · shop not opened")
table_block(shops, CX + 16, top, CW - 32, [
    ("Email", 210, "l"), ("Trading name", 230, "l"), ("Code sent", 140, "l"),
    ("Codes sent", 96, "n"), ("State", 110, "l"), ("Follow-up", 130, "l"),
    ("Actions", 204, "l"),
], [
    ["a***@adomnsuo.gh", "Adom Nsuo Pure Water", "22 Dec 2026", "1",
     ("chip", "Waiting", True), "—", ("button", "Send follow-up")],
    ["k***@tema.test", "Tema Sachet Co", "21 Dec 2026", "2",
     ("chip", "Expired"), "23 Dec 2026", ("muted", "Followed up")],
], footer=["2 setup attempts", "", "", "", "1 waiting", "", ""])

# --------------------------------------------------------------------------- 3
# Shop detail: shop, state, audit trail, bills, setup and health.
detail = frame("03 · Shop · detail", W, MIN_H)
rail(detail, MIN_H, "Shops")
page_head(detail, "Shop · Adom Nsuo Pure Water", "Shop register · adom-nsuo · Active")

left_x, left_w = CX, 744
right_x, right_w = CX + 744 + 16, 392
top = panel_box(detail, left_x, 100, left_w, 222, "Shop")
for index, (label, value) in enumerate([
    ("Trading name", "Adom Nsuo Pure Water"),
    ("Shop code", "adom-nsuo"),
    ("Owner", "Ama Mensah · owner@adomnsuo.gh"),
    ("Plan", "standard"),
    ("Opened", "01 Dec 2026"),
]):
    kv_row(detail, left_x + 16, top + index * 30, label, value)

top = panel_box(detail, left_x, 338, left_w, 150, "Shop state",
                "Writes refused in Restricted and Suspended · reads and export stay")
text(detail, left_x + 16, top, "Active · since 01 Dec 2026", 13, 600)
button(detail, left_x + 16, top + 26, 96, 36, "Restrict")
button(detail, left_x + 120, top + 26, 176, 36, "Request suspension")
button(detail, left_x + 304, top + 26, 84, 36, "Cancel")

top = panel_box(detail, left_x, 504, left_w, 190, "Audit trail · this shop",
                "Platform actions mirrored to the shop audit trail")
for index, row in enumerate([
    "01 Dec 2026 · Shop opened · system",
    "18 Dec 2026 · Plan → pro · platform@chiga.local",
    "20 Dec 2026 · Bill SB-0004 issued · billing@chiga.local",
    "22 Dec 2026 · Payment SP-0002 recorded · billing@chiga.local",
]):
    text(detail, left_x + 16, top + index * 28, row, 13, 400)

top = panel_box(detail, right_x, 100, right_w, 196, "Shop bills",
                "Bill · amount · due")
for index, (label, value) in enumerate([
    ("Bill", "SB-0004"),
    ("Amount", "GH¢ 450.00"),
    ("Due", "12 Jan 2027"),
]):
    kv_row(detail, right_x + 16, top + index * 28, label, value)
button(detail, right_x + 16, top + 92, 120, 36, "Open shop bills")

top = panel_box(detail, right_x, 312, right_w, 196, "Shop setup",
                "Stage from shop facts")
for index, (label, value) in enumerate([
    ("Stage", "Routine"),
    ("Last close", "21 Dec 2026"),
    ("Closed days", "18"),
]):
    kv_row(detail, right_x + 16, top + index * 28, label, value)
button(detail, right_x + 16, top + 92, 132, 36, "Open shop setup")

top = panel_box(detail, right_x, 524, right_w, 196, "Health",
                "States and counts only")
for index, (label, value) in enumerate([
    ("Health", "Healthy"),
    ("Alerts", "0 open"),
    ("Verification", "Verified"),
]):
    kv_row(detail, right_x + 16, top + index * 28, label, value)
button(detail, right_x + 16, top + 92, 140, 36, "Open verification")

# --------------------------------------------------------------------------- 4
# Shop bills: due bills, grace periods, payments awaiting a second operator.
bills = frame("04 · Shop bills", W, MIN_H)
rail(bills, MIN_H, "Shop bills")
page_head(bills, "Shop bills", "Bills · payments · grace periods")
stats(bills, 100, [
    ("Outstanding", "GH¢ 1,200.00", "2 Open + 1 Part paid", False),
    ("Grace period", "1", "GH¢ 600.00", True),
    ("Received · Dec", "GH¢ 900.00", "2 payments", False),
    ("Payments to confirm", "1", "recorded by another operator", True),
])
top = panel_box(bills, CX, 202, CW, 264, "Due and overdue",
                "One open or part paid bill per shop")
table_block(bills, CX + 16, top, CW - 32, [
    ("Bill", 120, "l"), ("Shop", 220, "l"), ("Plan", 100, "l"),
    ("Amount", 130, "n"), ("Due", 140, "l"), ("State", 120, "l"),
    ("Actions", 290, "l"),
], [
    ["SB-0004", "Osu Water Works", "standard", "GH¢ 450.00", "12 Jan 2027",
     ("chip", "Open"), ("button", "Record payment")],
    ["SB-0003", "Adom Nsuo Pure Water", "standard", "GH¢ 150.00", "28 Dec 2026",
     ("chip", "Part paid"), ("button", "Record payment")],
    ["SB-0002", "Tema Sachet Co", "pro", "GH¢ 600.00", "20 Dec 2026",
     ("chip", "Open"), ("button", "Record payment")],
], footer=["Check · 450.00 + 150.00 + 600.00 = 1,200.00 outstanding", "", "", "", "", "", ""])

top = panel_box(bills, CX, 482, CW, 180, "Grace period",
                "Restrict shop after grace ends · suspension needs an approval")
table_block(bills, CX + 16, top, CW - 32, [
    ("Shop", 240, "l"), ("Bill", 130, "l"), ("Amount", 140, "n"),
    ("Grace ends", 160, "l"), ("Promise", 150, "l"), ("Actions", 300, "l"),
], [
    ["Tema Sachet Co", "SB-0002", "GH¢ 600.00", "27 Dec 2026", "—",
     ("buttons", [("Promise", 110), ("Restrict shop", 124)])],
], footer=["Check · 1 Grace + 0 Restricted · GH¢ 600.00", "", "", "", "", ""])

top = panel_box(bills, CX, 678, CW, 180, "Payments",
                "Recorded by one operator · confirmed by another")
table_block(bills, CX + 16, top, CW - 32, [
    ("Payment", 120, "l"), ("Bill", 120, "l"), ("Shop", 220, "l"),
    ("Method", 100, "l"), ("Reference", 130, "l"), ("Amount", 130, "n"),
    ("State", 120, "l"), ("Actions", 180, "l"),
], [
    ["SP-0002", "SB-0003", "Adom Nsuo Pure Water", "MoMo", "MM-7712",
     "GH¢ 300.00", ("chip", "Recorded", True), ("button", "Confirm payment")],
])

# --------------------------------------------------------------------------- 5
# Shop queries: one ledger per shop query, reply times and message states.
queries = frame("05 · Shop queries", W, MIN_H)
rail(queries, MIN_H, "Shop queries")
page_head(queries, "Shop queries", "One ledger per shop query · shop replies are mailed")
stats(queries, 100, [
    ("Open", "4", "3 Open + 1 Waiting", False),
    ("First reply", "2.4 h", "average · 7 days", False),
    ("Replied on time", "92%", "11 on time · 1 overdue", False),
    ("Reopened", "1", "7 days", False),
])
filter_row(queries, 202, [
    ("Open 3", True), ("Waiting 1", False), ("Resolved 2", False), ("Closed 5", False),
])
top = panel_box(queries, CX, 252, CW, 306, "Shop queries",
                "Internal notes never leave the platform · shop replies are mailed")
table_block(queries, CX + 16, top, CW - 32, [
    ("Query", 100, "l"), ("Shop", 230, "l"), ("Category", 110, "l"),
    ("Urgency", 110, "l"), ("Assignee", 190, "l"), ("Due", 150, "l"),
    ("State", 120, "l"), ("Actions", 110, "l"),
], [
    ["SC-0003", "Adom Nsuo Pure Water", "Books", ("chip", "Urgent", True),
     "support@chiga.local", "22 Dec 09:00", ("chip", "Open"), ("button", "Open")],
    ["SC-0002", "Tema Sachet Co", "Shop bills", ("chip", "High"),
     "billing@chiga.local", "22 Dec 14:00", ("chip", "Open"), ("button", "Open")],
    ["SC-0001", "Osu Water Works", "Access", ("chip", "Normal"),
     "support@chiga.local", "23 Dec 10:00", ("chip", "Waiting"), ("button", "Open")],
    ["SC-0004", "Adom Nsuo Pure Water", "Telemetry", ("chip", "Normal"),
     "engineer@chiga.local", "24 Dec 10:00", ("chip", "Waiting"), ("button", "Open")],
], footer=["Check · 3 Open + 1 Waiting = 4 queries", "", "", "", "", "", "", ""])

# --------------------------------------------------------------------------- 6
# Platform settings: effective-dated values, history, roles and operators.
settings = frame("06 · Platform settings · effective dating", W, 1040)
rail(settings, 1040, "Platform settings")
page_head(settings, "Platform settings", "Effective dating · append-only · one audit row per change")

sx, sw = CX, 744
hx, hw = CX + 744 + 16, 392

top = panel_box(settings, sx, 100, sw, 372, "Shop bills",
                "Changed · 22 Dec 2026 · platform@chiga.local")
for index, (label, value) in enumerate([
    ("Grace days", "7"),
    ("Restrict days", "14"),
    ("Export window days", "30"),
]):
    field(settings, sx + 16 + (index % 2) * 360, top + (index // 2) * 70, label, value, 340)
field(settings, sx + 16, top + 144, "Payment instructions",
      "MoMo · MTN 024 000 0000 · reference SB-0001", 700)
button(settings, sx + 16, top + 232, 130, 36, "Save changes", PRIMARY, PRIMARY_FG, 13, None)
button(settings, sx + 156, top + 232, 120, 36, "Add reason")
button(settings, sx + 286, top + 232, 120, 36, "Effective dating")

top = panel_box(settings, sx, 488, sw, 222, "Plans",
                "Changed · 20 Dec 2026 · platform@chiga.local")
table_block(settings, sx + 16, top, sw - 32, [
    ("Code", 160, "l"), ("Label", 260, "l"), ("Monthly · GH¢", 160, "n"), ("Actions", 130, "l"),
], [
    ["standard", "Standard", "300.00", ("muted", "Edit")],
    ["pro", "Pro", "600.00", ("muted", "Edit")],
], footer=["Check · 2 plans · default standard", "", "", ""])

top = panel_box(settings, sx, 726, sw, 286, "Reply targets",
                "Changed · 20 Dec 2026 · platform@chiga.local")
table_block(settings, sx + 16, top, sw - 32, [
    ("Urgency", 160, "l"), ("First reply", 200, "l"), ("Resolution", 200, "l"),
    ("Waiting days", 130, "n"),
], [
    ["Urgent", "4 h", "24 h", "3"],
    ["High", "8 h", "3 d", "3"],
    ["Normal", "1 d", "7 d", "3"],
    ["Low", "3 d", "14 d", "3"],
])
text(settings, sx + 16, 726 + 286 - 26, "Setup quiet days 2", 12, 400, MUTED_FG)

top = panel_box(settings, hx, 100, hw, 228, "Effective dating · Grace days",
                "Append-only · a correction keeps the earlier row")
table_block(settings, hx + 16, top, hw - 32, [
    ("Effective", 120, "l"), ("Value", 60, "n"), ("By", 180, "l"),
], [
    ["01 Dec 2026", "7", "platform@chiga.local"],
    ["18 Dec 2026", "5", "operator@chiga.local"],
    ["22 Dec 2026", "7", "platform@chiga.local"],
])

top = panel_box(settings, hx, 344, hw, 310, "Operators",
                "Role · last sign-in · access review")
table_block(settings, hx + 16, top, hw - 32, [
    ("Login", 170, "l"), ("Role", 90, "l"), ("Seen", 100, "l"),
], [
    ["platform@chiga.local", "Owner", "22 Dec"],
    ["support@chiga.local", "Support", "22 Dec"],
    ["billing@chiga.local", "Billing", "21 Dec"],
    ["engineer@chiga.local", "Engineer", "20 Dec"],
])
button(settings, hx + 16, 344 + 310 - 52, 132, 36, "Review access")

top = panel_box(settings, hx, 670, hw, 156, "Notice",
                "Immediate switch · no future-dated maintenance")
for index, (label, value) in enumerate([
    ("Maintenance", "Off"),
    ("Announcement", "Month end close · Saturday"),
    ("Window", "02 Jan 2027 01:00–03:00 GMT"),
]):
    kv_row(settings, hx + 16, top + index * 26, label, value)

# --------------------------------------------------------------------------- 7
# Shop setup: stage pipeline from shop facts and invite codes.
setup = frame("07 · Shop setup", W, MIN_H)
rail(setup, MIN_H, "Shop setup")
page_head(setup, "Shop setup", "Stages from shop facts · counts only")
stats(setup, 100, [
    ("Opening", "2", "next · opening balances", False),
    ("First run", "1", "next · production run", False),
    ("First trip", "1", "next · load-out", False),
    ("Routine", "3", "closing every day", False),
])
filter_row(setup, 202, [
    ("All 7", False), ("Opening 2", True), ("First run 1", False),
    ("First trip 1", False), ("First close 0", False), ("Routine 3", False),
])
top = panel_box(setup, CX, 252, CW, 264, "Shops",
                "Quiet · 2 d when the last close is older than two days")
table_block(setup, CX + 16, top, CW - 32, [
    ("Shop", 240, "l"), ("Stage", 130, "l"), ("Days", 80, "n"),
    ("Last close", 150, "l"), ("Owner", 240, "l"), ("Next step", 190, "l"),
    ("Actions", 90, "l"),
], [
    ["Adom Nsuo Pure Water", ("chip", "Routine"), "24 d", "21 Dec 2026",
     "Ama Mensah", "—", ("button", "Open")],
    ["Osu Water Works", ("chip", "First run", True), "2 d", "—",
     "Esi Owusu", "Production run", ("button", "Open")],
    ["Kumasi Sachet Co", ("chip", "Opening", True), "1 d", "—",
     "Yaw Asare", "Opening balances", ("button", "Open")],
], footer=["Check · 1 Routine + 1 First run + 1 Opening = 3 shops", "", "", "", "", "", ""])

top = panel_box(setup, CX, 532, CW, 186, "Invite codes",
                "One code per shop · consumed on setup")
table_block(setup, CX + 16, top, CW - 32, [
    ("Code", 140, "l"), ("Label", 260, "l"), ("Expires", 150, "l"),
    ("State", 120, "l"), ("Used by", 230, "l"), ("Actions", 220, "l"),
], [
    ["ASH-7K2Q", "Kumasi Sachet Co", "30 Dec 2026", ("chip", "Unused"), "—",
     ("button", "Revoke")],
    ["TEMA-4M1P", "Tema Sachet Co", "12 Dec 2026", ("chip", "Used"), "tema-sachet",
     ("muted", "—")],
])

# --------------------------------------------------------------------------- 8
# Audit trail: append-only platform rows.
audit = frame("08 · Audit trail", W, MIN_H)
rail(audit, MIN_H, "Audit trail")
page_head(audit, "Audit trail", "Platform actions · append-only")
rect(audit, CX, 100, 340, 36, BG, 4, BORDER, name="audit filter input")
text(audit, CX + 12, 111, "Filter actor, action, subject", 13, 400, MUTED_FG)
button(audit, CX + 352, 100, 110, 36, "Export CSV")
top = panel_box(audit, CX, 152, CW, 390, "Audit trail",
                "One row per change · never edited")
table_block(audit, CX + 16, top, CW - 32, [
    ("At", 150, "l"), ("Actor", 210, "l"), ("Role", 100, "l"),
    ("Action", 190, "l"), ("Subject", 230, "l"), ("Reason", 240, "l"),
], [
    ["22 Dec 14:02", "platform@chiga.local", "Owner", "Setting changed",
     "Grace days", "Settlement cadence"],
    ["22 Dec 13:40", "billing@chiga.local", "Billing", "Payment recorded",
     "SP-0002", "MM-7712"],
    ["22 Dec 11:15", "owner@chiga.local", "Owner", "Shop suspended",
     "tema-sachet", "Bill overdue"],
    ["22 Dec 09:05", "support@chiga.local", "Support", "Query reply",
     "SC-0003", "Reply to shop"],
    ["21 Dec 16:22", "engineer@chiga.local", "Engineer", "Backup restored",
     "adom-nsuo", "AP-0004"],
    ["21 Dec 09:00", "system", "System", "Bills issued", "22 shops", "Month start"],
], footer=["Check · 6 rows · 22 Dec 2026", "", "", "", "", ""])

# --------------------------------------------------------------------------- 9
# Public status: plain page, no script, no shop name or amount.
status = frame("09 · Status · public", 760, 640)
text(status, 32, 32, "Chiga", 20, 600)
text(status, 32, 72, "Status", 22, 600)
text(status, 32, 108, "Checked 22 Dec 2026 14:20 GMT", 12, 400, MUTED_FG)
rect(status, 32, 140, 696, 44, MUTED, 4, name="maintenance line")
text(status, 44, 154, "Maintenance · 02 Jan 2027 01:00–03:00 GMT", 13, 400)

rect(status, 32, 200, 696, 220, BG, 8, BORDER, name="incident card")
state_chip(status, 48, 216, "Major", True)
state_chip(status, 108, 216, "Monitoring")
text(status, 48, 250, "Day close blocked on an empty live day", 16, 600)
for index, (time, text_value) in enumerate([
    ("14:02", "Monitoring · Fix deployed · day close checked on 3 shops"),
    ("13:20", "Identified · Cause found in the live day read"),
    ("12:55", "Investigating · Day close answers blocked on a fresh shop"),
]):
    y = 288 + index * 46
    text(status, 48, y, time, 12, 400, MUTED_FG)
    text(status, 96, y, text_value, 13, 400)

rect(status, 32, 436, 696, 128, BG, 8, BORDER, name="resolved card")
state_chip(status, 48, 452, "Resolved")
text(status, 48, 486, "Telemetry ingest delay", 14, 600)
text(status, 48, 514, "Resolved 21 Dec 2026 16:40 · Minor", 12, 400, MUTED_FG)
text(status, 32, 588, "Chiga · shop bookkeeping · status", 12, 400, MUTED_FG)

path = sys.argv[1] if len(sys.argv) > 1 else "/tmp/chiga-backoffice.script.json"
with open(path, "w", encoding="utf-8") as handle:
    json.dump(script, handle, indent=1)
print(f"wrote {path} · {len(script)} steps · {_next_id - 2} nodes")
