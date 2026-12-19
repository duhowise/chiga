#!/usr/bin/env python3
"""Prove nothing is painted on top of anything else.

A design file can look right in one frame and still be a stack: 21 screens
created with no position are 21 screens on the same coordinate, and only the
last one is visible. `design.audit` cannot see that — it measures inside a
frame, and it stops measuring after a cap. This walks the geometry instead:

  * page   — two top-level frames on one page whose boxes intersect
  * sibling — two layers in one frame whose painted boxes intersect
  * escape  — a child outside a parent that does NOT clip, so it paints over
              whatever sits beside that parent
  * clip    — a child outside a parent that DOES clip, so the child is cut off

A stroke is drawn inside a frame, so a child may overhang its parent by up to
1px without painting over anything. Anything past that is a defect.

Usage: figcraft-cli convert file.figcraft /tmp/x.json && python3 overlap.py /tmp/x.json
"""
import json
import sys

EPS = 1.5  # a 1px stroke inset is not an overlap


def box(node, ox, oy):
    t = node.get("transform") or [1, 0, 0, 1, 0, 0]
    x, y = ox + t[4], oy + t[5]
    return x, y, x + (node.get("width") or 0), y + (node.get("height") or 0)


def shown(node):
    return node.get("visible", True) is not False


def overlap(a, b):
    ix = min(a[2], b[2]) - max(a[0], b[0])
    iy = min(a[3], b[3]) - max(a[1], b[1])
    return ix > EPS and iy > EPS


def run(path):
    doc = json.load(open(path))
    nodes = doc["nodes"]
    page_hits, sib_hits, escapes, clipped = [], [], [], []
    screens = 0

    for pid in doc["pages"]:
        page = nodes[str(pid)]
        tops = [nodes[str(c)] for c in page.get("children") or []]
        tops = [(n, box(n, 0.0, 0.0)) for n in tops if shown(n)]
        screens += len(tops)
        for i in range(len(tops)):
            for j in range(i + 1, len(tops)):
                if overlap(tops[i][1], tops[j][1]):
                    page_hits.append((page["name"], tops[i][0]["name"],
                                      tops[j][0]["name"]))
        for root, rbox in tops:
            stack = [(root, rbox[0], rbox[1])]
            while stack:
                n, ox, oy = stack.pop()
                b = box(n, ox, oy)
                kids = [(nodes[str(c)], box(nodes[str(c)], b[0], b[1]))
                        for c in n.get("children") or []
                        if shown(nodes[str(c)])]
                for i in range(len(kids)):
                    for j in range(i + 1, len(kids)):
                        if overlap(kids[i][1], kids[j][1]):
                            sib_hits.append((root["name"], n["name"],
                                             kids[i][0]["name"], kids[j][0]["name"]))
                for kn, kb in kids:
                    out_x = max(0.0, b[0] - kb[0], kb[2] - b[2])
                    out_y = max(0.0, b[1] - kb[1], kb[3] - b[3])
                    if out_x > EPS or out_y > EPS:
                        rec = (root["name"], n["name"], kn["name"],
                               round(out_x, 1), round(out_y, 1))
                        (clipped if n.get("clip") else escapes).append(rec)
                    stack.append((kn, b[0], b[1]))

    total = len(page_hits) + len(sib_hits) + len(escapes)
    for label, hits in (("page", page_hits), ("sibling", sib_hits), ("escape", escapes)):
        print(f"{label:8} {len(hits)}")
        for h in hits[:40]:
            print("        ", " | ".join(str(x) for x in h))
    print(f"clip     {len(clipped)} (a parent cuts the child off; the child is invisible)")
    if total:
        print(f"\nFAIL {total} painted overlaps")
        return 1
    print(f"\nPASS {screens} frames on {len(doc['pages'])} pages, no painted overlaps")
    return 0


if __name__ == "__main__":
    sys.exit(run(sys.argv[1]))
