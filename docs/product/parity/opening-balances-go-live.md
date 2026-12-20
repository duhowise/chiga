# Opening balances · go-live — parity with `Opening balances · go-live` (frame 3921)

**Frames:** `Opening balances · go-live` (frame 3921; `designs/renders/opening-balances.png`)

**Project:** Chiga · **Slice:** R-43 (go-live queue) · **Scope:** owner Setup
screen for dated, evidence-backed opening balances (customer debt, supplier
balance, cash, finished goods) and the go-live lock.

**Frame evidence:** per-frame `design.audit` + `design.assert --failOn high` on
id 3921 — score 100, 0 findings; PNG `designs/renders/opening-balances.png`
(2896 × 3944, scale 2; frame 1448 × 1972) exported and inspected 2026-12-19
(stats row, eight-column documents table with footer, four posting cards and
the `Go-live lock` card).
**Source:** `designs/build.py` → `build.json` → `figcraft-cli run --out
designs/nsuosika.figcraft`; page `01 Owner`.
**Worker evidence:** `GET /api/v1/tenants/:tenant/opening` and the five
`POST …/opening/customer-debt|supplier-balance|cash|finished-goods|lock` routes
in `src/Chiga.Worker/Worker.cs` → `HandleOpeningAsync` in
`src/Chiga.Worker/TenantDurableObject.cs` → `OpeningBalanceStore`; unit
coverage in `tests/Chiga.Tests/OpeningBalanceTests.cs`; UI in
`src/Chiga.Worker/public/screens.js` (`renderOpeningBalances`) and the owner
Setup rail in `src/Chiga.Worker/public/app.js` (`ROLES`).
**UI evidence:** `tests/e2e/specs/product-ui-actions.spec.mjs` test
`Opening balances post, refuse a date mismatch and lock go-live from the Setup
rail` — signs in, reads the empty screen, posts all four opening documents
through the forms, observes the `Opening · date mismatch` refusal in
`.screen-feedback`, locks go-live, then observes the locked chip, the locked
lock card, the absent posting forms and a `409 Opening · already locked`
refusal.

## Frame sections and labels

| Section | Frame's own words |
| --- | --- |
| Title | `Opening balances` |
| Subtitle | `Owner · go-live migration · 1 December 2026` |
| Chip | `Go-live · open` |
| Rail | Owner: Money `Overview`, `Approvals`, `Debtors`, `Cash book`, `Statement imports`, `Day close`, `Reports` · Operations `Production`, `Batches`, `Goods received`, `Load-out`, `Dispatch`, `Settlement` · Books `Statements`, `Stock`, `Rider variance` · Setup `Product lines`, `Price list`, `Pricing guardrails`, `Tax rates`, `Customers`, `Routes`, `Riders`, `Retention`, `Shop settings`, `Roles`, `Opening balances` (active) · Staff `Payroll` · `Not in this role · ledger reports · accountant` |
| Stats | `Opening documents` `4` (`customer debt · supplier balance · cash · finished goods`) · `Go-live date` `1 Dec 2026` (`No posting on or before it once locked`) · `Opening value` `9,071.40` (`4 documents · GHS`) |
| Documents table | Columns `Opening no`, `Kind`, `Date`, `Subject`, `Reference`, `Qty`, `Amount`, `Evidence`; rows `OB-CUST-0001 · Customer debt · 1 Dec 2026 · Maame Serwaa Provisions · C-001 · — · 144.00 · Notebook page 4`, `OB-SUP-0001 · Supplier balance · 1 Dec 2026 · PolyPack Ghana · SUP-001 · — · 2,304.00 · Invoice FB-8841`, `OB-CASH-0001 · Cash · 1 Dec 2026 · Cash box · CASH-01 · — · 3,880.00 · Count 1 Dec 2026`, `OB-STK-0001 · Finished goods · 1 Dec 2026 · B-0412-A · SACHET-BAG · 473 · 2,743.40 · Count 1 Dec 2026`; footer `4 documents` · `9,071.40` · `GHS` |
| Opening customer debt card | `Opening customer debt`; fields `Business date`, `Customer code`, `Customer name`, `Amount`, `Currency`, `Due date`, `Evidence`; action `Post customer debt` |
| Opening supplier balance card | `Opening supplier balance`; fields `Business date`, `Supplier code`, `Supplier name`, `Amount`, `Currency`, `Due date`, `Evidence`; action `Post supplier balance` |
| Opening cash card | `Opening cash · MoMo · bank`; fields `Business date`, `Account code`, `Account name`, `Account kind` (`Cash` select), `Amount`, `Currency`, `Evidence`; action `Post opening cash` |
| Opening finished goods card | `Opening finished goods`; fields `Business date`, `Batch code`, `Product SKU`, `Product name`, `Good bags`, `Cost per good bag`, `Expiry date`, `Currency`, `Evidence`; action `Post finished goods` |
| Go-live lock card | `Go-live lock`; note `No posting on or before the go-live date once locked`; field `Evidence`; action `Lock go-live` |

## Verdict

| Section / column / state | Frame | Worker surface | Verdict |
| --- | --- | --- | --- |
| Title, subtitle | yes | shell header title is the rail label `Opening balances`; the screen subtitle line is `Opening balances · go-live migration · go-live lock` | present |
| Chip `Go-live · open` | yes | the documents panel chip reads `Go-live · open` while `OpeningSummaryResponse.locked` is false | present |
| Rail item and withheld note | yes | `Opening balances` is the eleventh owner Setup item (`ROLES` in `app.js`, `NAV["owner"]` in `designs/build.py`; disclosure reads `Setup · 11`); withheld note unchanged; shell spec 1 | present |
| `Opening documents` stat | yes | `count` (documents posted) with the frame's basis words under it | present |
| `Go-live date` stat | yes | `dateLabel(goLiveDate)`; `—` before the first opening document pins the date; note `No posting on or before it once locked` | present |
| `Opening value` stat | yes | `plainMoney(amountMinor)` with note `{count} documents · {currency}`; currency is the first document's, `GHS` while none is posted | present |
| `Opening no` | yes | `openingNo` from the store: `OB-CUST-`, `OB-SUP-`, `OB-CASH-`, `OB-STK-` plus a shared four-digit sequence | present |
| `Kind` | yes | `kind` tokens `customer_debt`, `supplier_balance`, `cash`, `finished_goods` render as `Customer debt`, `Supplier balance`, `Cash`, `Finished goods` | present |
| `Date` | yes | `businessDate` through `dateLabel` | present |
| `Subject` | yes | `subject`: customer name, supplier name, account name, batch code | present |
| `Reference` | yes | `referenceNo`: customer code, supplier code, account code, product SKU | present |
| `Qty` | yes | `quantity` (good bags) when non-zero, otherwise `—` | present |
| `Amount` | yes | `amountMinor` through `plainMoney`; finished goods is the derived `bags × cost per good bag` | present |
| `Evidence` | yes | the evidence text stored with the document and the audit row | present |
| Table footer | yes | `{count} documents`, `plainMoney(amountMinor)` and the currency | present |
| Opening customer debt card | yes | fields map to `OpeningCustomerDebtRequest`: `Amount · GH¢` → `amountMinor` (minor units), `Due date` optional (blank defaults to the business date), `Currency` defaults to the shop currency | present |
| Opening supplier balance card | yes | fields map to `OpeningSupplierBalanceRequest`; the code is uppercased and an existing supplier's stored name wins over the field; a new code requires the name (`Opening · supplier name required`) | present |
| Opening cash card | yes | fields map to `OpeningCashRequest`; `Account kind` offers `cash`, `momo`, `bank`; an existing account keeps its stored name, kind and currency; a new code opens a money account through `CashBookStore.OpenAccount` | present |
| Opening finished goods card | yes | fields map to `OpeningFinishedGoodsRequest`; `Good bags` is an integer, `Cost per good bag · GH¢` → `costPerGoodBagMinor`; the value is derived (`bags × cost`, overflow refused `Opening · value invalid`) | present |
| Go-live lock card | yes | `OpeningLockRequest { evidence }` posts `POST /opening/lock`; the evidence is required (`Opening · evidence required`) and is written into the audit row's detail (`Go-live {date} · {n} opening documents · {evidence}`); empty go-live refuses `422 Opening · empty`, a second lock refuses `409 Opening · already locked` | present |
| Locked state | yes | once `locked` is true the chip reads `Go-live · locked`, the `Go-live lock` panel note reads `Locked {date} · {actor}` and the four posting cards and lock form are not drawn; the worker refuses every post with `409 Opening · already locked` | present (state) |
| Refusals | yes | `Opening · unreadable`, `date required`, `evidence required`, `customer required`, `customer name required`, `supplier required`, `supplier name required`, `account required`, `account not found`, `amount required`, `due date invalid`, `due date before date`, `date mismatch`, `empty`, `bags required`, `cost required`, `expiry required`, `value invalid`, `batch exists`, `account already set`, `already locked`, `period locked` surface in `.screen-feedback` | present |
| Permissions and CSRF | yes | `GET /opening` requires `Configuration.Settings.Read`; every POST requires `Configuration.Settings.Write` and `X-CSRF-Token`; the four posting cards and the lock form render only when the session holds `Configuration.Settings.Write` | present |
| Ledger backing | — | each document writes the underlying record it names: `sale_documents` `doc_type='opening_invoice'` + line (`OB-CUST-`), `payables_supplier_bills` + line (`OB-SUP-`), `money_movements` `kind='opening'` (`OB-CASH-`), `production_batches` `OPENING-OB-STK-…` (`OB-STK-`); every post appends an audit row (`opening`), the lock appends `opening_lock`; the first posted date pins the go-live date and later posts on another date refuse `Opening · date mismatch`; `OpeningBalanceTests` prove the tied identities (customer debt 150,000; supplier 40,000; cash 500,000; stock 120 × 600 = 72,000; trial-balance difference 0) and the lock | present |

- **Missing:** none at R-43 scope; the live screen draws every section, column,
  field and action on frame 3921.
- **Invented:** none. Two live states are derived from the contract rather than
  drawn on the open frame: the panel chip `Go-live · locked` and the
  `Locked {date} · {actor}` note when `OpeningSummaryResponse.locked` is true.
  The `Amount · GH¢` and `Cost per good bag · GH¢` labels carry the currency
  suffix the existing money fields use.

## Rework this forced

- The lock card drew an `Evidence` field while the store ignored the lock body
  (`OpeningLockRequest` was declared and serialized but never read). R-43 wired
  it through: `TenantDurableObject.HandleOpeningAsync` deserialises
  `OpeningLockRequest` (blank body `400 Opening · unreadable`),
  `OpeningBalanceStore.Lock(actor, request)` requires evidence
  (`422 Opening · evidence required`) and records it in the audit detail;
  `OpeningBalanceTests` assert the refusal and the audit row.
- Adding the tenth owner Setup item moved every owner frame's rail: heights were
  re-measured and re-pinned (`heights.json`), all 128 frames were re-audited, the
  affected renders were re-exported and the parity records re-synced to the new
  frame ids and sizes.
