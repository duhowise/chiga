# 75 Post a transfer — parity with `75 Post a transfer` (frame 14469)

**Frames:** `75 Post a transfer` (frame 14469; `designs/renders/75.png`)

**Project:** Chiga · **Slice:** W2-07 (design reference) → **W4-01** (money
implementation) · **Scope:** design-slice plus the live paired money-transfer
write contract. W2-07 records the stock-transfer sibling on frame 76; W4-01
implements the money transfer framed here.

**Frame evidence:** per-frame `design.audit` + `design.assert --failOn high` on
id 11622 (page `06 Documents`); PNG `designs/renders/75.png` (2432 × 1360,
scale 2) exported and inspected 2026-12-17.
**Source:** `designs/build.py` → `build.json` → `figcraft-cli run --out
designs/nsuosika.figcraft`.
**Worker evidence:** `POST /api/v1/tenants/:tenant/money/transfers` in
`src/Chiga.Worker/TenantDurableObject.cs` → `src/Chiga.Core/CashBookStore.cs`;
smoke `node scripts/smoke-cashbook.mjs` (`TR-0001`); tests
`CashBookTests.Paired_Transfer_Keeps_Total_Cash_And_Refuses_Locked_Period_And_Overlap`.

## Frame own words

| Section | Frame's own words |
| --- | --- |
| Header | `Post a transfer` · `Accountant · 2 December 2026 · draft` · chip `Draft · nothing posted`; banner `On submit · MTN MoMo −1,295.00 · Bank · GCB 0041 +1,295.00` |
| Movement card | `Movement · GH¢`: `From MTN MoMo`, `To Bank · GCB 0041`, `Amount 1,295.00`, `Reason above float target`, `Posted on 2 Dec 2026` |
| Money card | `Money · GH¢`: `MTN MoMo · before 1,495.00`, `MTN MoMo · after 200.00`, `Bank · after 1,295.00`, `Total cash · before 5,375.00`, `Total cash · after 5,375.00` |
| Actions | `Post transfer` · `Cancel` |

## Verdict

| Section / field / action | Frame | Worker contract | Verdict |
| --- | --- | --- | --- |
| Paired-transfer form fields | yes | `POST /money/transfers` body `{ fromAccountCode, toAccountCode, amountMinor, reason, businessDate, note? }`; response `submitLine` `On submit · MTN MoMo −1,295.00 · Bank · GCB 0041 +1,295.00` | present |
| Two legs, one movement identity | yes | `money_transfers` header `TR-0001` plus two append-only `money_movements` legs sharing `transfer_no`, opposite direction/delta and equal amount; `GET /money/transfers/:transferNo` returns both legs | present (smoke and unit test) |
| `Post transfer` / `Cancel` | yes | `201 MoneyTransferResponse`; `Cancel` returns to `10 Cash book` | present (contract); UI controls deferred |
| Money account balances and total cash | yes | `fromBeforeMinor` 1,495.00 → `fromAfterMinor` 200.00, `toAfterMinor` 1,295.00, `totalBeforeMinor` = `totalAfterMinor` 5,375.00, `cashMovedMinor` 0; `10 Cash book` on 2 Dec shows momo 200.00 and bank 1,295.00 | present: smoke proves 1,495.00 → 200.00 and 5,375.00 unchanged |
| Role and CSRF gates | no separate frame | accountant `Cash.CashBook.Write` + CSRF; owner write `403 Access · not permitted`; reads `Cash.CashBook.Read`; anonymous `401 Session · signed out` | present |
| Links | yes | `Post transfer` opens `55 Transfer · TR-0001`; `Cancel` opens `10 Cash book` | present (contract); UI navigation deferred |

- **Missing (recorded, owning slice):** interactive draft form and navigation
  (UI slice); `76 Post a stock transfer` remains the W2-07 stock sibling and
  is unchanged by W4-01.
- **Invented:** none. Money transfers share the one `money_movements` ledger
  and snapshot their balances on the `money_transfers` header.
- **Divergences recorded:** no chart account codes are rendered here (W4-06);
  frame values 1,495.00 / 1,295.00 / 200.00 / 5,375.00 all tie and are proven
  by the smoke.

## Rework this forced

- W2-07 deferred the money ledger; W4-01 implements the paired transfer on
  `money_movements`/`money_transfers` and re-proves the pairing grammar with
  `CashBookTests` and `scripts/smoke-cashbook.mjs`.

## Interactive UI (2026-12-18)

The interactive form or action for this frame is now wired in
`src/Chiga.Worker/public/screens.js` and covered by
`tests/e2e/specs/product-ui-actions.spec.mjs`; see
`docs/product/parity/product-ui-actions.md`. Earlier "UI deferred" notes in
this record describe the pre-UI contract slice only.
