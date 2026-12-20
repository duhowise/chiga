# 42 Customers — parity with `42 Customers` (frame 3031) and `91 Record a customer` (frame 15289)

**Frames:** `42 Customers` (frame 3031; `designs/renders/42.png`) · `91 Record a customer` (frame 15289; `designs/renders/91.png`)

**Project:** Chiga · **Slice:** W1-04 · **Scope:** design-slice plus the
customer master contract. W0-04 delivered the generic PWA shell; the
interactive configuration screen lands with the configuration UI slice.

**Frame evidence:** per-frame `design.audit` + `design.assert --failOn high` on
ids 2376, 12765 — score 100, 0 findings; PNGs `designs/renders/42.png`
(2896 × 2992, scale 2) and `designs/renders/91.png` (2432 × 1424, scale 2)
re-exported and inspected 2026-12-17.
**Source:** `designs/build.py` → `build.json` → `figcraft-cli run --out
designs/nsuosika.figcraft`; page `01 Owner` for 42, `06 Documents` for 91.
**Worker evidence:** `GET`/`POST /api/v1/tenants/:tenant/dispatch/customers`
and `GET /api/v1/tenants/:tenant/dispatch/customers/:code` in
`src/Chiga.Worker/TenantDurableObject.cs` → `src/Chiga.Core/CustomerStore.cs`;
smoke `node scripts/smoke-dispatch.mjs`; unit tests `DispatchMastersTests`;
copy audit `python3 scripts/copy-audit.py`.

## Frame sections and labels

| Section | Frame's own words |
| --- | --- |
| Page head | `Customers · configuration` · `Limits · terms · route` · `2 customers · 350.00 in limits` |
| Strip | `Customers` `2` `all on ASH-01`; `Limits` `350.00` `set per customer`; `On credit` `240.00` `the debtors total`; `Headroom` `110.00` `before a load is held` |
| Table columns | `Customer`, `Route`, `Terms`, `Limit`, `On credit`, `Headroom`, `Oldest due`, `Since` |
| Table rows | `Maame Serwaa Provisions` · `ASH-01 Ashaiman` · `7 days` · `200.00` · `144.00` · `56.00` · `8 Dec 2026` · `1 Jan 2026`; `Golden Spoon Chop Bar` · `ASH-01 Ashaiman` · `7 days` · `150.00` · `96.00` · `54.00` · `8 Dec 2026` · `1 Jan 2026` |
| Table foot | `2 customers` · `1 route` · `350.00` · `240.00` · `110.00` |
| Actions | `Record a customer`, `Set a limit`, `Open the debtors list` |
| Linked 91 form | `Record a customer` · `Draft · nothing posted`; banner `On submit · C-014 · New customer`; fields `Code`, `Name`, `Area`, `Phone`, `Type`, `Tier`, `Credit limit`, `Credit days`; types `Retailer`, `Distributor`, `Institution`; tiers `Retail`, `Distributor`, `Institution`; actions `Record the customer`, `Cancel` |

## Verdict

| Section / row / field | Frame | Worker contract | Verdict |
| --- | --- | --- | --- |
| Page head and strip counts | yes | `CustomerListResponse` returns `items`, `total` and `limitsMinor` (sum of `creditLimitMinor`); the strip's `all on ASH-01`, `the debtors total` and `before a load is held` are presentation captions | present (contract) |
| `Customer` | yes | `code` (required, max 24, unique case-insensitively) and `name` (required, max 160) from `dispatch_customers` | present |
| `Route` | yes | `routeName` is derived by `CustomerStore.RouteNameFor`: the first route whose ordered stops contain this customer; `null` until a route stops there | present (derived) |
| `Terms` / `Limit` | yes | `creditDays` (required, non-negative) and `creditLimitMinor` (required, non-negative) carried on the customer master as starting terms | present |
| `Since` | yes | `createdAt` records when the customer entered the book; the frame shows a date | present (record fact) |
| `On credit` / `Headroom` / `Oldest due` | yes | receivable balance, credit limit/available and oldest due are read from the debtors register (`GET /receivables/debtors`, W4); the customer master does not invent or duplicate a balance | present (contract) |
| Strip `On credit` / `Headroom` | yes | same: both are debtors-ledger facts (W4); `limitsMinor` is real and ties to `200.00 + 150.00 = 350.00` | present (limit total); debt ledger deferred W4 |
| `Record a customer` action | yes | `POST /dispatch/customers` with `code`, `name`, `area`, `phone`, `type`, `tier`, `creditLimitMinor`, `creditDays`; returns `201 CustomerResponse` | present (contract); UI deferred |
| `Set a limit` action | yes | opens `43 Set a credit limit`; a dated limit is appended through `Configuration.CreditTerms` (W1-03); no customer edit/delete endpoint exists | present (design/W1-03) |
| `Open the debtors list` action | yes | link target is drawn; `02 Debtors` is the W4 debtors screen | present (design); W4 |
| Linked 91 `Code` / `Name` / `Area` / `Phone` | yes | `code`, `name`, `area` (required, max 120), `phone` (optional, max 32) trimmed; canonical labels stored | present (contract); UI deferred |
| Linked 91 `Type` / `Tier` | yes | `type` in `Retailer`/`Distributor`/`Institution`, `tier` in `Retail`/`Distributor`/`Institution`, case-insensitive input stored canonically | present |
| Linked 91 `Credit limit` / `Credit days` | yes | required non-negative minor amount and integer; blank refused; zero allowed | present |
| `Record the customer` / `Cancel` | yes | both link back to `42 Customers`; `POST` performs the create; `Cancel` is a UI action with no write | present (design/contract); UI deferred |
| Permissions, CSRF and refusals | yes | reads need `Dispatch.LoadOut.Read`, writes need `Dispatch.Customers.Write` + `X-CSRF-Token`; anonymous `401 Session · signed out`; missing CSRF `403 Access · not permitted`; malformed body `400 Customer · unreadable`; refusals `Customer · code required`, `code too long`, `name required`, `name too long`, `area required`, `area too long`, `phone too long`, `type invalid`, `tier invalid`, `credit limit required`, `credit limit invalid`, `credit days required`, `credit days invalid` (422), `code exists` (409), `not found` (404) | present |

- **Missing:** the interactive customer list/form screen is deferred; `On
  credit`, `Headroom` and `Oldest due` are debtors-ledger facts (W4); the
  debtors list screen is W4. The customer master stores no invoice or balance.
- **Invented:** none. `routeName` is derived from route stops, not a stored
  duplicate; `createdAt` is the record fact behind `Since`; no balance or
  aging number was fabricated.

## Rework this forced

- `CustomerStore` validates code, name, area, phone, type, tier, limit and
  days before the first write; the customer code is unique case-insensitively
  and the canonical `Type`/`Tier` words match the frame's selects.
- `routeName` is a query against `dispatch_route_stops`, so recording a route
  in W1-04 makes `ASH-01 Ashaiman` appear on the customer without an edit to
  the customer row.
- W1-04 added the W1-04 design verification identities (362 total), including
  all eight customer columns, both rows, the strip arithmetic
  (`350.00 = 200.00 + 150.00`, `56.00 = 200.00 − 144.00`, `110.00 = 350.00 −
  240.00`), three actions, eight form controls, three types and three tiers;
  frame geometry and text did not change and `42.png`/`91.png` were
  re-exported at scale 2 and inspected 2026-12-17.
