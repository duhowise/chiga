#!/usr/bin/env python3
"""Frame parity audit for Chiga (NsuoSika Edge).

Every design frame must carry a parity record that names the frame's current
id, points at an existing scale-2 render, and has a Verdict table with no
missing or invented row. The audit reads the shipped `.figcraft` through
`figcraft-cli info --json`; it never trusts a copied frame list.

Usage:
  python3 scripts/parity-audit.py

Exits 0 only when all frames are covered and every parity record is complete.
"""

from __future__ import annotations

import json
import re
import subprocess
import sys
from pathlib import Path

ROOT = Path(__file__).resolve().parent.parent
FIGCRAFT = ROOT / "designs" / "nsuosika.figcraft"
PARITY = ROOT / "docs" / "product" / "parity"

FRAMES_LINE = re.compile(r"^\*\*Frames:\*\*\s*(.+)$", re.M)
FRAME_ENTRY = re.compile(r"`([^`]+)`\s*\(frame\s+(\d+);\s*`(designs/renders/[^`]+\.png)`\)")
RENDER_REF = re.compile(r"designs/renders/[A-Za-z0-9._-]+\.png")
MISSING_NOTE = re.compile(r"\*\*Missing(?:\s*\([^)]*\))?:?\*\*", re.I)
INVENTED_NOTE = re.compile(r"\*\*Invented(?:\s*\([^)]*\))?:?\*\*", re.I)
ALLOWED_VERDICT = re.compile(r"^(present|divergence)\b", re.I)


def load_frames() -> dict[str, int]:
    result = subprocess.run(
        ["figcraft-cli", "info", str(FIGCRAFT), "--json"],
        cwd=ROOT,
        capture_output=True,
        text=True,
    )
    if result.returncode != 0:
        print(result.stderr[-2000:], file=sys.stderr)
        raise SystemExit("PARITY AUDIT FAIL — figcraft-cli info failed")
    document = json.loads(result.stdout)
    frames: dict[str, int] = {}
    for page in document["pages"]:
        for frame in page["frames"]:
            frames[frame["name"]] = frame["id"]
    return frames


def verdict_rows(text: str) -> list[tuple[str, str]]:
    match = re.search(r"^## Verdict\b(.*?)(?=^## |\Z)", text, re.M | re.S)
    if not match:
        return []
    rows: list[tuple[str, str]] = []
    for line in match.group(1).splitlines():
        if not line.startswith("|"):
            continue
        cells = [cell.strip() for cell in line.strip().strip("|").split("|")]
        if len(cells) < 3:
            continue
        if all(set(cell) <= set("-: ") for cell in cells):
            continue
        if cells[-1].lower() == "verdict" or cells[0].lower().startswith("section"):
            continue
        rows.append((cells[0], cells[-1]))
    return rows


def main() -> int:
    frames = load_frames()
    by_id = {frame_id: name for name, frame_id in frames.items()}
    frames_dir = ROOT / "designs" / "renders"
    files = sorted(PARITY.glob("*.md"))
    findings: list[str] = []
    covered: dict[str, list[str]] = {name: [] for name in frames}
    total_rows = 0
    missing_rows = 0
    invented_rows = 0
    render_refs = 0

    for path in files:
        text = path.read_text(encoding="utf-8")
        name = path.name
        match = FRAMES_LINE.search(text)
        entries = FRAME_ENTRY.findall(match.group(1)) if match else []
        if not match:
            findings.append(f"{name}: missing **Frames:** line")
            continue
        if not entries:
            findings.append(f"{name}: **Frames:** line has no `name` (frame id; render) entries")
            continue
        for frame_name, frame_id_text, render_path in entries:
            frame_id = int(frame_id_text)
            if frame_name not in frames:
                findings.append(f"{name}: unknown frame name `{frame_name}`")
                continue
            if frames[frame_name] != frame_id:
                findings.append(
                    f"{name}: `{frame_name}` names frame {frame_id}, "
                    f"design has {frames[frame_name]}"
                )
            if render_path not in text:
                findings.append(f"{name}: render `{render_path}` is not referenced in the record")
            if not (ROOT / render_path).is_file() or (ROOT / render_path).stat().st_size == 0:
                findings.append(f"{name}: render `{render_path}` is missing or empty")
            covered[frame_name].append(name)
        for ref in set(RENDER_REF.findall(text)):
            render_refs += 1
            if not (ROOT / ref).is_file():
                findings.append(f"{name}: referenced render `{ref}` does not exist")

        rows = verdict_rows(text)
        if not rows:
            findings.append(f"{name}: no ## Verdict table rows")
        for label, verdict in rows:
            total_rows += 1
            lowered = verdict.lower()
            if lowered.startswith("missing"):
                missing_rows += 1
                findings.append(f"{name}: missing row `{label}`")
            elif lowered.startswith("invented"):
                invented_rows += 1
                findings.append(f"{name}: invented row `{label}`")
            elif not ALLOWED_VERDICT.match(verdict):
                findings.append(f"{name}: verdict `{verdict}` on `{label}` is not present or divergence")
        if not MISSING_NOTE.search(text):
            findings.append(f"{name}: missing **Missing** note")
        if not INVENTED_NOTE.search(text):
            findings.append(f"{name}: missing **Invented** note")

    uncovered = [name for name, owners in covered.items() if not owners]
    for frame_name in uncovered:
        findings.append(f"frame `{frame_name}` ({frames[frame_name]}) has no parity record")
    if findings:
        for finding in findings:
            print(f"FAIL {finding}")
        print(
            f"PARITY AUDIT FAIL — {len(frames)} frames · {len(files)} records · "
            f"{len(uncovered)} uncovered · {missing_rows} missing rows · "
            f"{invented_rows} invented rows · {len(findings)} findings"
        )
        return 1

    print(
        f"PARITY AUDIT PASS — {len(frames)} frames · {len(files)} records · "
        f"{total_rows} verdict rows · {render_refs} renders · "
        f"0 missing rows · 0 invented rows"
    )
    return 0


if __name__ == "__main__":
    raise SystemExit(main())
