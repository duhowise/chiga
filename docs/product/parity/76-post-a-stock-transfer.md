# 76 Post a stock transfer — parity with `76 Post a stock transfer` (frame 13699)

**Frames:** `76 Post a stock transfer` (frame 13699; `designs/renders/76.png`)

**Project:** Chiga · **Slice:** W2-07, re-audited in W4-01 · **Scope:**
design-slice plus stock custody transfers: paired movements, before/after
custody, totals unchanged and no negative stock. W4-01 implements the money
sibling on `75`/`55`; stock transfer `76` and its contract are unchanged. The
interactive screen is the UI slice.

**Frame evidence:** per-frame `design.audit` + `design.assert --failOn high` on
id 11687 (page `06 Documents`); PNG `designs/renders/76.png` (2432 × 1360,
scale 2) exported and inspected 2026-12-17.
**Source:** `designs/build.py` → `build.json` → `figcraft-cli run --out
designs/nsuosika.figcraft`.
**Worker evidence:** `GET`/`POST /api/v1/tenants/:tenant/stock/transfers` in
`src/Chiga.Worker/TenantDurableObject.cs` → `src/Chiga.Core/StockStore.cs`;
smoke `node scripts/smoke-stock-count.mjs`; tests `StockCountTransferTests`.

## Frame own words

| Section | Frame's own words |
| --- | --- |
| Header | `Post a stock transfer` · `Supervisor · 1 December 2026 · draft` · chip `Draft · nothing posted`; banner `On submit · depot −30 bags · quarantine +30 bags` |
| Transfer card | `Transfer · bags`: `Item Finished goods · B-0412-B`, `From depot`, `To quarantine`, `Quantity 30 bags`, `Reason Transfer out`, `Posted on 1 Dec 2026` |
| Custody card | `Custody · bags`: `depot · before 473`, `depot · after 443`, `quarantine · after 30`, `Batch total · before 473`, `Batch total · after 473` |
| Actions | `Post transfer` · `Cancel` |

## Verdict

| Section / field / action | Frame | Worker contract | Verdict |
| --- | --- | --- | --- |
| Transfer controls | yes | `StockTransferCreateRequest` maps `Business date`, `ItemKind`, `Item`, `Lot` (batch for finished), `FromLocation`, `ToLocation`, `Quantity`, `Reason`; locations are `depot` or `quarantine` | present (contract) |
| Custody before/after and batch total | yes | `StockTransferResponse` returns `fromBefore`, `fromAfter`, `toBefore`, `toAfter`, `totalBefore`, `totalAfter`, unit, quantity, lot cost and currency; `30 bags` gives `473 → 443` depot, `0 → 30` quarantine and total `473 → 473` | present (contract) |
| Two paired movement legs | yes | each transfer writes exactly two append-only `stock_movements` with the same `ref_type: stock_transfer`, `ref_no`, occurred time and unit cost: outbound `−30` at depot (`transfer_out`), inbound `+30` at quarantine (`transfer_in`); `GET /stock/transfers[?date=]` reconstructs the pair | present |
| Stock position custody lanes | yes | `GetPosition` reads finished custody movements and returns `custody.depotBags`, `onVehicleBags`, `quarantineBags`; after the frame transfer depot is `473`, quarantine `30`, on vehicle `0`, while the B-0412-B row reports `depot + quarantine` with total `473` bags and value unchanged | present |
| Material transfers | no separate frame | the same contract supports material lots (`itemKind: material`, kg) with lot-cost inheritance; material day excludes transfer rows because both legs are in the store pair and net to zero | present (backend) |
| `Post transfer` | yes | `POST /stock/transfers` write bridge `Stock.Transfers.Write` / `Stock.GoodsReceived.Write` / `Stock.MaterialIssues.Write` + CSRF returns `201 StockTransferResponse`; sequential `ST-0001` document number; append-only transfer table | present (contract); UI deferred |
| `Cancel` | yes | navigation targets `18 Stock position`; no write | present (design); UI deferred |
| No negative stock and refusals | no separate frame | `fromBefore < quantity` is refused `422 Stock transfer · insufficient stock`; same location `422 Stock transfer · locations invalid`; invalid location `422 Stock transfer · location invalid`; unknown batch `422 Stock transfer · batch not found`; missing lot cost `422 Stock transfer · lot cost required`; malformed `400 Stock transfer · unreadable`; owner/accountant write 403; missing CSRF 403; anonymous 401 | present |

- **Missing (recorded, owning slice):** interactive transfer form and
  navigation (UI slice); money transfer is W4-01 (frame 75).
- **Invented:** none. A transfer only changes custody location; the batch or
  lot total and cost stay unchanged, and the two legs are the document's own
  movement pair with no second ledger.

## Rework this forced

- `StockStore.RecordTransfer` validates locations, item kind, quantity, lot or
  batch cost, checks available custody at the source, creates the append-only
  transfer document and calls `InsertMovement` twice with opposite deltas and
  running balances.
- `StockStore.FinishedCustody` and `GetPosition` separate physical depot and
  quarantine custody from allocation disposition; `GetPosition` includes
  `depot + quarantine` split rows while preserving the batch total.
- `node scripts/smoke-stock-count.mjs` proves `B-0412-B` `ST-0001` with
  `473 → 443` depot and `0 → 30` quarantine, totals `473 → 473`, position
  custody `473`/`0`/`30` after the count adjustment, and a `444`-bag shortage
  refused with no transfer written.

## Interactive UI (2026-12-18)

The interactive form or action for this frame is now wired in
`src/Chiga.Worker/public/screens.js` and covered by
`tests/e2e/specs/product-ui-actions.spec.mjs`; see
`docs/product/parity/product-ui-actions.md`. Earlier "UI deferred" notes in
this record describe the pre-UI contract slice only.
