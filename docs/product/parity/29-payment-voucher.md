# 29 Payment voucher · PV-0007 — parity with `29 Payment voucher · PV-0007` (frame 10012)

**Frames:** `29 Payment voucher · PV-0007` (frame 10012; `designs/renders/29.png`)

**Project:** Chiga · **Slice:** W4-03 · **Scope:** design-slice plus the live
supplier payout document, bill clearing and cash movement. Document buttons and
print are the UI slice.

**Frame evidence:** per-frame `design.audit` + `design.assert --failOn high` on
id 8957 (page `06 Documents`); PNG `designs/renders/29.png` (2432 × 1008,
scale 2; frame 1216 × 504) exported and inspected 2026-12-18.
**Worker evidence:** `POST/GET /api/v1/tenants/:tenant/payables/payouts` and
`GET /payables/payouts/:voucherNo` backed by `PayablesStore.PostPayout`;
smoke `node scripts/smoke-payables.mjs`; tests `PayablesTests`.

## Frame own words

| Section | Frame's own words |
| --- | --- |
| Head | `Payment voucher · PV-0007` · `FB-8841 · Film Supply Ltd · paid 2 Dec 2026 from 1100` · `Posted 09:15 · 2 December 2026` |
| Banner | `PAID` · `Comfort Boateng · office device · 2100 cleared` |
| Pays | `Payment · GH¢`: `Bill` `FB-8841`; `Supplier` `Film Supply Ltd`; `Bill open` `2,304.00`; `Paid` `2,304.00`; `Discount taken` `0.00`; `Allocated to the bill` `2,304.00` |
| Money | `Money · GH¢`: `2100 payables` `(2,304.00)`; `1100 cash on hand` `(2,304.00)`; `Payables after` `4,602.60`; `Cash box after` `1,576.00`; `Check · 1 payout = 1 bill = 1 movement` |
| Actions | `Open the bill · FB-8841` → `25 Supplier bill · FB-8841`; `Open the cash book` → `10 Cash book` |

## Verdict

| Section / field / action | Frame | Worker contract | Verdict |
| --- | --- | --- | --- |
| Voucher head and actor | yes | `voucherNo: PV-0007` (first payout number), `status: posted`, `billDocNo: FB-8841`, `billDescription`, `supplierName`, `businessDate: 2026-12-02`, `postedBy` from session actor | present; fixture supplier is `PolyPack Ghana`, so the live supplier field follows the canonical fixture (frame's `Film Supply Ltd` divergence recorded) |
| Pays card | yes | `billOpenBeforeMinor: 230400`, `paidMinor: 230400`, `discountMinor: 0`, `allocatedMinor: 230400`, `billOpenAfterMinor: 0`, `billDue`/`billDueLabel` | present |
| Money card | yes | `accountCode: cash`, `chartAccountLabel: 1100 cash on hand`, `payablesBeforeMinor: 690660`, `payablesAfterMinor: 460260`, `cashBeforeMinor: 388000`, `cashAfterMinor: 157600`, `cashMovedMinor: 230400`; checks `Check · 1 payout = 1 bill = 1 movement`, bill-open, payables and cash identities all hold | present |
| One payout = one bill = one movement | yes | payout row snapshots bill/supplier/account/before-after; `CashBookStore.PostSupplierPayout` appends one `PV-0007` `money_movements` row kind `supplier_payout`, direction `out`, reference `FB-8841`, label `PV-0007 · PolyPack Ghana`; no second ledger | present; proof in `smoke-payables.mjs` and cash book day 2 Dec (`388,000.00 → 157,600.00`) |
| `Open the bill · FB-8841` | yes | `GET /payables/bills/FB-8841` is readable and returns `status: paid`, `paidMinor: 230400`, `outstandingMinor: 0` | present (contract); UI navigation deferred |
| `Open the cash book` | yes | `GET /cashbook?date=2026-12-02` shows cash out 2,304.00 and closing 1,576.00 | present (contract); UI navigation deferred |
| Permissions and refusals | no separate frame | `POST /payables/payouts` uses the payables write bridge (`Payables.Bills.Write` / `Receivables.CreditNotes.Write`) + CSRF; anonymous 401, supervisor/QA 403, malformed `400 Payout · unreadable`; repeat full bill `409 Payout · already paid`; over amount `422 Payout · exceeds bill`; locked period `409 Cash book · period locked` | present |

- **Missing:** document action buttons, print/export (UI slice). The voucher
  header time is illustrative; `postedAt` is the live clock.
- **Invented:** none. The payout is one append-only row and one cash movement;
  it never edits the bill or creates a parallel balance.
- **Divergences recorded:** fixture supplier `PolyPack Ghana` vs frame `Film
  Supply Ltd`; frame `1100` is the chart label for the named `cash` account.

## Rework this forced

- `PayablesStore.PostPayout` validates bill/open/amount/account/period before
  writing, numbers the first payout `PV-0007`, inserts the append-only payout
  snapshot and calls `CashBookStore.PostSupplierPayout`.
- `PayablesTests.Fixture_Payables_Tie_To_2100_And_Payout_Clears_One_Bill` and
  `smoke-payables.mjs` prove PV-0007, 4,602.60 payables after, 1,576.00 cash
  after, double-post refusal and the locked-period refusal.
