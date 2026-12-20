# 43 Set a credit limit — parity with `43 Set a credit limit` (frame 12092)

**Frames:** `43 Set a credit limit` (frame 12092; `designs/renders/43.png`)

**Project:** Chiga · **Slice:** W1-03 · **Scope:** design-slice plus the
append-only credit-terms contract. W0-04 delivered the generic PWA shell; the
interactive form lands with the configuration UI slice.

**Frame evidence:** per-frame `design.audit` + `design.assert --failOn high` on
id 12092 — score 100, 0 findings; PNG `designs/renders/43.png` (2432 × 1776,
scale 2) re-exported and inspected 2026-12-17.
**Source:** `designs/build.py` → `build.json` → `figcraft-cli run --out
designs/nsuosika.figcraft`; page `06 Documents`.
**Worker evidence:** `GET`/`POST /api/v1/tenants/:tenant/configuration/credit-terms`
in `src/Chiga.Worker/TenantDurableObject.cs` → `src/Chiga.Core/CreditTermsStore.cs`;
smoke `node scripts/smoke-pricing.mjs`; unit tests `PricingTaxCreditTests`;
copy audit `python3 scripts/copy-audit.py`.

## Frame sections and labels

| Section | Frame's own words |
| --- | --- |
| Page head | `Set a credit limit` · `Maame Serwaa Provisions · owner · draft` · chip `Draft · nothing applied` |
| Banner | `DRAFT` · `On submit · limit 300.00 from 2 Dec 2026` |
| Customer now card | `Customer now · GH¢`: `Customer` `Maame Serwaa Provisions`, `Route` `ASH-01 Ashaiman`, `Terms` `7 days`, `Limit` `200.00`, `On credit` `144.00`, `Headroom` `56.00` |
| Change card | `Change · GH¢`: `New limit` `300.00`, `Effective from` `2 Dec 2026`, `Note` `limit review`, `Raise` `100.00`, `Headroom after` `156.00`, `Over limit after` `0.00` |
| Limit history card | `Limit · history` · chip `1 record`; columns `From`, `Limit`, `Days`, `Approved by`, `Recorded`, `Note`; row `1 Dec 2026` · `200.00` · `7` · `Auntie Akos` · `Auntie Akos · 1 Dec 2026` · `limit review`; note `A correction is a new effective-dated limit; a posted limit is never edited.` |
| Actions | `Set the limit`, `Cancel` |

## Verdict

| Frame / field / action | Frame | Worker contract | Verdict |
| --- | --- | --- | --- |
| `Customer` | yes | `customer` required, trimmed, max 200 (`Credit terms · customer required`, `customer too long`); the customer master select is W1-04 | present (record key) |
| `Route` | yes | route membership is read from the customer master and versioned routes (W1-04); credit-terms rows do not duplicate it | present (contract) |
| `Terms` / `Days` | yes | `days` required non-negative integer (`Credit terms · days invalid`), stored per row and returned | present |
| `Limit` / `New limit` | yes | `limitMinor` required non-negative minor amount (`Credit terms · limit required`, `limit invalid`) + three-letter `currency` (`currency invalid`) | present |
| `On credit` / `Headroom` / `Headroom after` / `Over limit after` / `Raise` | yes | receivable and headroom arithmetic comes from the debtors ledger (W4), not from a terms row; `raise = new limit − current limit` and `headroom after = new limit − on credit` are derived by the screen | present (design/domain); ledger read deferred to W4 |
| `Effective from` | yes | required `yyyy-MM-dd` (`Credit terms · effective from invalid`); a forward-dated row is a change and needs no note | present |
| `Note` | yes | optional trimmed note max 500 (`Credit terms · note too long`); required when the row is dated on or before the current latest row (`422 Credit terms · reason required`) | present |
| `Limit · history` | yes | `GET /configuration/credit-terms?customer=` returns every row for the customer, newest `effectiveFrom` first then newest `id`; rows are append-only, never updated | present |
| Correction row wins | yes | a same-date or earlier correction is a new row; the later-written row wins for that date (`ORDER BY effective_from DESC, id DESC`), and the older row stays visible in history | present |
| `as_of` read | yes | `GET …/credit-terms?as_of=` returns the row in force per customer at that date; `CreditTermsStore.GetInForce` uses the same rule | present (contract) |
| `Set the limit` / `Cancel` | yes | `POST /configuration/credit-terms` returns `201 CreditTermsResponse`; `Cancel` and `42 Customers` navigation belong to the UI; no edit or delete endpoint exists | present (contract); UI deferred |
| Draft banner and chip | yes | forms are drafts until submit; there is no draft table | present (design); UI deferred |
| Permissions, CSRF and refusals | yes | reads need `Configuration.CreditTerms.Read`, writes need `Configuration.CreditTerms.Write` + `X-CSRF-Token`; anonymous `401 Session · signed out`; missing CSRF `403 Access · not permitted`; malformed body `400 Credit terms · unreadable`; approver is the signed-in user's name, required max 256 (`approver required`, `approver too long`) | present |

- **Missing:** the interactive form is deferred; `Route` belongs to the
  customer/route master (W1-04); `On credit` and the three derived money
  fields belong to the debtors ledger (W4). The history count chip is computed
  from the returned rows.
- **Invented:** none; no customer table, no route copy, no ledger balance and
  no edit/delete path were invented in W1-03.

## Rework this forced

- `CreditTermsStore.Create` appends a row and validates customer, limit,
  currency, days, effective date, note, approver and the correction reason
  before the first write.
- The correction rule is explicit: if the customer has rows and the new
  `effectiveFrom` is on or before the latest existing `effectiveFrom`, a blank
  note is refused `422 Credit terms · reason required`; with a note the row is
  appended and wins by later `id` for the same date.
- `SetupStore` and W1-03 do not invent a customer master: `customer` is the
  record key until W1-04 adds customer/route masters and W4 adds receivables.
- W1-03 added 25 design verification identities (336 total), including the six
  customer-now controls, six change controls, six history columns, two actions
  and the raise/headroom arithmetic (`300.00 − 144.00 = 156.00`, raise
  `300.00 − 200.00 = 100.00`); frame geometry and text did not change and
  `43.png` was re-exported at scale 2 and inspected 2026-12-17.
