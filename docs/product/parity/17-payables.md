# 17 Payables — parity with `17 Payables` (frame 7424)

**Frames:** `17 Payables` (frame 7424; `designs/renders/17.png`)

**Project:** Chiga · **Slice:** W4-03 · **Scope:** design-slice plus the live
payables register, aging, 2100 tie and choice list. Interactive table actions
are the UI slice.

**Frame evidence:** per-frame `design.audit` + `design.assert --failOn high` on
id 5533 (page `04 Accountant`); PNG `designs/renders/17.png` (2896 × 2128,
scale 2; frame 1448 × 1064) exported and inspected 2026-12-18.
**Source:** `designs/build.py` → `build.json` → `figcraft-cli run --out
designs/nsuosika.figcraft`.
**Worker evidence:** `GET /api/v1/tenants/:tenant/payables/register?asOf=` and
`GET /payables/bills/outstanding` backed by `src/Chiga.Core/PayablesStore.cs`;
fixture bills seeded from `operations.supplierBills`; smoke
`node scripts/smoke-payables.mjs`; tests `PayablesTests`.

## Frame own words

| Section | Frame's own words |
| --- | --- |
| Head | `Payables · 1 December 2026` · `Bills · due date · aging` · `6,906.60 · 9 bills · 51.00 past due` |
| Banner | `NINE BILLS` · `9 bills · 51.00 past due` |
| Table | Columns `Payable`, `Bill`, `Due`, `Ageing`, `Balance`; rows `Periodic fee · November levy` `FB-8906` `28 Nov 2026` `1–30` `51.00`; `Labour · 9 person-days` `FB-8903` `5 Dec 2026` `current` `360.00`; `Diesel · 20 litres` `FB-8902` `8 Dec 2026` `current` `65.60`; `Haulage · two runs` `FB-8904` `12 Dec 2026` `current` `120.00`; `Power · 300 kWh + 500 kWh pumping` `FB-8901` `15 Dec 2026` `current` `480.00`; `Salt · opening count, 60.0 kg` `FB-9001` `15 Dec 2026` `current` `30.00`; `Spares · two runs` `FB-8905` `20 Dec 2026` `current` `40.00`; `Film · opening count, 48.0 kg` `FB-8830` `28 Dec 2026` `current` `3,456.00`; `Film · GR-0001, 32.0 kg` `FB-8841` `10 Jan 2027` `current` `2,304.00`; foot `Total` `9 bills` `6,906.60` |
| Tie card | `Tie-out · GH¢`: `Billed · 9 bills` `6,906.60`; `Not yet billed` `0.00`; `Payables · 2100` `6,906.60`; `Check · bills = 2100` `0.00` |
| Actions | `Record a bill` → `85 Record a supplier bill`; `Record a supplier` → `86 Record a supplier`; `Post a payout` → `88 Post a payout · choose a bill` |

## Verdict

| Section / field / action | Frame | Worker contract | Verdict |
| --- | --- | --- | --- |
| Head and banner | yes | `asOf`, `asOfLabel`, `billsCount: 9`, `totalMinor: 690660`, `pastDueMinor: 5100`, `statusLine: 6,906.60 · 9 bills · 51.00 past due`, `banner: Nine bills` | present; fixture-seeded bills match all nine rows' payable descriptions, bills, due dates, ageing and balances |
| Aging and balance | yes | `ageing` is `current` when due on/after as-of date, then `1–30`, `31–60`, `61–90`, `90+` days past due; `balanceMinor = bill total − append-only payouts` | present; 1 Dec shows FB-8906 51.00 in 1–30 and all others current |
| Tie card | yes | `billedMinor: 690660`, `unbilledMinor: 0`, `payablesMinor: 690660`, `ledgerAccount2100Minor: 690660`, `checkDifferenceMinor: 0`, checks `Check · bills = 2100` (`0.00`) and `Check · 6,906.60 payables = 6,906.60 across 9 bills` | present; after FB-8841 payout the register shows 8 bills / 4,602.60 and ties 2100 at 4,602.60 |
| `Record a bill`, `Record a supplier` | yes | open `85` / `86`; existing W2-06 supplier and supplier-bill endpoints (`POST /payables/suppliers`, `POST /payables/bills`) remain live | present (contract); navigation UI deferred |
| `Post a payout` | yes | opens `88 Post a payout · choose a bill`; `GET /payables/bills/outstanding` returns `choiceSubtitle: 9 bills · 6,906.60 due` and the same oldest-due rows | present via `88-post-payout-choice.md` |
| Permissions and refusals | no separate frame | reads use `Reporting.Payables.Read` / `Receivables.Debtors.Read` / `Stock.GoodsReceived.Read`; writes use `Payables.Bills.Write` / `Receivables.CreditNotes.Write` + CSRF; anonymous `401 Session · signed out`; QA `403 Access · not permitted`; invalid date `422 Payables · date invalid` | present |

- **Missing:** interactive table links, buttons and draft forms (UI slice); no
  content is invented on the register.
- **Invented:** none. Payables are derived from submitted supplier bills less
  append-only payouts; no second payable balance is stored.
- **Divergences recorded:** frame 29/30 name the supplier `Film Supply Ltd`
  while the canonical fixture's FB-8841 supplier is `PolyPack Ghana`; the live
  fixture register keeps the canonical supplier name. Account `1100 cash on
  hand` is the chart label for the named cash account (`cash`).

## Rework this forced

- Migration `0022 · payables_utilities` adds append-only `payables_payouts`,
  `utility_schedules`, `utility_accruals`, `utility_accrual_reversals` and
  `utility_difference_docs` (schema 22 / 82 tables).
- `PayablesStore.SeedFixture` idempotently seeds the fixture's eight suppliers
  and nine bills (`FB-8830`, `FB-8841`, `FB-9001`, `FB-8901`–`FB-8906`) with
  their lines so the live register reads 6,906.60 / 9 bills / 51.00 past due.
- `PayablesTests` and `smoke-payables.mjs` prove the exact register, payout
  PV-0007 clearing FB-8841 to 4,602.60, and the 2100 tie.
