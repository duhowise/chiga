#!/usr/bin/env python3
"""Measure each screen and write the heights the next build pins.

A screen's height is the deepest point any descendant paints, not the box it
declares: a hug frame reports its content, but a child that overruns it would be
painted over the frame below. Both numbers are printed so a disagreement is
visible before it becomes a stack of overlapping screens.
"""
import json
import math
import sys

doc = json.load(open(sys.argv[1]))
N = doc["nodes"]

heights = {}
for page_id in doc["pages"]:
    page = N[str(page_id)]
    for root_id in page.get("children") or []:
        root = N[str(root_id)]
        rt = root.get("transform") or [1, 0, 0, 1, 0, 0]
        deepest = 0.0
        seen = 0
        # measure against the screen's own top, not the page origin
        stack = [(root, -rt[5])]
        while stack:
            n, oy = stack.pop()
            if n.get("visible", True) is False:
                continue
            t = n.get("transform") or [1, 0, 0, 1, 0, 0]
            y = oy + t[5]
            deepest = max(deepest, y + (n.get("height") or 0))
            seen += 1
            for c in n.get("children") or []:
                stack.append((N[str(c)], y))
        h = root["height"]
        flag = "" if abs(deepest - h) < 0.5 else f"  CONTENT {deepest:.0f}"
        print(f"{root['name'][:32]:34} declared {h:5.0f} · content {deepest:5.0f}"
              f" · {seen:4d} nodes{flag}")
        # up to the next 4px grid step: a pinned frame is never shorter than
        # what it paints, so it can never clip or overhang
        heights[root["name"]] = int(math.ceil(max(h, deepest) / 4.0) * 4)

json.dump(heights, open("heights.json", "w"), indent=1, sort_keys=True)
print(f"\n{len(heights)} screens measured")
