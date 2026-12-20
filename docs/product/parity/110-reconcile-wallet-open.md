# 110 Reconcile wallet · MTN 0244000001 · open — parity with `110 Reconcile wallet · MTN 0244000001 · open` (frame 10194)

**Frames:** `110 Reconcile wallet · MTN 0244000001 · open` (frame 10194; `designs/renders/110.png`)

**Project:** Chiga · **Slice:** W4-01 · **Scope:** design-slice plus the open
wallet period read contract. Draft count fields and interactive controls are
the UI slice.

**Frame evidence:** per-frame `design.audit` + `design.assert --failOn high` on
id 9769 (page `06 Documents`); PNG `designs/renders/110.png` (2432 × 1432,
scale 2) exported and inspected 2026-12-17.
**Source:** `designs/build.py` → `build.json` → `figcraft-cli run --out
designs/nsuosika.figcraft`.
**Worker evidence:** `GET /api/v1/tenants/:tenant/money/reconciliations/open`
in `src/Chiga.Worker/TenantDurableObject.cs` → `src/Chiga.Core/CashBookStore.cs`;
smoke `node scripts/smoke-cashbook.mjs`; tests
`CashBookTests.Paired_Transfer_Keeps_Total_Cash_And_Refuses_Locked_Period_And_Overlap`.

## Frame own words

| Section | Frame's own words |
| --- | --- |
| Head | `Reconcile wallet · MTN 0244000001` · `MTN MoMo · 1 December 2026 · Comfort Boateng` · chip `Open · not counted` |
| Report bar | `Period` `1 Dec – 1 Dec 2026`; `Basis` `Movements as posted`; `Status` `Open · not counted` |
| Lines | `Opening float` `CONFIG-01` `—` `—` `0.00`; `MM-4471 · sale · Musah` `T-1201-A` `1,020.00` `—` `1,020.00`; `MM-4488 · sale · Kofi` `T-1201-B` `475.00` `—` `1,495.00`; foot `Closing float` `3 lines` `1,495.00` `0.00` `1,495.00` |
| Counted draft card | `Counted · GH¢`: `Counted closing` `1,483.00`; `Note` `Counted twice; 12.00 missing`; hairline; `Difference` `−12.00`; `Check 1,483.00 − 1,495.00 = −12.00` |
| Float card | `Against the target · GH¢`: `Float target` `200.00`; `Above target` `1,295.00`; `Sweep due` `1,295.00`; `Sweep document` `registered · not drawn` |
| Actions | `Lock the reconciliation` · `Open the cash book` |

## Verdict

| Section / field / action | Frame | Worker contract | Verdict |
| --- | --- | --- | --- |
| Open title, period, basis and status | yes | `GET .../reconciliations/open?accountCode=&date=` returns `title`, `periodLabel`, `basis`, `status` `open`, `statusLabel` `Open · not counted`; if a reconciliation already covers the date it returns that record instead | present (smoke opens bank 2 Dec and `MTN-02` 5 Dec) |
| Opening line and movement lines | yes | `lines[]` has `Opening float` with `CONFIG-01` (or prior reconciliation number), each movement label/reference/in/out/running balance and foot closing/line count/in/out | present: fixture momo shows `MM-4471`/`MM-4488`; smoke bank shows `TR-0001` |
| Closing float and float target | yes | `float.floatTargetMinor` 200.00, `float.closingFloatMinor` 1,495.00, `float.differenceMinor` 1,295.00 (above target/sweep due) | present |
| Sweep document | yes | `sweepDocument` is a covering transfer number if present; otherwise `sweepDocumentLabel` `registered · not drawn` | present (smoke bank with transfer uses `TR-0001`; fixture day uses `registered · not drawn`) |
| Counted closing, note and draft difference | yes | open response has no stored count (`countedClosingMinor: null`, `differenceMinor: null`); submitting `POST /money/reconciliations` with `{ countedMinor, note }` returns the open record with those fields and the exact `Check 1,483.00 − 1,495.00 = −12.00`, then `POST .../lock` locks it | present: frame's count/note are draft inputs before submit (UI slice); smoke `RC-0006` submits the same 1,483.00 / note and gets the exact check and locked difference |
| `Lock the reconciliation` | yes | `POST .../lock` locks an open record with a count; repeat `409 Reconciliation · already locked`, no count `422 Reconciliation · count required` | present (contract), UI button deferred |
| `Open the cash book` | yes | `10 Cash book` read contract exists | present (design): link targets Cash book |
| Role, session and refusals | no separate frame | read `Cash.CashBook.Read`; anonymous `401`; wrong role/CSRF `403`; missing account/date `404`/`422 Reconciliation · …` | present |

- **Missing (recorded, owning slice):** editable draft count form fields and
  navigation controls (UI slice).
- **Invented:** none. The open view is computed from the ledger without writing
  a reconciliation row; submitting creates the append-only period snapshot.
- **Rework this forced:** none in frame text/geometry; open period lines and
  float are live from the same movement ledger.

## Interactive UI (2026-12-18)

The interactive form or action for this frame is now wired in
`src/Chiga.Worker/public/screens.js` and covered by
`tests/e2e/specs/product-ui-actions.spec.mjs`; see
`docs/product/parity/product-ui-actions.md`. Earlier "UI deferred" notes in
this record describe the pre-UI contract slice only.
