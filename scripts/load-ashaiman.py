#!/usr/bin/env python3
"""Loads Ashaiman Tuesday into a tenant Durable Object from its fixture.

The script sends the canonical fixture document unchanged to the tenant's
fixture endpoint. The tenant DO validates both day identities, the debtors tie,
the cost denominators and the dispatch partitions before it stores a single
row; a refusal is printed with its state word and exits 1.

    python3 scripts/load-ashaiman.py --base-url http://127.0.0.1:8799 --tenant ashaiman
"""
from __future__ import annotations

import argparse
import json
import os
import sys
import urllib.error
import urllib.parse
import urllib.request
from pathlib import Path

ROOT = Path(__file__).resolve().parent.parent
DEFAULT_FIXTURE = ROOT / "docs" / "product" / "fixtures" / "ashaiman-tuesday.json"


def main() -> int:
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument(
        "--base-url",
        default=os.environ.get("CHIGA_BASE_URL", "http://127.0.0.1:8787"),
        help="Worker origin (default: CHIGA_BASE_URL or http://127.0.0.1:8787)",
    )
    parser.add_argument(
        "--tenant",
        default=os.environ.get("CHIGA_TENANT", "ashaiman"),
        help="Tenant id whose Durable Object receives the fixture",
    )
    parser.add_argument(
        "--fixture",
        default=str(DEFAULT_FIXTURE),
        help="Canonical Ashaiman Tuesday fixture JSON",
    )
    args = parser.parse_args()

    fixture_path = Path(args.fixture)
    if not fixture_path.is_file():
        print(f"load-ashaiman: fixture not found: {fixture_path}", file=sys.stderr)
        return 1
    try:
        json.loads(fixture_path.read_text(encoding="utf-8"))
    except json.JSONDecodeError as error:
        print(f"load-ashaiman: fixture is not readable JSON: {error}", file=sys.stderr)
        return 1

    base = args.base_url.rstrip("/")
    tenant = urllib.parse.quote(args.tenant, safe="")
    url = f"{base}/api/v1/tenants/{tenant}/fixture/load"
    request = urllib.request.Request(
        url,
        data=fixture_path.read_bytes(),
        method="POST",
        headers={"accept": "application/json", "content-type": "application/json"},
    )
    try:
        with urllib.request.urlopen(request, timeout=60) as response:
            status = response.status
            body = response.read().decode("utf-8")
    except urllib.error.HTTPError as error:
        status = error.code
        body = error.read().decode("utf-8", errors="replace")
    except urllib.error.URLError as error:
        print(f"load-ashaiman: could not reach {url}: {error.reason}", file=sys.stderr)
        return 1

    try:
        result = json.loads(body) if body else {}
    except json.JSONDecodeError:
        result = {"error": body[:300]}

    if status not in (200, 201):
        detail = result.get("error") if isinstance(result, dict) else None
        print(f"load-ashaiman: refused · {status} · {detail or 'Fixture · unreadable'}",
              file=sys.stderr)
        return 1
    if not result.get("bagsBalanced") or not result.get("moneyBalanced"):
        print("load-ashaiman: fixture did not report both identities balanced", file=sys.stderr)
        return 1

    print(
        f"Ashaiman Tuesday · {result.get('businessDate')} · loaded into {args.tenant}"
        f" · {result.get('trips')} trips · {result.get('runs')} runs"
        f" · {result.get('debtors')} debtors · bags balanced · money balanced"
    )
    return 0


if __name__ == "__main__":
    raise SystemExit(main())
