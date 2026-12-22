#!/usr/bin/env python3
"""The acceptance gate: do this day's books actually balance?

Two modes, because they answer two different questions.

    python3 scripts/assert-day.py 2026-12-01              # identities only
    python3 scripts/assert-day.py --acceptance            # against Ashaiman Tuesday

**Checks** (any day): both day-close checks balance, the debtors total
ties to the in-debt position, cost per good bag has its denominator, and the
dispatch summary's stops and bags reconcile per vehicle. Empty sets say `n/a`,
never a silent pass.

**Acceptance** (the fixture day): every figure in
`docs/product/fixtures/ashaiman-tuesday.json` -> `expected` is compared to what
the tenant Durable Object reports for that business date. In acceptance mode
the run must produce 35 evaluable checks with none failed and none skipped.

Neither mode invents a figure: every number printed is read back from the
tenant's own API, and a check that cannot be evaluated says so.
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
PASS, FAIL, SKIP = "PASS", "FAIL", "n/a "

BASE = "http://127.0.0.1:8787"
TENANT = "ashaiman"


def call(path: str):
    url = f"{BASE}/api/v1/tenants/{urllib.parse.quote(TENANT, safe='')}{path}"
    request = urllib.request.Request(url, headers={"accept": "application/json"})
    try:
        with urllib.request.urlopen(request, timeout=30) as response:
            status = response.status
            body = response.read().decode("utf-8")
    except urllib.error.HTTPError as error:
        status = error.code
        body = error.read().decode("utf-8", errors="replace")
    except urllib.error.URLError as error:
        raise SystemExit(f"assert-day: could not reach {url}: {error.reason}")
    try:
        payload = json.loads(body or "{}")
    except json.JSONDecodeError:
        payload = {"raw": body[:300]}
    return status, payload


def readable(status: int, payload) -> bool:
    return status == 200 and isinstance(payload, dict)


def failure_word(status: int, payload) -> str:
    if isinstance(payload, dict):
        return payload.get("error") or payload.get("title") or f"status {status}"
    return f"status {status}"


class Gate:
    """A list of checks, so the run ends with one verdict."""

    def __init__(self):
        self.results = []
        self.checked = 0
        self.failed = 0
        self.skipped = 0

    def check(self, label, actual, expected_value=None, holds=None):
        if holds is None:
            holds = actual == expected_value
        state = PASS if holds else FAIL
        shown = f"{actual}"
        if expected_value is not None:
            shown += f"  (expected {expected_value})"
        self.results.append((state, label, shown))
        return holds

    def skipped(self, label, why):
        self.results.append((SKIP, label, why))

    def report(self):
        width = max((len(label) for _, label, _ in self.results), default=20)
        for state, label, shown in self.results:
            print(f"  [{state}] {label:<{width}} {shown}")
        self.failed = sum(1 for state, _, _ in self.results if state == FAIL)
        self.checked = sum(1 for state, _, _ in self.results if state != SKIP)
        self.skipped = len(self.results) - self.checked
        print(f"\n{self.checked} checked · {self.failed} failed · "
              f"{self.skipped} not evaluable")
        return self.failed == 0


def assert_identities(gate: Gate, business_date: str):
    status, close = call(f"/close/day-close/{urllib.parse.quote(business_date, safe='')}")
    if not readable(status, close) or "bags" not in close:
        gate.check(f"day close {business_date} is readable",
                   failure_word(status, close), None, False)
        return

    bags = close.get("bags") or {}
    money = close.get("money") or {}
    positions = close.get("positions") or {}

    gate.check("Bags check · bags left", bags.get("leftMinorOrQty"),
               bags.get("rightMinorOrQty"), bags.get("balanced") is True)
    gate.check("Bags check · difference", bags.get("differenceMinorOrQty"), 0)
    terms = bags.get("terms") or []
    gate.check("Bags check · terms", len(terms), None, bool(terms))

    gate.check("Money check · value left", money.get("leftMinorOrQty"),
               money.get("rightMinorOrQty"), money.get("balanced") is True)
    gate.check("Money check · difference", money.get("differenceMinorOrQty"), 0)
    # The money card reads as a sum: a short adds, an over subtracts, and the
    # amounts stay positive (no `− −85.00`, no subtracting an absolute value).
    variance = next((t for t in money.get("terms", [])
                     if str(t.get("name", "")).startswith("Variance")), None)
    if variance is None:
        gate.skipped("Money check · variance direction", "not reported on this day")
    else:
        name = str(variance.get("name", ""))
        direction = ("short" if name.endswith("· short")
                     else "over" if name.endswith("· over")
                     else "none" if name == "Variance" else "unknown")
        amount = variance.get("value", 0)
        holds = (direction != "unknown"
                 and variance.get("operator") == ("−" if direction == "over" else "+")
                 and (amount > 0 if direction in ("short", "over") else amount == 0))
        gate.check("Money check · variance direction", amount, None, holds)

    gate.check("in stock is a figure", positions.get("inStockMinor"), None,
               positions.get("inStockMinor") is not None)
    gate.check("in cash is not negative", positions.get("inCashMinor"), "0 or more",
               (positions.get("inCashMinor") or 0) >= 0)
    gate.check("in debt", positions.get("inDebtMinor"), None,
               positions.get("inDebtMinor") is not None)

    debtors_total = close.get("debtorsRowsTotalMinor")
    gate.check("debtors list ties to in debt", debtors_total,
               positions.get("inDebtMinor"),
               debtors_total == positions.get("inDebtMinor"))
    gate.check("closing depot bags are a figure", close.get("closingDepotBags"), None,
               close.get("closingDepotBags") is not None)


def assert_dispatch(gate: Gate, business_date: str):
    status, summary = call(
        f"/dispatch/summary?date={urllib.parse.quote(business_date, safe='')}")
    if not readable(status, summary) or "trips" not in summary:
        gate.skipped("dispatch summary", failure_word(status, summary))
        return

    stopped = summary.get("stopsPlanned", 0)
    served = summary.get("stopsServed", 0)
    skipped = summary.get("stopsSkipped", 0)

    if stopped == 0:
        gate.skipped("dispatch · served + skipped = stops",
                     "no stops planned on this day")
    else:
        gate.check("dispatch · served + skipped = stops", served + skipped, stopped,
                   served + skipped == stopped)

    if stopped == 0 and summary.get("trips", 0) == 0:
        for label in ("dispatch · trips", "dispatch · vehicles",
                      "dispatch · bags loaded ≥ delivered"):
            gate.skipped(label, "no dispatch on this day")
        return

    gate.check("dispatch · trips", summary.get("trips"), None,
               summary.get("trips", 0) > 0)
    gate.check("dispatch · vehicles", summary.get("vehiclesActive"), None,
               summary.get("vehiclesActive", 0) > 0)
    gate.check("dispatch · bags loaded ≥ delivered", summary.get("bagsLoaded"),
               summary.get("bagsDelivered"),
               summary.get("bagsLoaded", 0) >= summary.get("bagsDelivered", 0))

    for row in summary.get("rows", []):
        row_stops = row.get("stopsPlanned", 0)
        row_served = row.get("stopsServed", 0)
        row_skipped = row.get("stopsSkipped", 0)
        gate.check(
            f"dispatch · {row.get('tripNo', '?')} stops reconcile",
            f"{row_served} + {row_skipped}",
            row_stops,
            row_served + row_skipped == row_stops,
        )


def assert_cost(gate: Gate, business_date: str):
    status, runs = call("/production/runs")
    if not readable(status, runs):
        gate.skipped("cost per good bag", failure_word(status, runs))
        return
    items = runs if isinstance(runs, list) else runs.get("items", [])

    # A zero cost per good bag is the trap an uncosted run prints; it is checked
    # on every run, not only this day's, because the defect is not date-bound.
    for run in items:
        if run.get("costPerGoodBagMinor") == 0:
            gate.check(f"run {run.get('runNo')} · cost is withheld, not zero",
                       0, "withheld (null) or positive", False)

    todays = [run for run in items if run.get("businessDate") == business_date]
    if not todays:
        gate.skipped("cost per good bag", f"no run dated {business_date}")
        return

    for run in todays:
        cost = run.get("costPerGoodBagMinor")
        good = run.get("goodBags")
        total = run.get("totalCostMinor")
        if cost is None:
            gate.check(f"run {run.get('runNo')} · cost per good bag", "withheld",
                       None, False)
            continue
        gate.check(
            f"run {run.get('runNo')} · cost per good bag has its denominator",
            cost,
            None,
            good not in (None, 0) and total not in (None, 0),
        )


def assert_acceptance(gate: Gate, fixture):
    expected = fixture["expected"]
    business_date = fixture["businessDate"]

    status, close = call(f"/close/day-close/{urllib.parse.quote(business_date, safe='')}")
    if not readable(status, close) or "bags" not in close:
        gate.check(f"acceptance day {business_date} exists",
                   failure_word(status, close), None, False)
        return

    bags = close.get("bags") or {}
    money = close.get("money") or {}
    positions = close.get("positions") or {}

    gate.check("A · produced", close.get("producedBags"),
               expected["identityA"]["produced"])
    gate.check("A · bags difference", bags.get("differenceMinorOrQty"),
               expected["identityA"]["difference"])
    gate.check("Money check · value loaded", money.get("leftMinorOrQty"),
               expected["identityB"]["valueLoadedMinor"])
    gate.check("Money check · value difference", money.get("differenceMinorOrQty"),
               expected["identityB"]["difference"])
    gate.check("in stock", positions.get("inStockMinor"),
               expected["moneyPositions"]["inStockMinor"])
    gate.check("in cash", positions.get("inCashMinor"),
               expected["moneyPositions"]["inCashMinor"])
    gate.check("in debt", positions.get("inDebtMinor"),
               expected["moneyPositions"]["inDebtMinor"])
    gate.check("debtors total", close.get("debtorsRowsTotalMinor"),
               expected["debtorsTotalMinor"])
    gate.check("closing depot bags", close.get("closingDepotBags"),
               expected["closingDepotStock"]["closing"])

    status, summary = call(
        f"/dispatch/summary?date={urllib.parse.quote(business_date, safe='')}")
    if not readable(status, summary):
        summary = {}
    dispatch = expected["dispatch"]
    gate.check("dispatch · trips", summary.get("trips"), dispatch["trips"])
    gate.check("dispatch · vehicles", summary.get("vehiclesActive"), dispatch["vehicles"])
    gate.check("dispatch · stops planned", summary.get("stopsPlanned"),
               dispatch["stopsPlanned"])
    gate.check("dispatch · stops served", summary.get("stopsServed"),
               dispatch["stopsServed"])
    gate.check("dispatch · stops skipped", summary.get("stopsSkipped"),
               dispatch["stopsSkipped"])
    gate.check("dispatch · bags loaded", summary.get("bagsLoaded"),
               dispatch["bagsLoaded"])
    gate.check("dispatch · bags delivered", summary.get("bagsDelivered"),
               dispatch["bagsDelivered"])


def main() -> int:
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--acceptance", action="store_true",
                        help="compare every figure to the Ashaiman fixture")
    parser.add_argument("--base-url",
                        default=os.environ.get("CHIGA_BASE_URL", "http://127.0.0.1:8787"))
    parser.add_argument("--tenant", default=os.environ.get("CHIGA_TENANT", "ashaiman"))
    parser.add_argument("--fixture", default=str(DEFAULT_FIXTURE))
    parser.add_argument("date", nargs="?")
    args = parser.parse_args()

    global BASE, TENANT
    BASE = args.base_url.rstrip("/")
    TENANT = args.tenant

    fixture = json.loads(Path(args.fixture).read_text(encoding="utf-8"))
    business_date = args.date or fixture["businessDate"]

    print(f"Ashaiman Tuesday gate · {business_date}"
          + (" · acceptance" if args.acceptance else " · identities"))

    gate = Gate()
    assert_identities(gate, business_date)
    assert_dispatch(gate, business_date)
    assert_cost(gate, business_date)
    if args.acceptance:
        assert_acceptance(gate, fixture)

    print()
    holds = gate.report()
    if not args.acceptance:
        print("\nIdentities only. `--acceptance` compares every figure to the "
              "fixture, which needs the acceptance day loaded.")
    if args.acceptance and (gate.checked != 35 or gate.failed != 0 or gate.skipped != 0):
        print(f"acceptance requires 35 evaluable checks · got {gate.checked} checked · "
              f"{gate.failed} failed · {gate.skipped} not evaluable")
        return 1
    return 0 if holds else 1


if __name__ == "__main__":
    raise SystemExit(main())
