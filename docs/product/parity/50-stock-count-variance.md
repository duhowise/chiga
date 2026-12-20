# 50 Stock count · SC-0002 · variance — parity with `50 Stock count · SC-0002 · variance` (frame 10202)

**Frames:** `50 Stock count · SC-0002 · variance` (frame 10202; `designs/renders/50.png`)

**Project:** Chiga · **Slice:** W2-07 · **Scope:** design-slice plus the
variance state of a stock count: reason, difference check and append-only
adjustment. The interactive screen is the UI slice.

**Frame evidence:** per-frame `design.audit` + `design.assert --failOn high` on
id 9425 (page `06 Documents`); PNG `designs/renders/50.png` (2432 × 1464,
scale 2) exported and inspected 2026-12-17.
**Source:** `designs/build.py` → `build.json` → `figcraft-cli run --out
designs/nsuosika.figcraft`.
**Worker evidence:** `GET`/`POST /api/v1/tenants/:tenant/stock/counts` and
`GET /api/v1/tenants/:tenant/stock/counts/:docNo` in
`src/Chiga.Worker/TenantDurableObject.cs` → `src/Chiga.Core/StockStore.cs`;
smoke `node scripts/smoke-stock-count.mjs`; tests `StockCountTransferTests`.

## Frame own words

| Section | Frame's own words |
| --- | --- |
| Header | `Stock count · SC-0002` · `Store and depot · closing count · 1 December 2026` · chip `Re-count 19:12 · Yaw Mensah` |
| Report bar | `Count` `SC-0002 · closing count`; `Scope` `store + depot`; `Variance` `1 line · film` |
| Table | columns `Item`, `Lot / batch`, `Book`, `Counted`, `Variance`, `Value`; loop rows with `Film FL-2026-118 17.5 kg 17.0 kg −0.5 kg 1,224.00`; foot `5 lines` · `2 batches · 2 lots` · `0.0` · `4,207.40` |
| Checks | `Check · counted 4,207.40 ≠ position 4,243.40` → `(36.00)`; `Check · counted bags = depot finished goods` → `503` |
| Actions | `Post the count and adjust` · `Count again` |

## Verdict

| Section / field / action | Frame | Worker contract | Verdict |
| --- | --- | --- | --- |
| Variance rows and totals | yes | `StockCountLineResponse.variance = counted − book`; the film line is `−0.5 kg`, value `1,224.00`; totals return counted `4,207.40`, book `4,243.40` and variance `−36.00` minor | present (contract) |
| Variance line count | yes | `totals.varianceLines` counts lines with non-zero variance (`1`), and `totals.varianceValueMinor` is counted minus book | present |
| Mismatch check | yes | `checks[]` returns `Check · counted 4,207.40 ≠ position 4,243.40` with value `(36.00)` and `holds: false`; the stored count re-reads the same pre-adjustment comparison | present |
| Finished-bags check | yes | `Check · counted bags = depot finished goods` remains holding at `503` while film only is short | present |
| Reason for a variance | yes | a count that adjusts an existing book with a non-zero variance and no `note` is refused `422 Stock count · reason required`; an opening count (no prior book history) is exempt | present (backend; the frame has no separate reason field) |
| `Post the count and adjust` | yes | the accepted `POST /stock/counts` writes the count document/lines and one append-only `adjustment_count` movement per non-zero variance (`48 → 47.5 kg`, delta `−0.5`, cost `7,200`); stock position changes to `4,207.40` and `18.0 kg` film | present (contract); UI deferred |
| `Count again` | yes | links to `44 Stock count · SC-0002`; the read surface exists | present (design); UI deferred |
| Append-only and refusals | no separate frame | `stock_counts` and `stock_count_lines` reject update/delete by trigger; `stock_movements` rejects rewrite; duplicate count 409; malformed 400; missing count 404; owner/accountant write 403; missing CSRF 403 | present |

- **Missing (recorded, owning slice):** interactive re-count screen and
  navigation (UI slice); the reason is carried in the request `note` rather
  than a new drawn control.
- **Invented:** none. The variance document is immutable and never rewritten;
  a correction is a new count document and a new adjustment movement.

## Rework this forced

- `StockStore.RecordStockCount` requires a note when any line with existing
  history has a non-zero variance (`422 Stock count · reason required`), then
  posts the delta (`counted − book`) with `unit_cost_minor` inherited from the
  lot.
- `GetPosition` includes zero-quantity lots with history, so the empty salt
  shelf stays visible, while raw lot count/value uses positive lots only.
- `node scripts/smoke-stock-count.mjs` proves the no-reason refusal, the
  `SC-0003` variance count, `(36.00)` mismatch check, adjusted position
  `4,207.40`/`18.0 kg`, and append-only count triggers.

## Interactive UI (2026-12-18)

The interactive form or action for this frame is now wired in
`src/Chiga.Worker/public/screens.js` and covered by
`tests/e2e/specs/product-ui-actions.spec.mjs`; see
`docs/product/parity/product-ui-actions.md`. Earlier "UI deferred" notes in
this record describe the pre-UI contract slice only.
