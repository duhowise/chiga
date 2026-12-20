# 00 Map — parity with `00 Roles and navigation` (frame 2)

**Frames:** `00 Roles and navigation` (frame 2; `designs/renders/00.png`)

**Project:** Chiga · **Slice:** W0-01 · **Scope:** design-slice — no app code
exists yet; code parity lands in W0-03 (access/roles) and W0-04 (shell).

**Frame evidence:** per-frame `design.audit` + `design.assert --failOn high` on
id 2 — score 100, 0 findings; PNG `designs/renders/00.png` (2432 × 2216, scale
2) inspected 2026-12-16.
**Source:** `designs/build.py` → `build.json` → `figcraft-cli run --out
designs/nsuosika.figcraft`; page `00 Map`.

## Frame sections and labels

| Section | Frame's own words |
| --- | --- |
| Title | `Five default bundles · one permission rail` |
| Subtitle | `Default bundles · permissions · withheld` |
| Chip | `Five default bundles` |
| Owner | `Auntie Akos · 01 Owner` — Money: `Overview`, `Approvals`, `Debtors`, `Cash book`, `Statement imports`, `Day close`, `Reports` · Operations: `Production`, `Batches`, `Goods received`, `Load-out`, `Dispatch`, `Settlement` · Books: `Statements`, `Stock`, `Rider variance` · Setup: `Product lines`, `Price list`, `Pricing guardrails`, `Tax rates`, `Customers`, `Routes`, `Riders`, `Retention`, `Shop settings`, `Roles`, `Opening balances` · Staff: `Payroll` · `Not in this role · ledger reports · accountant` |
| Supervisor | `Yaw Mensah · 02 Supervisor` — Operations: `Production`, `Batches`, `Goods received`, `Replenishment`, `Load-out`, `Dispatch`, `Settlement`, `Stock`, `Devices`, `Consignments` · `Not in this role · day close · cash book · limit edits` |
| QA | `Auntie Akos · 03 QA` — Quality: `Release queue`, `Batches` · Read only: `Production` · `Not in this role · load-out · dispatch · money` |
| Accountant | `Comfort Boateng · 04 Accountant` — Money: `Cash book`, `Returnables`, `Debtors`, `Payables`, `Utilities`, `Day close`, `Period close` · Books: `Reports`, `Management reports`, `Ledger`, `Trial balance`, `Audit trail`, `Statements`, `Rider variance`, `Finance` · Tax: `Tax return`, `Tax register`, `Tax filings` · Read only: `Settlement` · `Not in this role · production · QA actions` |
| Rider | `Musah Ibrahim · 05 Rider` — Phone tabs: `Today`, `Stops`, `Cash` · `Not in this role · other trips · prices · limits` |

## Verdict

| Section / element | Frame | Generated design | Verdict |
| --- | --- | --- | --- |
| Page `00 Map` / frame 00 | yes | frame id 2, page `00 Map`, 1216 × 1252 | present |
| Five role columns | yes | `Owner` · `Supervisor` · `QA` · `Accountant` · `Rider` | present |
| Per-role rail groups and withheld note | yes | drawn per column with the exact words above | present |
| Title / subtitle / chip | yes | exact words above | present |

- **Missing:** none at W0-01 design scope.
- **Invented:** none — the approved design baseline was regenerated without
  alteration.
- **Rework:** none on this pass. App-code parity landed in W0-03/W0-04 (access
  and shell) and W6-06 (the product UI slice: real `/login`, `/setup`,
  session/sign-out and API-backed rail screens; see `CHIGA-D-071`).
