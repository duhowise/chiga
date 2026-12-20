# 91 Record a customer — parity with `91 Record a customer` (frame 14029)

**Frames:** `91 Record a customer` (frame 14029; `designs/renders/91.png`)

**Project:** Chiga · **Slice:** W1-04 · **Scope:** design-slice plus the
customer-create contract. W0-04 delivered the generic PWA shell; the
interactive form lands with the configuration UI slice.

**Frame evidence:** per-frame `design.audit` + `design.assert --failOn high` on
id 14029 — score 100, 0 findings; PNG `designs/renders/91.png` (2432 × 1424,
scale 2) re-exported and inspected 2026-12-17.
**Source:** `designs/build.py` → `build.json` → `figcraft-cli run --out
designs/nsuosika.figcraft`; page `06 Documents`.
**Worker evidence:** `POST /api/v1/tenants/:tenant/dispatch/customers` in
`src/Chiga.Worker/TenantDurableObject.cs` → `src/Chiga.Core/CustomerStore.cs`;
smoke `node scripts/smoke-dispatch.mjs`; unit tests `DispatchMastersTests`;
copy audit `python3 scripts/copy-audit.py`.

## Frame sections and labels

| Section | Frame's own words |
| --- | --- |
| Page head | `Record a customer` · `Owner · 1 December 2026 · draft` · chip `Draft · nothing posted` |
| Banner | `Draft` · `On submit · C-014 · New customer` |
| Customer card | `Customer`: `Code` `C-014`, `Name` `New customer`, `Area` `Ashaiman`, `Phone` `024 400 0000`, `Type` `Retailer`, `Tier` `Retail`, `Credit limit` `0.00`, `Credit days` `0` |
| Actions | `Record the customer`, `Cancel` |

## Verdict

| Frame / field / action | Frame | Worker contract | Verdict |
| --- | --- | --- | --- |
| `Code` | yes | required, trimmed, max 24, unique case-insensitively; `Customer · code required`, `code too long`, `code exists` (409) | present |
| `Name` | yes | required, trimmed, max 160; `Customer · name required`, `name too long` | present |
| `Area` | yes | required, trimmed, max 120; `Customer · area required`, `area too long` | present |
| `Phone` | yes | optional, trimmed, max 32; blank stored as `null`; `Customer · phone too long` | present |
| `Type` | yes | select choices `Retailer`, `Distributor`, `Institution`, case-insensitive input stored canonically; unknown `Customer · type invalid` | present |
| `Tier` | yes | select choices `Retail`, `Distributor`, `Institution`, case-insensitive input stored canonically; unknown `Customer · tier invalid` | present |
| `Credit limit` | yes | `creditLimitMinor` required non-negative minor amount; missing `Customer · credit limit required`, negative `credit limit invalid`; zero allowed | present |
| `Credit days` | yes | `creditDays` required non-negative integer; missing `Customer · credit days required`, negative `credit days invalid`; zero allowed | present |
| `On submit` banner | yes | the banner is the draft preview; the create request carries the eight controls and returns `201 CustomerResponse` | present (design); live preview UI deferred |
| `Record the customer` | yes | `POST /dispatch/customers`; malformed body `400 Customer · unreadable`; permission `Dispatch.Customers.Write` + CSRF; returns `201` | present (contract); UI deferred |
| `Cancel` | yes | link target is `42 Customers`; no write | present (design) |
| Permissions, CSRF and refusals | yes | anonymous `401 Session · signed out`; missing CSRF `403 Access · not permitted`; all validation refusals use the `Customer · …` state words | present |

- **Missing:** the interactive form rendering and draft banner preview are
  deferred; `Code` uniqueness is enforced on the server, not just in the
  select. `Credit limit`/`Credit days` are stored as the starting terms; a
  later dated limit is appended through W1-03 credit terms.
- **Invented:** none. The request has exactly the eight frame fields; no
  route, balance or opening-debt field was added.

## Rework this forced

- `CustomerStore.Create` validates every field before inserting; type and
  tier canonicalisation accepts the frame's exact words (and case variants),
  and duplicate code is a `409`, not a silent overwrite.
- The customer response exposes `routeName` as `null` on creation; linking a
  route through W1-04 stops makes it appear without changing the customer.
- W1-04 added the W1-04 design verification identities (362 total), including
  the eight form controls, two actions, three types, three tiers and the
  `C-014`/`New customer` submit banner; frame geometry and text did not change
  and `91.png` was re-exported at scale 2 and inspected 2026-12-17.
