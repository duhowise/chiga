# 30 Post a payout — parity with `30 Post a payout` (frame 10608)

**Frames:** `30 Post a payout` (frame 10608; `designs/renders/30.png`)

**Project:** Chiga · **Slice:** W4-03 · **Scope:** design-slice plus the live
payout write contract. The interactive draft form is the UI slice.

**Frame evidence:** per-frame `design.audit` + `design.assert --failOn high` on
id 9021 (page `06 Documents`); PNG `designs/renders/30.png` (2432 × 1248,
scale 2; frame 1216 × 624) exported and inspected 2026-12-18.
**Source:** `designs/build.py` → `build.json` → `figcraft-cli run --out
designs/nsuosika.figcraft`.
**Worker evidence:** `POST /payables/payouts` backed by
`src/Chiga.Core/PayablesStore.cs`; smoke `node scripts/smoke-payables.mjs`;
tests `PayablesTests`.

## Frame own words

| Section | Frame's own words |
| --- | --- |
| Head and banner | `Post a payout` · `Accountant · 2 December 2026 · draft` · `Draft · nothing posted`; `DRAFT` · `On submit · 2100 −2,304.00 · 1100 −2,304.00` |
| Payment card | `Payment · GH¢`: `Bill` `FB-8841 · Film Supply`; `Due` `10 Jan 2027`; `Open on the bill` `2,304.00`; `Amount` `2,304.00`; `Reference` `PV-0007`; `Paid on` `2 Dec 2026`; `Account` `1100 cash on hand` |
| Source card | `Source · GH¢`: `Balance` `3,880.00`; `Balance · after this payout` `1,576.00`; `2100 payables · after` `4,602.60` |
| Actions | `Post payout · PV-0007` → `29 Payment voucher · PV-0007`; `Cancel` → `10 Cash book` |

## Verdict

| Section / field / action | Frame | Worker contract | Verdict |
| --- | --- | --- | --- |
| Form fields | yes | `PayoutPostRequest` maps `Bill → billDocNo`, `Amount → amountMinor`, `Account → accountCode`, `Paid on → businessDate`, `Reference/Voucher → voucherNo`, optional note; open amount and due are derived from the selected bill | present (contract); draft form UI deferred |
| Banner arithmetic | yes | response `submitLine: On submit · 2100 −2,304.00 · 1100 −2,304.00`; bill open 2,304.00 and amount 2,304.00 are the bill's own balance | present |
| Source card | yes | `cashBeforeMinor: 388000`, `cashAfterMinor: 157600`, `payablesAfterMinor: 460260`, all derived from the cash book and open bills | present |
| `Post payout · PV-0007` | yes | `POST /payables/payouts` returns `201 PayoutResponse` with `voucherNo: PV-0007`; account/period validated before writing; writes append-only payout and one cash movement; repeat paid bill `409 Payout · already paid`, over amount `422 Payout · exceeds bill` | present (contract); button UI deferred |
| `Cancel` | yes | no write; targets `10 Cash book` | present (design); UI deferred |
| Permissions, CSRF and refusals | no separate frame | accountant bridge `Receivables.CreditNotes.Write` / owner `Payables.Bills.Write` + CSRF; missing CSRF/wrong role `403 Access · not permitted`; malformed `400 Payout · unreadable`; locked period `409 Cash book · period locked`; missing bill `404 Supplier bill · not found`; bad account `422 Payout · account not found` | present |

- **Missing:** editable draft form and controls, Cancel navigation (UI slice);
  frame's illustrative reference is the server-issued `PV-0007`.
- **Invented:** none. The form posts one payout against one bill and one cash
  movement; no hidden account balance is stored.
- **Divergences recorded:** canonical fixture supplier FB-8841 is `PolyPack
  Ghana`, not the frame's `Film Supply Ltd`; `1100 cash on hand` maps to the
  named `cash` account.

## Rework this forced

- `PayablesStore.PostPayout` and `CashBookStore.PostSupplierPayout` implement
  the contract; `smoke-payables.mjs` proves malformed/no-CSRF/supervisor,
  `PV-0007`, payables 4,602.60, cash 1,576.00, double-post and locked-period
  refusals.
