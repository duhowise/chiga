# Returnables · customer deposits — parity with `Returnables · customer deposits` (frame 7180)

**Frames:** `Returnables · customer deposits` (frame 7180; `designs/renders/returnables-customer-deposits.png`)

**Project:** Chiga · **Slice:** R-46 (go-live queue) · **Scope:** accountant
Money screen for returnable containers and customer deposits: who holds
containers, how much deposit is held, the collect / return ledger, and the two
posting cards.

**Frame evidence:** per-frame `design.audit` + `design.assert --failOn high` on
id 7180 — score 100, 0 findings; PNG
`designs/renders/returnables-customer-deposits.png` (2896 × 3048, scale 2;
frame 1448 × 1524) exported and inspected 2026-12-20 (three stats, the custody
table, the eleven-column ledger table, the two posting cards and the two
ledger notes).
**Source:** `designs/build.py` → `build.json` → `figcraft-cli run --out
designs/nsuosika.figcraft`; page `04 Accountant`; accountant rail.
**Worker evidence:** `GET /api/v1/tenants/:tenant/returnables`,
`POST /api/v1/tenants/:tenant/returnables/deposits`,
`POST /api/v1/tenants/:tenant/returnables/returns` in
`src/Chiga.Worker/Worker.cs` → `HandleReturnablesAsync` in
`src/Chiga.Worker/TenantDurableObject.cs` → `ReturnablesStore`; unit coverage in
`tests/Chiga.Tests/ReturnablesTests.cs`; UI in
`src/Chiga.Worker/public/screens.js` (`renderReturnables`) and the accountant
`Money` rail item in `src/Chiga.Worker/public/app.js` (`ROLES`).
**UI evidence:** `tests/e2e/specs/product-ui-actions.spec.mjs` test
`Returnables collect a bottle deposit, return part with a missing bottle, and
never touch debtors` — configures a returnable 19 L line, signs in as
accountant, collects 10 bottles at 500.00, returns 6 with 2 missing and 300.00
refunded, reads the custody row, stats and ledger rows, checks the API
(`containersWithCustomers` 2, `depositHeldMinor` 10000, debtors 0) and confirms
a collect on the sachet line is refused `Returnables · line not returnable`.

## Frame sections and labels

| Section | Frame's own words |
| --- | --- |
| Title | `Returnables` |
| Subtitle | `Accountant · returnable containers · customer deposits` |
| Chip | `2 containers with customers · 100.00 held` |
| Rail | Accountant: Money `Cash book`, `Returnables` (active), `Debtors`, `Payables`, `Utilities`, `Day close`, `Period close` · Books `Reports`, `Management reports`, `Ledger`, `Trial balance`, `Audit trail`, `Statements`, `Rider variance`, `Finance` · Tax `Tax return`, `Tax register`, `Tax filings` · Read only `Settlement` · `Not in this role · production · QA actions` |
| Stats | `Containers with customers` `2` (`1 customer · 1 container kind`) · `Deposit held` `100.00` (`2 bottles · customer liability`) · `Entries` `2` (`1 collect · 1 return`) |
| Custody | Caption `Custody · containers with customers`; columns `Customer`, `Product`, `Container`, `With customer`, `Deposit held`; row `Ashaiman Lorry Station Kiosk #4 · 19 L dispenser · bottle · 2 · 100.00`; footer `1 customer` · `2` · `100.00` |
| Ledger | Caption `Ledger · deposits collected, refunded, forfeited`; columns `Entry`, `Kind`, `Date`, `Customer`, `Container`, `Qty`, `Missing`, `Deposit change`, `Refund`, `Forfeit`, `Movement`; rows `RET-0001 · Collect · 20 Dec 2026 · Ashaiman Lorry Station Kiosk #4 · bottle · 10 · — · 500.00 · — · — · DEP-0001`, `RET-0002 · Return · 20 Dec 2026 · Ashaiman Lorry Station Kiosk #4 · bottle · 6 · 2 · −400.00 · 300.00 · 100.00 · DRF-0002`; footer `2 entries` · `2` · `100.00` · `300.00` · `100.00` |
| Collect deposit card | `Collect deposit`; fields `Business date`, `Customer code`, `Customer name`, `Product SKU`, `Container kind`, `Quantity`, `Deposit`, `Account code`, `Reference`, `Evidence`; action `Collect deposit` |
| Return containers card | `Return containers`; fields `Business date`, `Customer code`, `Product SKU`, `Container kind`, `Quantity`, `Missing quantity`, `Refund`, `Account code`, `Reference`, `Evidence`; action `Return containers` |
| Ledger note | `Deposits are cash against a customer-deposit liability; a return refunds or forfeits them and never nets against receivables` |
| Sachet note | `A sachet-only line never enters this ledger · a collect on a non-returnable line is refused` |

## Verdict

| Section / column / state | Frame | Worker surface | Verdict |
| --- | --- | --- | --- |
| Title, subtitle | yes | shell header title is the rail label `Returnables`; the screen subtitle line is `Returnables · customer deposits` | present |
| Chip `2 containers with customers · 100.00 held` | yes | `ReturnablesSummaryResponse.containersWithCustomers` and `depositHeldMinor` | present |
| Rail item | yes | `Returnables` is the second accountant `Money` item, after `Cash book` (`ROLES` in `app.js`, `NAV["accountant"]` in `designs/build.py`); withheld note unchanged | present |
| `Containers with customers` stat | yes | `containersWithCustomers` with note `{n} customer(s) · {n} container kind(s)` counted over `custody[]` | present |
| `Deposit held` stat | yes | `depositHeldMinor` with note `{qty} {container kind} · customer liability` when the custody holds one kind, else `{qty} containers · customer liability` | present |
| `Entries` stat | yes | `movements.length` with note `{n} collect · {n} return` counted from `kind` | present |
| Custody — `Customer`, `Product`, `Container` | yes | `customerName` (falls back to `customerCode`), `productName`, `containerKind` | present |
| Custody — `With customer`, `Deposit held` | yes | `quantityWithCustomer`, `depositHeldMinor`; footer sums both and labels `{n} customer(s)` | present |
| Ledger — `Entry`, `Kind`, `Date`, `Customer`, `Container` | yes | `entryNo` (`RET-0001`), `kind` `collect` / `return` rendered `Collect` / `Return`, `businessDate` through `dateLabel`, `customerName` (falls back to `customerCode`), `containerKind` | present |
| Ledger — `Qty`, `Missing` | yes | `quantity`, `missingQuantity` (`—` when 0) | present |
| Ledger — `Deposit change`, `Refund`, `Forfeit` | yes | `depositChangeMinor` (signed: `500.00` on collect, `−400.00` on the return), `refundMinor` and `forfeitMinor` (`—` when 0); footer totals the three | present |
| Ledger — `Movement` | yes | `movementNo` (`DEP-0001`) on collect, `refundMovementNo` (`DRF-0002`) on return, `—` when neither is set | present |
| `Collect deposit` card | yes | `ReturnableDepositRequest`: `businessDate`, `customerCode`, `customerName`, `productSku`, `containerKind`, `quantity`, `depositMinor`, `accountCode`, `reference`, `evidence` → `POST /returnables/deposits` | present |
| `Return containers` card | yes | `ReturnableReturnRequest`: `businessDate`, `customerCode`, `productSku`, `containerKind`, `quantity`, `missingQuantity`, `refundMinor`, `accountCode`, `reference`, `evidence` → `POST /returnables/returns` | present |
| Ledger note | yes | `ReturnablesStore` header: deposits are cash against a customer-deposit liability (2500), a forfeit is other income, and deposits are never netted against receivables | present |
| Sachet note | yes | `ReturnablesStore.RequireReturnableProduct` refuses a non-returnable line with `Returnables · line not returnable` (422); `StockStore.GetPosition` returnables lane stays `Live=false`, basis `the sachet line has none` | present |
| Permissions and CSRF | yes | `Cash.CashBook.Read` on the GET, `Cash.CashBook.Write` on both POSTs and the `X-CSRF-Token` header on mutations; the two posting cards render only with the write grant | present |

- **Missing:** none at R-46 scope; the live screen draws every section, column,
  field and action on frame 7180.
- **Invented:** none literal. Two live states are derived from the contract
  rather than drawn on the frame: the empty ledger (`0` counts, `No containers
  with customers` and `No returnable movements`), and the `Deposit held` note,
  which names the single container kind when the custody holds one kind and
  says `containers` when it holds several. Refusals from the store (for example
  `Returnables · quantity exceeds custody`, `Returnables · line not returnable`)
  surface in the card banner, never as a made-up success.

## Rework this forced

- Adding `Returnables` to the accountant `Money` group moves the accountant
  rail: the ten accountant frames whose height was rail-driven grew 976 → 984
  and their renders (`10`, `14`, `16`, `17`, `19`, `41`, `51`, `56`, `67`,
  `116`) were re-exported at 2896 × 1968; their parity records follow the new
  dimensions and frame ids. All 131 frames were re-audited and the 115 parity
  records that cite frame ids were re-synced to the shifted ids.
- The screen sits on the accountant rail because the returnables write routes
  require `Cash.CashBook.Write` — the accountant holds it, the owner does not —
  so an owner-placed screen would have rendered without its two posting cards.
  The frame sits after `10 Cash book` in the build order, matching its rail
  rank 1 on `04 Accountant`.
- Frame 31 `Product lines` carried the stale line `No crate or deposit lane
  exists yet` under `Returnable stock · none`; it now reads `Returnable lines
  carry a container deposit; the sachet line has none`, and the
  `31-product-lines.md` record and `31.png` render were refreshed. Frame 18
  `Stock position` already tells the truth for a sachet-only shop
  (`Returnables` lane `n/a`, basis `the sachet line has none`, note
  `Returnables · none on the sachet line`) and is unchanged.
- A sachet-only shop never sees a returnable row: the summary comes back empty,
  the screen shows the empty custody and ledger states, and the store refuses
  any collect on a non-returnable line (`Returnables · line not returnable`).
