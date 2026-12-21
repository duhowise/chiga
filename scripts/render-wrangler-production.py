#!/usr/bin/env python3
"""Render the production Wrangler config with the Cloudflare KV namespace ids.

`src/Chiga.Worker/wrangler.production.jsonc` is the committed template; the
two KV namespace ids are account-specific (`__PASSPORTS_KV_ID__` and
`__OPS_KV_ID__`). This script substitutes them from the environment and writes
`src/Chiga.Worker/wrangler.production.rendered.jsonc` (gitignored), which is
what `preflight-deploy.py` and `wrangler deploy --config` consume.

Usage:
  PASSPORTS_KV_ID=<32-hex> OPS_KV_ID=<32-hex> \
      python3 scripts/render-wrangler-production.py
  python3 scripts/render-wrangler-production.py \
      --template src/Chiga.Worker/wrangler.production.jsonc \
      --out src/Chiga.Worker/wrangler.production.rendered.jsonc \
      --strip-build

`--strip-build` drops the `// <render:strip>` … `// </render:strip>` block
(the `build.command` that recompiles the Worker): the GitHub workflows build
the bundle (CI) or download the tested CI bundle (Deploy) before
`wrangler deploy`, so Wrangler must not rebuild it. Without the flag the
rendered config keeps the command for a local operator deploy.

Exit 0 only when both ids are 32 lowercase hex characters and no placeholder
token remains. It never prints the ids.
"""

from __future__ import annotations

import argparse
import os
import re
import sys
from pathlib import Path

ROOT = Path(__file__).resolve().parent.parent
TEMPLATE = ROOT / "src" / "Chiga.Worker" / "wrangler.production.jsonc"
OUTPUT = ROOT / "src" / "Chiga.Worker" / "wrangler.production.rendered.jsonc"
TOKENS = (
    ("__PASSPORTS_KV_ID__", "PASSPORTS_KV_ID"),
    ("__OPS_KV_ID__", "OPS_KV_ID"),
)
KV_ID = re.compile(r"^[0-9a-f]{32}$")
TOKEN = re.compile(r"__[A-Z0-9_]+__")
STRIP_START = "// <render:strip>"
STRIP_END = "// </render:strip>"


def strip_marked_block(text: str) -> str:
    """Remove the lines between the <render:strip> markers, inclusive."""
    kept: list[str] = []
    skipping = False
    for line in text.splitlines(keepends=True):
        if STRIP_START in line:
            skipping = True
            continue
        if STRIP_END in line:
            skipping = False
            continue
        if not skipping:
            kept.append(line)
    return "".join(kept)


def main() -> int:
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--template", default=str(TEMPLATE))
    parser.add_argument("--out", default=str(OUTPUT))
    parser.add_argument("--strip-build", action="store_true",
                        help="drop the <render:strip> block (the Worker bundle "
                             "is already built; Wrangler must not rebuild it)")
    args = parser.parse_args()

    template = Path(args.template)
    out = Path(args.out)
    if not template.exists():
        print(f"BLOCKER: template not found: {template}", file=sys.stderr)
        return 1
    text = template.read_text(encoding="utf-8")
    blockers: list[str] = []
    for token, env_name in TOKENS:
        value = os.environ.get(env_name, "").strip()
        if not KV_ID.match(value):
            blockers.append(
                f"{env_name} is missing or not 32 lowercase hex characters — "
                "create the namespace with `npx wrangler kv namespace create "
                "<BINDING>` (or let scripts/ensure-cloudflare-resources.py "
                "create it and export PASSPORTS_KV_ID / OPS_KV_ID)")
            continue
        text = text.replace(token, value)
    if blockers:
        for blocker in blockers:
            print(f"BLOCKER: {blocker}", file=sys.stderr)
        return 1
    leftover = sorted(set(TOKEN.findall(text)))
    if leftover:
        print("BLOCKER: unresolved tokens: " + ", ".join(leftover), file=sys.stderr)
        return 1
    if args.strip_build:
        text = strip_marked_block(text)
    out.write_text(text, encoding="utf-8")
    print(f"rendered {out}" + (" (build block stripped)" if args.strip_build else ""))
    return 0


if __name__ == "__main__":
    raise SystemExit(main())
