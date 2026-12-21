#!/usr/bin/env python3
"""Ensure the Cloudflare resources the Chiga Worker binds exist (CHIGA-D-111).

Create-if-missing for the account-scoped resources the production config
declares:

  - KV namespaces  chiga-passports (binding PASSPORTS), chiga-ops (binding OPS)
  - R2 bucket      chiga-backups   (binding BACKUPS)
  - Queue          chiga-events    (binding EVENTS)

It talks to the Cloudflare REST API with CLOUDFLARE_API_TOKEN and
CLOUDFLARE_ACCOUNT_ID (the same credentials `wrangler deploy` uses) and is
idempotent: existing resources are found by title/name and reused, missing ones
are created. The KV namespace ids are then exported for
`scripts/render-wrangler-production.py`:

  - when GITHUB_ENV is set (GitHub Actions), PASSPORTS_KV_ID=<id> and
    OPS_KV_ID=<id> are appended to that file so the following steps inherit
    them;
  - on a workstation the ids are printed as `PASSPORTS_KV_ID=<id>` /
    `OPS_KV_ID=<id>` lines (`--export` prints `export ...` lines for a shell).

Usage:
  CLOUDFLARE_API_TOKEN=... CLOUDFLARE_ACCOUNT_ID=... \
      python3 scripts/ensure-cloudflare-resources.py
  eval "$(python3 scripts/ensure-cloudflare-resources.py --export)"
"""

from __future__ import annotations

import argparse
import json
import os
import sys
import urllib.error
import urllib.request

DEFAULT_BASE = "https://api.cloudflare.com/client/v4"
KV_NAMESPACES = (
    ("PASSPORTS", "chiga-passports"),
    ("OPS", "chiga-ops"),
)
R2_BUCKETS = ("chiga-backups",)
QUEUES = ("chiga-events",)


class CloudflareError(RuntimeError):
    """A Cloudflare API call returned success=false or a transport error."""


def _failures(payload: object) -> str:
    if not isinstance(payload, dict):
        return str(payload)[:200]
    errors = payload.get("errors") or []
    parts = []
    for error in errors:
        if isinstance(error, dict):
            parts.append(f"{error.get('code', '?')}: {error.get('message', '')}")
        else:
            parts.append(str(error))
    return "; ".join(parts) or "unknown error"


def request(base: str, token: str, account: str, method: str, path: str,
            body: dict | None = None) -> dict:
    url = f"{base}/accounts/{account}{path}"
    headers = {
        "Authorization": f"Bearer {token}",
        "User-Agent": "chiga-ensure-cloudflare-resources",
    }
    data = None
    if body is not None:
        data = json.dumps(body).encode("utf-8")
        headers["Content-Type"] = "application/json"
    req = urllib.request.Request(url, data=data, headers=headers, method=method)
    try:
        with urllib.request.urlopen(req, timeout=30) as response:
            payload = json.loads(response.read().decode("utf-8"))
    except urllib.error.HTTPError as error:
        raw = error.read().decode("utf-8", "replace")
        try:
            payload = json.loads(raw)
        except json.JSONDecodeError:
            raise CloudflareError(
                f"{method} {path} -> HTTP {error.code}: {raw[:200]}") from None
        if isinstance(payload, dict) and payload.get("success"):
            return payload
        raise CloudflareError(
            f"{method} {path} -> HTTP {error.code}: {_failures(payload)}") from None
    except urllib.error.URLError as error:
        raise CloudflareError(f"{method} {path} -> {error.reason}") from None
    if not isinstance(payload, dict) or not payload.get("success"):
        raise CloudflareError(f"{method} {path} -> {_failures(payload)}")
    return payload


def list_kv_namespaces(base: str, token: str, account: str) -> list[dict]:
    items: list[dict] = []
    page = 1
    while True:
        payload = request(base, token, account, "GET",
                          f"/storage/kv/namespaces?per_page=100&page={page}")
        result = payload.get("result") or []
        items.extend(item for item in result if isinstance(item, dict))
        info = payload.get("result_info") or {}
        total_pages = int(info.get("total_pages") or 1)
        if page >= total_pages:
            return items
        page += 1


def ensure_kv_namespace(base: str, token: str, account: str,
                        title: str) -> tuple[str, str]:
    """Return (state, id) where state is "created" or "exists"."""
    def find() -> str | None:
        for namespace in list_kv_namespaces(base, token, account):
            if str(namespace.get("title", "")).lower() == title.lower():
                return str(namespace.get("id", "")) or None
        return None

    existing = find()
    if existing:
        return "exists", existing
    try:
        payload = request(base, token, account, "POST", "/storage/kv/namespaces",
                          {"title": title})
        created = (payload.get("result") or {}).get("id")
        if not created:
            raise CloudflareError(f"POST /storage/kv/namespaces -> no id for {title!r}")
        return "created", str(created)
    except CloudflareError:
        # A concurrent run may have created it between the list and the POST.
        again = find()
        if again:
            return "exists", again
        raise


def list_r2_bucket_names(base: str, token: str, account: str) -> list[str]:
    payload = request(base, token, account, "GET", "/r2/buckets")
    result = payload.get("result") or {}
    buckets = result.get("buckets") if isinstance(result, dict) else result
    return [str(item.get("name", "")) for item in (buckets or [])
            if isinstance(item, dict)]


def ensure_r2_bucket(base: str, token: str, account: str, name: str) -> str:
    if name in list_r2_bucket_names(base, token, account):
        return "exists"
    try:
        request(base, token, account, "POST", "/r2/buckets", {"name": name})
        return "created"
    except CloudflareError:
        if name in list_r2_bucket_names(base, token, account):
            return "exists"
        raise


def list_queue_names(base: str, token: str, account: str) -> list[str]:
    payload = request(base, token, account, "GET", "/queues")
    return [str(item.get("queue_name", "")) for item in (payload.get("result") or [])
            if isinstance(item, dict)]


def ensure_queue(base: str, token: str, account: str, name: str) -> str:
    if name in list_queue_names(base, token, account):
        return "exists"
    try:
        request(base, token, account, "POST", "/queues", {"queue_name": name})
        return "created"
    except CloudflareError:
        if name in list_queue_names(base, token, account):
            return "exists"
        raise


def main() -> int:
    parser = argparse.ArgumentParser(
        description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    parser.add_argument("--export", action="store_true",
                        help="print `export PASSPORTS_KV_ID=...` lines for a shell")
    args = parser.parse_args()

    token = os.environ.get("CLOUDFLARE_API_TOKEN", "").strip()
    account = os.environ.get("CLOUDFLARE_ACCOUNT_ID", "").strip()
    if not token or not account:
        print("BLOCKER: CLOUDFLARE_API_TOKEN and CLOUDFLARE_ACCOUNT_ID must be set",
              file=sys.stderr)
        return 1
    base = os.environ.get("CLOUDFLARE_API_BASE", DEFAULT_BASE).rstrip("/")

    try:
        kv_ids: dict[str, str] = {}
        for binding, title in KV_NAMESPACES:
            state, namespace_id = ensure_kv_namespace(base, token, account, title)
            kv_ids[binding] = namespace_id
            print(f"KV namespace {binding} ({title}) -> {state} id {namespace_id}")
        for bucket in R2_BUCKETS:
            print(f"R2 bucket {bucket} -> {ensure_r2_bucket(base, token, account, bucket)}")
        for queue in QUEUES:
            print(f"queue {queue} -> {ensure_queue(base, token, account, queue)}")
    except CloudflareError as error:
        print(f"BLOCKER: {error}", file=sys.stderr)
        return 1

    exports = [f"PASSPORTS_KV_ID={kv_ids['PASSPORTS']}", f"OPS_KV_ID={kv_ids['OPS']}"]
    github_env = os.environ.get("GITHUB_ENV")
    if github_env:
        with open(github_env, "a", encoding="utf-8") as handle:
            handle.write("\n".join(exports) + "\n")
        print(f"exported PASSPORTS_KV_ID and OPS_KV_ID to GITHUB_ENV ({github_env})")
    if args.export:
        for line in exports:
            print(f"export {line}")
    else:
        for line in exports:
            print(line)
    return 0


if __name__ == "__main__":
    raise SystemExit(main())
