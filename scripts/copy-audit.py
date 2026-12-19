#!/usr/bin/env python3
"""Copy audit — no protocol words or developer sentences in operator copy.

W0-03 puts operator-facing refusal states on the wire as short state words
(`Access · not permitted`, `Session · expired`, `Credentials · invalid`). The
screen prints them verbatim, so they must never carry HTTP codes, header or
cookie words, framework vocabulary, snake_case error codes or sentences.

    python3 scripts/copy-audit.py

Exits non-zero on the first finding and names the file, line and literal.
"""

from __future__ import annotations

import re
import sys
from pathlib import Path

ROOT = Path(__file__).resolve().parent.parent
SOURCES = (
    ROOT / "src" / "Chiga.Core",
    ROOT / "src" / "Chiga.Worker",
)
SKIP_PARTS = {"bin", "obj", "build"}

# A state literal always carries the middle dot the design uses.
STATE_WITH_DOT = re.compile(r'"((?:[^"\\]|\\.)*·(?:[^"\\]|\\.)*)"')
REFUSAL = re.compile(r'AccessRefusalException\s*\(\s*\d+\s*,\s*"((?:[^"\\]|\\.)*)"')
REFUSE = re.compile(r'Refuse\s*\(\s*\d+\s*,\s*"((?:[^"\\]|\\.)*)"')
API_ERROR = re.compile(r'new\s+ApiError\s*\(\s*"((?:[^"\\]|\\.)*)"')

BANNED = re.compile(
    r"(http_\d{3}"
    r"|\bhttp\b"
    r"|\b(?:401|403|404|405|409|500)\b"
    r"|\bidempotenc\w*"
    r"|\bendpoint\b"
    r"|\bpayload\b"
    r"|\bnull\b"
    r"|\bundefined\b"
    r"|\bjson\b"
    r"|stack trace"
    r"|\bexception\b"
    r"|\bdto\b"
    r"|\bcookie\b"
    r"|\bcsrf\b"
    r"|\bheader\b"
    r"|\btoken\b"
    r"|\bstatus code\b"
    r"|\bsession id\b)",
    re.I,
)

SNAKE_CODE = re.compile(r"^[a-z0-9]+(_[a-z0-9]+)+$")
SENTENCE_END = re.compile(r"[.!?](\s|$)")
PLAIN_WORDS = re.compile(r"^[A-Za-z0-9 ·'\-]+$")


def source_files():
    files = []
    for root in SOURCES:
        for path in sorted(root.rglob("*.cs")):
            if any(part in SKIP_PARTS for part in path.parts):
                continue
            files.append(path)
    return files


def literals_in(text: str):
    found = []
    for line_no, line in enumerate(text.splitlines(), 1):
        for match in STATE_WITH_DOT.finditer(line):
            found.append((line_no, match.group(1), "state"))
        for pattern in (REFUSAL, REFUSE, API_ERROR):
            for match in pattern.finditer(line):
                found.append((line_no, match.group(1), "refusal"))
    return found


def main() -> int:
    literals = []
    for path in source_files():
        text = path.read_text(encoding="utf-8", errors="ignore")
        for line_no, literal, kind in literals_in(text):
            literals.append((str(path.relative_to(ROOT)), line_no, literal, kind))

    # Deduplicate repeated helper literals while keeping their first location.
    seen = {}
    for name, line_no, literal, kind in literals:
        key = (literal, kind)
        if key not in seen:
            seen[key] = (name, line_no)

    unescaped = {}
    for name, line_no, literal, kind in literals:
        value = literal.replace('\\"', '"')
        # Interpolated templates (`$"{group} · {action}"`) are formatting, not
        # operator copy; the state lines they produce are checked in faces.
        if "{" in value or "}" in value:
            continue
        unescaped[(literal, kind)] = value

    hits = []
    for (literal, kind), (name, line_no) in seen.items():
        if (literal, kind) not in unescaped:
            continue
        value = unescaped[(literal, kind)]
        reasons = []
        if BANNED.search(value):
            reasons.append("protocol vocabulary")
        if SNAKE_CODE.match(value.strip()):
            reasons.append("snake_case error code")
        if SENTENCE_END.search(value):
            reasons.append("sentence punctuation")
        if not PLAIN_WORDS.match(value):
            reasons.append("unexpected punctuation")
        if kind == "state" and " · " not in value:
            reasons.append("state must be words separated by ·")
        if reasons:
            hits.append((name, line_no, literal, ", ".join(reasons)))

    states = sorted({value for (literal, kind), value in unescaped.items() if kind == "state"})
    refusals = sorted({value for (literal, kind), value in unescaped.items() if kind == "refusal"})
    print(
        f"copy audit · {len(states)} state words · {len(refusals)} refusal literals"
        f" · {len(hits)} findings"
    )
    for value in states:
        print(f"  state   {value}")
    for name, line_no, literal, reason in hits:
        print(f"  FAIL {name}:{line_no} · {literal!r} · {reason}")
    if hits:
        print("copy audit failed — operator copy carries protocol vocabulary or a sentence")
        return 1
    print("copy audit holds — 0 protocol words · 0 error codes · 0 sentences in operator copy")
    return 0


if __name__ == "__main__":
    sys.exit(main())
