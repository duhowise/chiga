#!/usr/bin/env python3
"""Design gate for Chiga (NsuoSika Edge).

Runs the four checks a frame must pass before it is evidence:

  identities — designs/build.py re-adds every fixture column and refuses a
               screen whose arithmetic does not tie;
  audit      — design.audit and design.assert --failOn high, one frame at a
               time (a page-wide run hits the measure cap and silently skips
               frames);
  measure    — every declared height covers what the frame paints and matches
               the pinned heights.json;
  overlap    — no page, sibling or escape overlap in the converted geometry.

Usage:
  python3 scripts/design-gate.py            # run every check
  python3 scripts/design-gate.py design     # identities · audit · measure · overlap
  python3 scripts/design-gate.py audit      # per-frame audit/assert only

Exit code 0 means every requested gate passed.
"""

import json
import shutil
import subprocess
import sys
import tempfile
from pathlib import Path

ROOT = Path(__file__).resolve().parent.parent
FIGCRAFT = ROOT / "designs" / "nsuosika.figcraft"
BUILD_SCRIPT = ROOT / "designs" / "build.py"
MEASURE_SCRIPT = ROOT / "designs" / "measure.py"
OVERLAP_SCRIPT = ROOT / "designs" / "overlap.py"
HEIGHTS = ROOT / "heights.json"


def run(args, cwd=ROOT):
    return subprocess.run(args, cwd=cwd, capture_output=True, text=True)


def gate_identities():
    build_json = ROOT / "build.json"
    try:
        result = run([sys.executable, str(BUILD_SCRIPT)])
        if result.returncode != 0:
            print(result.stdout[-2000:])
            print(result.stderr[-2000:], file=sys.stderr)
            print("FAIL identities — designs/build.py refused the set")
            return False
        lines = [line.strip() for line in result.stdout.splitlines() if line.strip()]
        identities = next((l for l in lines if "identities hold" in l), "identities unknown")
        print(f"PASS identities — {identities}")
        return True
    finally:
        build_json.unlink(missing_ok=True)


def frame_list():
    info = run(["figcraft-cli", "info", str(FIGCRAFT), "--json"])
    if info.returncode != 0:
        print(info.stderr[-2000:], file=sys.stderr)
        raise RuntimeError("figcraft-cli info failed")
    document = json.loads(info.stdout)
    return [(frame["id"], frame["name"]) for page in document["pages"] for frame in page["frames"]]


def gate_audit():
    frames = frame_list()
    script = []
    for frame_id, _ in frames:
        script.append({"command": "design.audit", "params": {"id": frame_id}})
        script.append({"command": "design.assert", "params": {"id": frame_id, "failOn": "high"}})

    with tempfile.NamedTemporaryFile("w", suffix=".json", delete=False) as handle:
        json.dump(script, handle)
        script_path = handle.name

    result = run(["figcraft-cli", "run", script_path, "--in", str(FIGCRAFT)])
    Path(script_path).unlink(missing_ok=True)
    if result.returncode != 0:
        print(result.stdout[-2000:])
        print(result.stderr[-2000:], file=sys.stderr)
        print("FAIL audit — figcraft-cli run exited non-zero")
        return False

    decoder = json.JSONDecoder()
    raw, index, values = result.stdout, 0, []
    while index < len(raw):
        while index < len(raw) and raw[index] in " \n\r\t":
            index += 1
        if index >= len(raw):
            break
        value, index = decoder.raw_decode(raw, index)
        values.append(value)

    if len(values) != len(script):
        print(f"FAIL audit — expected {len(script)} results, got {len(values)}")
        return False

    failures = []
    audited = 0
    for position, value in enumerate(values):
        frame_id, frame_name = frames[position // 2]
        if not value.get("ok"):
            failures.append((frame_id, frame_name, value.get("error", "command failed")))
            continue
        body = value.get("result") or {}
        if value["command"] == "design.audit":
            audited += 1
            counts = body.get("counts") or {}
            findings = sum(counts.values())
            if findings or body.get("truncated") or body.get("unchecked"):
                failures.append((frame_id, frame_name,
                                 f"audit findings={findings} truncated={body.get('truncated')} "
                                 f"unchecked={body.get('unchecked')}"))
        elif value["command"] == "design.assert":
            if not body.get("ok"):
                failures.append((frame_id, frame_name, f"assert failed: {body}"))

    if failures or audited != len(frames):
        print(f"FAIL audit — {audited} of {len(frames)} frames audited, {len(failures)} failed")
        for failure in failures[:20]:
            print("  ", failure)
        return False
    print(f"PASS audit — {audited} frames audited, design.assert --failOn high passed for all")
    return True


def convert_to_json(out_path):
    result = run(["figcraft-cli", "convert", str(FIGCRAFT), str(out_path)])
    if result.returncode != 0:
        print(result.stderr[-2000:], file=sys.stderr)
        raise RuntimeError("figcraft-cli convert failed")


def gate_measure():
    with tempfile.TemporaryDirectory() as temp:
        doc_path = Path(temp) / "document.json"
        convert_to_json(doc_path)
        result = run([sys.executable, str(MEASURE_SCRIPT), str(doc_path)], cwd=temp)
        if result.returncode != 0:
            print(result.stdout[-2000:])
            print(result.stderr[-2000:], file=sys.stderr)
            print("FAIL measure — designs/measure.py exited non-zero")
            return False
        measured = json.loads((Path(temp) / "heights.json").read_text())
        pinned = json.loads(HEIGHTS.read_text())
        diff = {key: (pinned.get(key), measured.get(key))
                for key in set(pinned) | set(measured)
                if pinned.get(key) != measured.get(key)}
        if diff:
            print(f"FAIL measure — {len(diff)} height(s) differ from heights.json")
            for key, (old, new) in sorted(diff.items())[:20]:
                print(f"  {key}: pinned {old} · measured {new}")
            return False
        print(f"PASS measure — {len(measured)} screens measured, heights.json in sync")
        return True


def gate_overlap():
    with tempfile.TemporaryDirectory() as temp:
        doc_path = Path(temp) / "document.json"
        convert_to_json(doc_path)
        result = run([sys.executable, str(OVERLAP_SCRIPT), str(doc_path)])
        if result.returncode != 0:
            print(result.stdout[-2000:])
            print(result.stderr[-2000:], file=sys.stderr)
            print("FAIL overlap — painted overlap found")
            return False
        summary = [line.strip() for line in result.stdout.splitlines() if line.strip()]
        print("PASS overlap — " + (summary[-1] if summary else "no painted overlaps"))
        return True


GATES = {
    "identities": gate_identities,
    "audit": gate_audit,
    "measure": gate_measure,
    "overlap": gate_overlap,
}
DESIGN = ["identities", "audit", "measure", "overlap"]


def main(argv):
    if not shutil.which("figcraft-cli"):
        print("figcraft-cli is not on PATH", file=sys.stderr)
        return 1
    requested = argv[1:] or DESIGN
    if requested == ["design"]:
        requested = DESIGN
    unknown = [name for name in requested if name not in GATES]
    if unknown:
        print(f"unknown gate(s): {', '.join(unknown)}", file=sys.stderr)
        return 1
    passed = True
    for name in requested:
        if not GATES[name]():
            passed = False
    print("DESIGN GATE " + ("PASS" if passed else "FAIL"))
    return 0 if passed else 1


if __name__ == "__main__":
    raise SystemExit(main(sys.argv))
