#!/usr/bin/env python3
"""Pre-deploy preflight for the Chiga production Worker.

Checks the things a local test run cannot see:

  config    — the production wrangler config must carry real Cloudflare ids
              (KV ids are 32 hex chars, not the local names) and must not
              enable the local fixture routes;
  bindings  — the Durable Object, R2 bucket, queue, KV namespaces and cron
              are present in the config;
  assets    — the static assets block keeps the shell on Cloudflare's asset
              store: not_found_handling is "single-page-application" (every
              client route answers index.html without invoking the Worker),
              run_worker_first is the ShellPolicy bypass patterns only (never
              true — that invokes the Worker for every static request and
              makes the shell billable), the asset directory's _headers mirrors
              ShellPolicy and _redirects keeps /index.html a direct 200
              (scripts/shell_policy.py, CHIGA-D-157/159);
  artifacts — the Worker bundle exists and its uncompressed size is checked
              against the configured Cloudflare Worker limit (64 MiB
              uncompressed on Workers Free and Paid; there is no compressed
              limit — Cloudflare Workers limits, 2026-12-17). The size is
              `Chiga.Worker.wasm` alone (a lower bound on the upload);
              `npx wrangler deploy --dry-run --outdir dist` shows the exact
              `Total Upload` Wrangler would send. The gzip size is reported
              for information only.

Usage:
  python3 scripts/preflight-deploy.py \
      [--config src/Chiga.Worker/wrangler.jsonc] [--limit-mb 64]

The default --limit-mb 64 is Cloudflare's Worker size limit (uncompressed),
the same on Workers Free and Workers Paid.

Exit 0 only when every blocker is clear. It never talks to Cloudflare and
never prints a secret.
"""

from __future__ import annotations

import argparse
import gzip
import json
import re
import sys
from pathlib import Path

sys.path.insert(0, str(Path(__file__).resolve().parent))
import shell_policy  # noqa: E402  (scripts/ is the sibling module directory)

ROOT = Path(__file__).resolve().parent.parent
DEFAULT_CONFIG = ROOT / "src" / "Chiga.Worker" / "wrangler.jsonc"
WASM = ROOT / "src" / "Chiga.Worker" / "build" / "worker" / "Chiga.Worker.wasm"
SOURCE_DIRS = (ROOT / "src" / "Chiga.Core", ROOT / "src" / "Chiga.Worker")
KV_ID = re.compile(r"^[0-9a-f]{32}$")


def strip_jsonc(text: str) -> str:
    """Remove // line comments and trailing commas outside strings."""
    out = []
    i = 0
    in_string = False
    while i < len(text):
        ch = text[i]
        if in_string:
            out.append(ch)
            if ch == "\\" and i + 1 < len(text):
                out.append(text[i + 1])
                i += 2
                continue
            if ch == '"':
                in_string = False
            i += 1
            continue
        if ch == '"':
            in_string = True
            out.append(ch)
            i += 1
            continue
        if ch == "/" and i + 1 < len(text) and text[i + 1] == "/":
            while i < len(text) and text[i] != "\n":
                i += 1
            continue
        out.append(ch)
        i += 1
    cleaned = "".join(out)
    return re.sub(r",(\s*[}\]])", r"\1", cleaned)


def main() -> int:
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--config", default=str(DEFAULT_CONFIG))
    parser.add_argument("--limit-mb", type=float, default=64.0,
                        help="uncompressed Worker bundle limit in MiB "
                             "(default 64 = Cloudflare Workers Free and Paid)")
    args = parser.parse_args()

    config_path = Path(args.config)
    if not config_path.is_absolute():
        config_path = ROOT / config_path
    blockers: list[str] = []
    notes: list[str] = []

    if not config_path.exists():
        print(f"BLOCKER: config not found: {config_path}")
        return 1
    try:
        config = json.loads(strip_jsonc(config_path.read_text()))
    except json.JSONDecodeError as error:
        print(f"BLOCKER: config is not valid JSONC: {error}")
        return 1

    # --- config -----------------------------------------------------------
    namespaces = config.get("kv_namespaces") or []
    for ns in namespaces:
        ns_id = str(ns.get("id", ""))
        if not KV_ID.match(ns_id):
            blockers.append(
                f"KV namespace {ns.get('binding', '?')} id '{ns_id}' is a "
                "placeholder — create it with `npx wrangler kv namespace "
                "create <BINDING>` and paste the 32-hex id into the "
                "production config")

    variables = config.get("vars") or {}
    if str(variables.get("CHIGA_FIXTURE_LOAD", "")).lower() == "true":
        blockers.append(
            "vars.CHIGA_FIXTURE_LOAD is true — remove the local vars block "
            "from the production config and deploy with "
            "`--var CHIGA_FIXTURE_LOAD:false`")

    do_bindings = config.get("durable_objects", {}).get("bindings") or []
    if not any(b.get("name") == "TENANTS" for b in do_bindings):
        blockers.append("durable_objects.bindings is missing TENANTS")
    if not any(b.get("name") == "PLATFORM" for b in do_bindings):
        blockers.append("durable_objects.bindings is missing PLATFORM")
    migrations = config.get("migrations") or []
    if not any("TenantDurableObject" in (m.get("new_sqlite_classes") or [])
               for m in migrations):
        blockers.append("durable_objects migrations lack new_sqlite_classes "
                        "TenantDurableObject")
    if not (config.get("r2_buckets") or []):
        blockers.append("r2_buckets is missing the BACKUPS bucket")
    if not (config.get("queues") or {}).get("consumers"):
        blockers.append("queues.consumers is missing the EVENTS consumer")
    if not (config.get("triggers") or {}).get("crons"):
        blockers.append("triggers.crons is missing the daily cron")

    assets = config.get("assets")
    if not isinstance(assets, dict) or not assets.get("directory"):
        blockers.append(
            "assets is missing directory/binding — the static shell cannot "
            "deploy")
    else:
        blockers.extend(shell_policy.assets_blockers(config))
        assets_dir = (config_path.parent / str(assets["directory"])).resolve()
        blockers.extend(shell_policy.headers_blockers(assets_dir))
        blockers.extend(shell_policy.redirects_blockers(assets_dir))
        notes.append(
            "static shell is served by the asset store with SPA fallback: "
            "run_worker_first is the ShellPolicy bypass prefixes only, "
            "public/_headers mirrors ShellPolicy, public/_redirects keeps "
            "/index.html a direct 200 (CHIGA-D-157/159)")

    # --- artifacts --------------------------------------------------------
    raw = 0
    gz = 0
    if not WASM.exists():
        blockers.append(
            "worker bundle missing — run `dotnet build "
            "src/Chiga.Worker/Chiga.Worker.csproj -c Release` first")
    else:
        data = WASM.read_bytes()
        raw = len(data)
        gz = len(gzip.compress(data, compresslevel=9, mtime=0))
        limit = int(args.limit_mb * 1024 * 1024)
        newest = None
        for folder in SOURCE_DIRS:
            for path in folder.rglob("*"):
                if path.suffix not in (".cs", ".csproj"):
                    continue
                if any(part in ("bin", "obj", "build") for part in path.parts):
                    continue
                stamp = path.stat().st_mtime
                if newest is None or stamp > newest[0]:
                    newest = (stamp, path)
        if newest is not None and newest[0] > WASM.stat().st_mtime:
            blockers.append(
                f"worker.wasm is stale — {newest[1].relative_to(ROOT)} is newer; "
                "run `dotnet build src/Chiga.Worker/Chiga.Worker.csproj -c "
                "Release`")
        notes.append(
            f"wasm raw {raw / 1_048_576:.1f} MiB · gzip {gz / 1_048_576:.2f} "
            f"MiB (limit checked: {args.limit_mb:g} MiB uncompressed; wasm "
            "file only — run `npx wrangler deploy --dry-run --outdir dist` "
            "for the exact `Total Upload`; Workers Free and Paid share the "
            "64 MiB uncompressed limit and have no compressed limit)")
        if raw > limit:
            blockers.append(
                f"worker.wasm raw {raw / 1_048_576:.1f} MiB exceeds the "
                f"--limit-mb {args.limit_mb:g} check — confirm the current "
                "Cloudflare Workers script limit before deploying")

    for note in notes:
        print(f"NOTE: {note}")
    for blocker in blockers:
        print(f"BLOCKER: {blocker}")
    if blockers:
        print(f"PREFLIGHT FAIL — {len(blockers)} blocker(s) in {config_path}")
        return 1
    print(f"PREFLIGHT PASS — {config_path}")
    print("inspect: npx wrangler deploy --config "
          f"{Path(args.config).name} --dry-run --outdir dist")
    print("deploy: npx wrangler deploy --config "
          f"{Path(args.config).name} --var CHIGA_FIXTURE_LOAD:false")
    return 0


if __name__ == "__main__":
    sys.exit(main())
