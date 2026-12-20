# Consignments · distributor stock — parity with `Consignments · distributor stock` (frame 5859)

**Frames:** `Consignments · distributor stock` (frame 5859; `designs/renders/consignments-distributor-stock.png`)

**Project:** Chiga · **Slice:** R-45 (go-live queue) · **Scope:** supervisor
Operations screen for distributor consignment stock: what left the depot, what
sold, what came back, what is still out, and the three posting cards.

**Frame evidence:** per-frame `design.audit` + `design.assert --failOn high` on
id 5859 — score 100, 0 findings; PNG
`designs/renders/consignments-distributor-stock.png` (2896 × 3640, scale 2;
frame 1448 × 1820) exported and inspected 2026-12-20 (three stats, the
ten-column consignments table, the aging table, the movements table, the three
posting cards and the receivable note).
**Source:** `designs/build.py` → `build.json` → `figcraft-cli run --out
designs/nsuosika.figcraft`; page `02 Supervisor`; supervisor rail.
**Worker evidence:** `GET/POST /api/v1/tenants/:tenant/consignments`,
`GET /consignments/aging`, `GET /consignments/:consignmentNo`,
`POST /consignments/:consignmentNo/settle`,
`POST /consignments/:consignmentNo/return` in `src/Chiga.Worker/Worker.cs` →
`HandleConsignmentsAsync` in `src/Chiga.Worker/TenantDurableObject.cs` →
`ConsignmentStore`; unit coverage in `tests/Chiga.Tests/ConsignmentTests.cs`;
UI in `src/Chiga.Worker/public/screens.js` (`renderConsignments`) and the
supervisor `Operations` rail item in `src/Chiga.Worker/public/app.js` (`ROLES`).
**UI evidence:** `tests/e2e/specs/product-ui-actions.spec.mjs` test
`Consignments send, settle and return bags from the supervisor rail and never
book stock as debtors` — releases a batch, signs in as supervisor, sends 20 bags on
consignment, settles 6, returns 4, reads the row, stats and movement rows,
and checks the API totals (10 bags out, 120.00 outstanding, debtors 72.00 for
the settled bags only).

## Frame sections and labels

| Section | Frame's own words |
| --- | --- |
| Title | `Consignments` |
| Subtitle | `Supervisor · distributor stock · settlement · returns` |
| Chip | `1 consignment · 10 bags out` |
| Rail | Supervisor: Operations `Production`, `Batches`, `Goods received`, `Replenishment`, `Load-out`, `Dispatch`, `Settlement`, `Stock`, `Devices`, `Consignments` (active) · `Not in this role · day close · cash book · limit edits` |
| Stats | `Consignments` `1` (`1 customer · 1 batch`) · `Bags out` `10` (`20 sent · 6 sold · 4 returned`) · `Value outstanding` `120.00` (`10 bags · 12.00 each`) |
| Consignments table | Columns `Consignment`, `Customer`, `Date`, `Sent`, `Sold`, `Returned`, `Out`, `Value`, `Due`, `Status`; row `CON-0001 · Adenta Distributor · 1 Dec 2026 · 20 · 6 · 4 · 10 · 120.00 · 10 Dec 2026 · Part-settled`; footer `1 consignment` · `20` · `6` · `4` · `10` · `120.00` · `Part-settled` |
| Aging | Caption `Aging · as of 12 Dec 2026`; columns `Consignment`, `Customer`, `Due`, `Days past due`, `Bags`, `Value`, `Bucket`; row `CON-0001 · Adenta Distributor · 10 Dec 2026 · 2 · 10 · 120.00 · 1–30`; footer `1 open` · `10` · `120.00` · `1–30` |
| Movements | Caption `Movements · CON-0001`; columns `Kind`, `Date`, `Bags`, `Document`, `Evidence`, `By`; rows `Send · 1 Dec 2026 · 20 · — · consignment note 01 · Kojo Action`, `Settle · 6 Dec 2026 · 6 · CON-0001-S1 · 6 bags sold · Kojo Action`, `Return · 8 Dec 2026 · 4 · — · 4 unsold returned · Kojo Action`; footer `3 movements` |
| Send consignment card | `Send consignment`; fields `Business date`, `Customer code`, `Customer name`, `Product SKU`, `Batch code`, `Quantity · bags`, `Unit price`, `Due days`, `Evidence`; action `Send consignment` |
| Settle consignment card | `Settle consignment`; fields `Consignment` (select), `Business date`, `Quantity · bags`, `Unit price`, `Evidence`, `Reference`; action `Settle consignment` |
| Return from consignment card | `Return from consignment`; fields `Consignment` (select), `Business date`, `Quantity · bags`, `Evidence`, `Reference`; action `Return bags` |
| Receivable note | `Sold bags are invoiced on settlement; unsold consignment stock is never receivable debt and returns to the batch` |

## Verdict

| Section / column / state | Frame | Worker surface | Verdict |
| --- | --- | --- | --- |
| Title, subtitle | yes | shell header title is the rail label `Consignments`; the screen subtitle line is `Consignments · distributor stock · settlement · returns` | present |
| Chip `1 consignment · 10 bags out` | yes | the Consignments panel figures come from `ConsignmentListResponse.total`, `openQuantity` and `valueOutstandingMinor` | present |
| Rail item and withheld note | yes | `Consignments` is the ninth supervisor `Operations` item (`ROLES` in `app.js`, `NAV["supervisor"]` in `designs/build.py`); the supervisor rail carries no Setup disclosure; withheld note unchanged; shell spec 1 | present |
| `Consignments` stat | yes | `total` with note `{customers} customer · {batches} batch` from the rows | present |
| `Bags out` stat | yes | `openQuantity` with note `{sent} sent · {sold} sold · {returned} returned` summed from the rows | present |
| `Value outstanding` stat | yes | `valueOutstandingMinor` with note `open bags × unit price` | present |
| Consignments table — `Consignment`, `Customer`, `Date` | yes | `consignmentNo` (`CON-0001`), `customerName` (falls back to `customerCode`), `businessDate` through `dateLabel` | present |
| Consignments table — `Sent`, `Sold`, `Returned`, `Out` | yes | `quantitySent`, `quantitySold`, `quantityReturned`, `quantityOutstanding`; footer sums the first three and carries `openQuantity` | present |
| Consignments table — `Value`, `Due` | yes | `valueOutstandingMinor` (outstanding bags × unit price); `dueDate` through `dateLabel`, `—` when unset; footer carries `valueOutstandingMinor` | present |
| Consignments table — `Status` | yes | `status` `open` / `part-settled` / `settled` rendered `Open` / `Part-settled` / `Settled` | present |
| Aging — caption `Aging · as of {date}` | yes | `ConsignmentAgingResponse.asOfDate` through `dateLabel` | present |
| Aging — `Consignment`, `Customer`, `Due`, `Days past due` | yes | `consignmentNo`, `customerName`, `dueDate`, `daysOutstanding` (`Math.Max(overdue, 0)` from the store) | present |
| Aging — `Bags`, `Value`, `Bucket` | yes | `quantityOutstanding`, `valueOutstandingMinor`, `bucket` `current` / `1-30` / `31-60` / `61-90` / `over90` rendered `Current` / `1–30` / `31–60` / `61–90` / `Over 90`; footer `{n} open`, `totalQuantity`, `totalValueMinor` | present |
| Movements — caption `Movements · {consignmentNo}` | yes | the first listed consignment's `movements` (each list row carries them); panel renders when the list is non-empty | present |
| Movements — `Kind`, `Date`, `Bags` | yes | `kind` `send` / `settle` / `return` rendered `Send` / `Settle` / `Return`; `businessDate`, `quantity` | present |
| Movements — `Document`, `Evidence`, `By` | yes | `docNo` (`CON-0001-S1` on a settlement, `—` otherwise), `evidence`, `createdBy` | present |
| Send consignment card | yes | fields map to `ConsignmentSendRequest`: `Business date`, `Customer code`, `Customer name`, `Product SKU`, `Batch code`, `Quantity · bags` → `quantity`, `Unit price · GH¢` → `unitPriceMinor`, `Due days` → `settlementDueDays`, `Evidence` | present |
| Settle consignment card | yes | fields map to `ConsignmentSettleRequest`: `Consignment` from the list, `Business date`, `Quantity · bags` → `quantity`, `Unit price · GH¢` → `unitPriceMinor` (blank keeps the consignment price), `Evidence`, `Reference` | present |
| Return from consignment card | yes | fields map to `ConsignmentReturnRequest`: `Consignment`, `Business date`, `Quantity · bags`, `Evidence`, `Reference` | present |
| Receivable note | yes | only the settled quantity is invoiced (`CON-0001-S{n}`) and reaches debtors; outstanding consignment bags stay the factory's stock — the UI test reads debtors `72.00` for 6 settled bags while 10 bags are still out | present |
| Refusals | yes | `Consignment · unreadable`, `customer required`, `customer name required`, `product required`, `batch required`, `quantity required`, `price required`, `due days invalid`, `evidence required`, `product not found`, `batch not found`, `batch product mismatch`, `insufficient stock`, `quantity exceeds custody`, `not found`; all surface in `.screen-feedback` | present |
| Empty states | yes | `No consignments`, `Nothing outstanding`; the settle and return cards render only once a consignment exists | present |
| Permissions and CSRF | yes | `Dispatch.LoadOut.Read` on every GET, `Dispatch.LoadOut.Write` on every POST and the `X-CSRF-Token` header on mutations; the three posting cards render only with the write grant | present |

- **Missing:** none at R-45 scope; the live screen draws every section, column,
  field and action on frame 5859.
- **Invented:** none. Two live states are derived from the contract rather than
  drawn on the frame: the empty register (`0` counts, `—` dates) and the
  plural notes (`{n} customers · {n} batches`). The frame's `Unit price`
  field label carries the existing money suffix `Unit price · GH¢` in the
  forms.

## Rework this forced

- Adding `Consignments` to the supervisor `Operations` group moves the
  supervisor rail: `05 Daily dispatch` and `66 Devices · rider handsets` grew
  596 → 604 and their renders were re-exported at 2896 × 1208; the two
  supervisor records follow the new frame ids. All 130 frames were re-audited
  and the parity records re-synced to the shifted frame ids.
- The screen was first drawn on the owner `Books` rail and moved to the
  supervisor rail: the consignment write routes require
  `Dispatch.LoadOut.Write`, which the owner role does not hold (it holds
  `Dispatch.LoadOut.Read` only), so the owner would have seen the screen without
  its three posting cards. The frame sits after `66 Devices · rider handsets` in
  the build order, matching its rail rank on `02 Supervisor`.
- The owner rail was left exactly as R-44 left it — heights.json owner / map /
  shell pins are unchanged.
