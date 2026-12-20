# 26 Stock issue · MI-1201-2 — parity with `26 Stock issue · MI-1201-2` (frame 11158)

**Frames:** `26 Stock issue · MI-1201-2` (frame 11158; `designs/renders/26.png`)

**Project:** Chiga · **Slice:** W2-06 · **Scope:** design-slice plus the
material-issue document read, lot-cost inheritance and the issue identity
check. The W2-01 write route stays `POST /production/runs/:runNo/issues`; the
interactive screen and navigation links are the UI slice.

**Frame evidence:** per-frame `design.audit` + `design.assert --failOn high` on
id 8879 (page `06 Documents`); PNG `designs/renders/26.png` (2432 × 984,
scale 2) exported and inspected 2026-12-17.
**Source:** `designs/build.py` → `build.json` → `figcraft-cli run --out
designs/nsuosika.figcraft`.
**Worker evidence:** `GET /api/v1/tenants/:tenant/stock/material-issues[?run=]`
and `GET /api/v1/tenants/:tenant/stock/material-issues/:docNo`
(`Stock.MaterialIssues.Read`) in `src/Chiga.Worker/TenantDurableObject.cs` →
`src/Chiga.Core/StockStore.cs`; issue write in
`src/Chiga.Core/ProductionStore.cs`; smoke `node scripts/smoke-stock.mjs`;
tests `StockLedgerTests`.

## Frame own words

| Section | Frame's own words |
| --- | --- |
| Header | `Stock issue · MI-1201-2` · `R-0412 · machine M-02 · issued 14:05 by Yaw Mensah` · chip `Posted 14:05 · run open` |
| Banner | `Custody moved` `Yaw Mensah · depot device · 1300 to run cost` |
| Lines | `Issued to the run`; columns `Material`, `Lot`, `Issued kg`, `Consumed kg`, `Returned kg`, `WIP kg`, `Value GH¢`; rows `Film FL-2026-119 31.0 31.0 0.0 0.0 2,232.00`, `Salt SALT-2026-11 30.0 30.0 0.0 0.0 15.00`; foot `Issued 61.0 61.0 0.0 0.0 2,247.00` |
| Check | `Check · issued = consumed + returned + wip` |
| Money card | `Money · GH¢`: `Issued value 2,247.00`, `Consumed · run cost 2,247.00`, `Work in progress 0.00`, `Charged to R-0412 2,247.00`, `Back to the store 0.00` |
| Actions | `Open the run · R-0412` · `Open the stock position` |

## Verdict

| Section / field / action | Frame | Worker contract | Verdict |
| --- | --- | --- | --- |
| Issue header and lines | yes | `MaterialIssueResponse` returns `docNo`, `runNo`, `fromLocation`, `toLocation`, `businessDate`, `issuedBy`, `createdAt`, and ordered lines with `material`, `lot`, `unit`, `issuedQuantity`, `consumedQuantity`, `returnedQuantity`, derived `wipQuantity`, `unitCostMinor`, `valueMinor` | present |
| Totals and money card | yes | response totals sum issued, consumed, returned, WIP and value; line `unitCostMinor` is the receipt lot cost when a goods receipt names the lot, and `valueMinor = round(consumed × unitCostMinor)`; all five panel figures are derivable from lines | present (contract) |
| Lot cost inheritance | yes | `ProductionStore.RecordMaterialIssue` resolves the latest receipt cost for the material+lot, overrides any supplied cost, and checks on-hand availability before accepting the issue (`422 Material issue · insufficient stock`) | present |
| `Check · issued = consumed + returned + wip` | yes | `MaterialIssueResponse.checks[]` returns the exact label, total kg value and `Holds`; write validation refuses `consumed + returned > issued` and derives WIP | present |
| `Open the run · R-0412` / `Open the stock position` | yes | `GET /production/runs/:runNo` and `GET /stock/position` exist; links are UI slice | present (contract); UI deferred |
| Stock movement legs | no separate frame | each issue posts store outbound `-issued`, machine inbound `+issued`, then machine consumed `-consumed` and optional return legs; material day and position read only `depot`/`quarantine` store rows, so legs are never double-counted | present (backend) |
| Permissions, CSRF and refusals | no separate frame | reads require `Stock.MaterialIssues.Read`; writes require `Production.Runs.Write` + CSRF; anonymous `401 Session · signed out`; unknown issue `404 Stock issue · not found`; `422 Material issue · insufficient stock`, `issue identity invalid`, `unit cost required/invalid`, `lines required` | present |

- **Missing (recorded, owning slice):** interactive screen and navigation
  links (UI slice); explicit return-to-store valuation beyond line quantities
  and unit cost (returns are stored as quantities, the panel can derive the
  value from `unitCostMinor`).
- **Invented:** none. WIP is always derived, never typed; lot cost is only
  taken from a received lot, and legacy W2-01 issues for lots with no receipt
  keep their supplied cost so prior fixtures remain valid.

## Rework this forced

- `ProductionStore.RecordMaterialIssue` now accumulates requested quantity per
  material+lot within one document and compares against the store balance at
  `fromLocation`; two lines cannot overdraw the same lot.
- `StockStore.PostMaterialIssueMovements` writes both store and machine legs
  with running balances and append-only enforcement; `GetMaterialDay` and
  `GetPosition` read store rows only.
- Smoke proves a deliberately wrong supplied cost `1` is replaced by lot cost
  `7200`, value `223,200`, issue check holds `31.0 kg`, two store movements
  (`GR-0001` + `MI-1201-2`) with no machine legs, and a second `2 kg` issue is
  refused `422 Material issue · insufficient stock`.
