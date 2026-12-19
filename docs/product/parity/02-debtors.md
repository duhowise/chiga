# 02 Debtors — parity with `02 Debtors` (frame 1494)

**Frames:** `02 Debtors` (frame 1494; `designs/renders/02.png`)

**Project:** Chiga · **Slice:** W4-02 · **Scope:** design-slice plus the live
receivables register, aging by due date, credit-not-netted display and filter
contract. Interactive search/chips/links are the UI slice.

**Frame evidence:** per-frame `design.audit` + `design.assert --failOn high` on
id 1413 (page `01 Owner`); PNG `designs/renders/02.png` (2896 × 2608, scale 2;
frame 1448 × 1304) exported and inspected 2026-12-18.
**Source:** `designs/build.py` → `build.json` → `figcraft-cli run --out
designs/nsuosika.figcraft`; W4-02 checks 583 identities hold.
**Worker evidence:** `GET /api/v1/tenants/:tenant/receivables/debtors` backed by
`src/Chiga.Core/ReceivablesStore.cs`; fixture invoices seeded idempotently by
`ReceivablesStore.SeedFixture`; smoke `node scripts/smoke-receivables.mjs`;
tests `ReceivablesTests.Fixture_Debtors_Register_And_Statement_Tie_To_Posted_Invoices`
and `ReceivablesTests.Payment_Allocates_Oldest_First_Leaves_Unapplied_Credit_Unnetted_And_Posts_Cash`.

## Frame own words

| Section | Frame's own words |
| --- | --- |
| Head | `Debtors` · `Receivables · aging by due date` · `As of 18:40 · 1 December 2026` |
| Toolbar | `Search customer or phone`; chips `All 2` (selected), `Overdue 0`, `Over limit 0` |
| Total card | `GH¢ 240.00 owed by 2 customers`; `Matches the owner view in-debt position at 18:40`; `Customer credits · 0.00 · never netted into the debt` |
| Table | Columns `Customer`, `Balance`, `Credit`, `Current`, `1–30`, `31–60`, `61–90`, `90+`, `Oldest due`, `Limit`, `Available`, `Route`, `Last payment`; `Maame Serwaa Provisions` `144.00` `0.00` `144.00` `0.00` `0.00` `0.00` `0.00` `8 Dec 2026` `200.00` `56.00` `ASH-01` `—`; `Golden Spoon Chop Bar` `96.00` `0.00` `96.00` `0.00` `0.00` `0.00` `0.00` `8 Dec 2026` `150.00` `54.00` `ASH-01` `—`; foot `Total` `240.00` `0.00` `240.00` |
| Actions and notes | `Record payment` → `35 Record a payment`; `Statement` → `68 Customer statement · Maame Serwaa`; `Pays the oldest bill first`; `Aging · from due date`; `Excludes · consignment, deposits` |

## Verdict

| Section / field / action | Frame | Worker contract | Verdict |
| --- | --- | --- | --- |
| Title, date and total card | yes | `asOf: 2026-12-01`, `allCount: 2`, `overdueCount: 0`, `overLimitCount: 0`, `totalOwedMinor: 24000`, `totalCreditMinor: 0`, `customerOwedCount: 2`, `totalLabel: GH¢ 240.00 owed by 2 customers`, `creditsLabel: Customer credits · 0.00 · never netted into the debt` | present; `asOfLabel` is `As of 1 December 2026` (the frame's `18:40` is the illustrative capture time) |
| Rows and aging buckets | yes | `rows[]` carries C-001 Maame Serwaa Provisions (144.00 balance/current, credit 0.00, oldest due `2026-12-08`/`8 Dec 2026`, limit 200.00, available 56.00, route `ASH-01`, last payment `—`) and C-002 Golden Spoon Chop Bar (96.00 balance/current, limit 150.00, available 54.00); buckets are `Current` when due date is on/after the as-of date, then 1–30/31–60/61–90/90+ days past due | present; fixture as-of 2026-12-13 moves both invoices to 1–30 and refuses/allows filters as expected |
| Credit never netted | yes | credit is derived only from `customer_payments.unapplied_minor` up to the as-of date and shown beside the balance, never subtracted; after paying 200.00 against 144.00, C-001 stays listed with balance 0.00 / credit 56.00 and total owed remains 96.00 | present: `smoke-receivables.mjs` proves `GH¢ 96.00 owed by 1 customer` with `Customer credits · 56.00 · never netted into the debt` |
| Owner view tie | yes | register totals derive from posted invoices less credit notes, payment allocations and append-only write-offs; when a `fixture_days` row exists for the as-of date, `matchesOwnerView` compares the register total to `in_debt_minor` (`240.00` on 1 Dec) | present (contract); the frame's clock suffix is illustrative |
| Search and filter chips | yes | `filter=all|overdue|over_limit` and `search=` are applied server-side; invalid filter is `422 Debtors · filter invalid` | present (contract); interactive chips/search UI deferred |
| `Record payment` / `Statement` | yes | open `35` and `68`; payment is `POST /payments` (oldest-first allocation), statement is `GET /receivables/customers/:code/statement` | present (contract); navigation UI deferred |
| Permissions and refusals | no separate frame | `GET /receivables/debtors` requires `Receivables.Debtors.Read`; anonymous `401 Session · signed out`; supervisor `403 Access · not permitted`; accountant/owner read succeeds; invalid date `422 Debtors · date invalid` | present |

- **Missing:** interactive search/chips/table controls and navigation (UI slice);
  no refusal is invented on the screen.
- **Invented:** none. No stored aging balances and no second ledger: every figure
  derives from posted invoices, credit notes, payment allocations and
  append-only write-offs.
- **Divergences recorded:** the frame shows the 1 Dec 18:40 owner tie; the live
  contract takes an explicit `asOf` date and derives the label without a clock.
  The canonical fixture JSON invoices are seeded into live `sale_documents` so
  the register reads posted documents rather than a separate fixture-debtor
  table.

## Rework this forced

- Migration `0021 · receivables` adds `receivable_write_offs` (append-only) and
  `customer_payments.writeoff_minor`, bringing schema to 21 applied / 77 tables.
- `ReceivablesStore.GetDebtors` derives per-customer balance, credit and aging
  buckets; `ReceivablesStore.SeedFixture` idempotently posts the fixture's
  `INV-0891`/`INV-0892` into `sale_documents`, lines and batch allocations.
- `ReceivablesTests` proves the exact 240.00 two-row register, 1–30 aging at
  13 Dec, filters, search, unapplied credit not netted and oldest-first
  allocation; `node scripts/smoke-receivables.mjs` proves the fresh workerd
  contract, auth gates and migrations through 0021.
