# 84 Record goods received — parity with `84 Record goods received` (frame 12662)

**Frames:** `84 Record goods received` (frame 12662; `designs/renders/84.png`)

**Project:** Chiga · **Slice:** W2-06 · **Scope:** design-slice plus the goods
received write contract. The form screen itself is the UI slice; every editable
field and line cell maps to `GoodsReceivedCreateRequest`.

**Frame evidence:** per-frame `design.audit` + `design.assert --failOn high` on
id 12091 (page `06 Documents`); PNG `designs/renders/84.png` (2432 × 1832,
scale 2) exported and inspected 2026-12-17.
**Source:** `designs/build.py` → `build.json` → `figcraft-cli run --out
designs/nsuosika.figcraft`.
**Worker evidence:** `POST /api/v1/tenants/:tenant/stock/goods-received`
(`Stock.GoodsReceived.Write` + CSRF) and `GET /payables/suppliers` in
`src/Chiga.Worker/TenantDurableObject.cs` → `src/Chiga.Core/StockStore.cs`;
smoke `node scripts/smoke-stock.mjs`; tests `StockLedgerTests`.

## Frame own words

| Section | Frame's own words |
| --- | --- |
| Header | `Record goods received` · `Supervisor · 1 December 2026 · draft` · chip `Draft · nothing posted`; banner `On submit · GR-0001 · 32.0 kg film · 2,304.00` |
| Delivery card | `Document GR-0001`, `Business date 1 Dec 2026`, `Supplier Plastic Ltd`, `Delivery note DN-PLASTIC-01`, `Bill reference FB-8841`, `Received by Yaw Mensah`, `Location depot` |
| Lines card | `Add line`; columns `Material code`, `Description`, `Lot`, `Quantity`, `Unit`, `Unit cost`, `Value`; row `FILM-500`, `Film`, `FL-2026-119`, `32.0`, `kg`, `72.00`, `2,304.00`; footer `1 line` · `32.0 kg` · `2,304.00` |
| Summary card | `Lines 1`, `Quantity 32.0 kg`, `Value 2,304.00`, `Currency GHS`, `Supplier Plastic Ltd` |
| Actions | `Record the delivery` · `Cancel` |

## Verdict

| Section / field / action | Frame | Worker contract | Verdict |
| --- | --- | --- | --- |
| Delivery controls | yes | `GoodsReceivedCreateRequest` maps `Document → docNo`, `Business date → businessDate`, `Supplier → supplierCode` (validated against suppliers), `Delivery note → deliveryNote`, `Bill reference → billRef`, `Received by → receivedBy`, `Location → location` (`depot`/`quarantine`) | present (contract) |
| Lines controls | yes | `lines[]` carries `materialCode`, `description`, `lot`, `quantity`, `unit`, `unitCostMinor`, `currency`; derived `valueMinor` and `seq`; at least one line, positive quantity, non-negative unit cost | present (contract) |
| Summary and banner arithmetic | yes | response returns `linesCount`, `totalQuantity`, `totalValueMinor`; draft 1 line / 32.0 kg / 2,304.00 is the request line's own derivation | present (contract) |
| `Record the delivery` | yes | `POST /stock/goods-received` returns `201 GoodsReceivedResponse`; writes the header, lines and append-only store movement at lot cost; duplicate refused `409 Goods received · document exists` | present (contract); UI deferred |
| `Add line` / `Remove` | yes | the API accepts the complete ordered `lines` array; client-side add/remove has no separate endpoint | present (design); UI deferred |
| Supplier select source | yes | `GET /payables/suppliers` is readable through the documented read bridge (`Reporting.Payables.Read` / `Receivables.Debtors.Read` / `Stock.GoodsReceived.Read`) | present (contract) |
| `Cancel` | yes | no write; navigation targets `20 Goods received` | present (design); UI deferred |
| Permissions, CSRF and refusals | no separate frame | `Stock.GoodsReceived.Write` + CSRF (supervisor); owner/accountant 403; anonymous 401 `Session · signed out`; missing CSRF 403 `Access · not permitted`; malformed `400 Goods received · unreadable`; supplier `422 Goods received · supplier not found`; location `422 Goods received · location invalid`; line refusals | present |

- **Missing (recorded, owning slice):** interactive form, controls and live
  draft arithmetic (UI slice); supplier select options UI.
- **Invented:** none. The form has no hidden second ledger: recording posts the
  store movement and returns the same document read by `46`.

## Rework this forced

- `StockStore.RecordGoodsReceived` canonicalizes supplier code, validates the
  store location, rounds each line value once, inserts header/lines and posts
  the `purchase_in` store movement with running `on_hand_before/after`.
- `node scripts/smoke-stock.mjs` exercises `GR-0001` 32.0 kg at 72.00 →
  `2,304.00`, duplicate 409, unknown supplier 422, malformed 400, missing CSRF
  403 and role refusals.

## Interactive UI (2026-12-18)

The interactive form or action for this frame is now wired in
`src/Chiga.Worker/public/screens.js` and covered by
`tests/e2e/specs/product-ui-actions.spec.mjs`; see
`docs/product/parity/product-ui-actions.md`. Earlier "UI deferred" notes in
this record describe the pre-UI contract slice only.
