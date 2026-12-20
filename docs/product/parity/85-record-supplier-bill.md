# 85 Record a supplier bill — parity with `85 Record a supplier bill` (frame 13055)

**Frames:** `85 Record a supplier bill` (frame 13055; `designs/renders/85.png`)

**Project:** Chiga · **Slice:** W2-06, completed in W4-03 · **Scope:** design-slice
plus the supplier bill write contract and derived 2100 payables posting. The form
screen itself is the UI slice.

**Frame evidence:** per-frame `design.audit` + `design.assert --failOn high` on
id 12203 (page `06 Documents`); PNG `designs/renders/85.png` (2432 × 2032,
scale 2) exported and inspected 2026-12-17.
**Source:** `designs/build.py` → `build.json` → `figcraft-cli run --out
designs/nsuosika.figcraft`.
**Worker evidence:** `POST /api/v1/tenants/:tenant/payables/bills` and
`GET /api/v1/tenants/:tenant/payables/suppliers` and
`GET /api/v1/tenants/:tenant/stock/goods-received` in
`src/Chiga.Worker/TenantDurableObject.cs` → `src/Chiga.Core/StockStore.cs`;
smoke `node scripts/smoke-stock.mjs`; tests `StockLedgerTests`.

## Frame own words

| Section | Frame's own words |
| --- | --- |
| Header | `Record a supplier bill` · `Accountant · 1 December 2026 · draft` · chip `Draft · nothing posted`; banner `On submit · FB-8907 · 2,304.00` |
| Bill card | `Document FB-8907`, `Supplier Plastic Ltd`, `Goods received GR-0001`, `Supplier invoice INV-8841`, `Description Film delivery`, `Issued 1 Dec 2026`, `Due 10 Jan 2027`, `Basis Actual`, `Service from 1 Dec 2026`, `Service to 31 Dec 2026`, `Currency GHS` |
| Lines card | `Add line`; columns `Item`, `Cost kind`, `Lot`, `Qty`, `Unit`, `Unit price`, `Tax`, `Value`; row `Film`, `film`, `FL-2026-119`, `32.0`, `kg`, `72.00`, `0.00`, `2,304.00`; footer `1 line` · `32.0 kg` · `0.00` · `2,304.00` |
| Summary card | `Lines 1`, `Net 2,304.00`, `Tax 0.00`, `Bill total 2,304.00`, `To 2100 payables 2,304.00`, `Service period 1 Dec 2026 – 31 Dec 2026` |
| Actions | `Record the bill` · `Cancel` |

## Verdict

| Section / field / action | Frame | Worker contract | Verdict |
| --- | --- | --- | --- |
| Bill header controls | yes | `SupplierBillCreateRequest` maps `Document → docNo`, `Supplier → supplierCode`, `Goods received → goodsReceivedDocNo`, `Supplier invoice → supplierInvoiceNo`, `Description → description`, `Issued → issuedDate`, `Due → dueDate`, `Basis → basis` (`actual`/`estimated`), `Service from/to → serviceFrom/ServiceTo`, `Currency → currency` | present (contract) |
| Lines controls | yes | `lines[]` carries `item`, `costKind`, `lot`, `quantity`, `unit`, `unitPriceMinor`, `taxMinor`, `currency`; derived `netMinor = quantity × unitPriceMinor` and `valueMinor = net + tax` | present (contract) |
| Summary and banner arithmetic | yes | response totals sum line net, tax and value; 32.0 × 72.00 = 2,304.00 and total 2,304.00; service period validates order (`period inverted`) | present (contract) |
| `Record the bill` | yes | `POST /payables/bills` returns `201 SupplierBillResponse`, status `open`; write bridge `Payables.Bills.Write` / `Receivables.CreditNotes.Write` + CSRF (accountant) | present (contract); UI deferred |
| `Add line` / `Remove` | yes | complete ordered `lines` array is posted; no separate line endpoint | present (design); UI deferred |
| Supplier and goods-received selects | yes | `GET /payables/suppliers` and `GET /stock/goods-received` are readable through documented bridges; posted bill validates required supplier/link match | present (contract) |
| `Cancel` / navigation | yes | no write; targets `17 Payables` in design | present (design); UI deferred |
| Payables register posting to 2100 | yes | W4-03: a posted bill appears in `GET /payables/register` at its total, ties to account 2100 (`Check · bills = 2100`) and can be cleared by `POST /payables/payouts`; bill status derives `open`/`partially_paid`/`paid` from payouts | present (contract); interactive form/payout UI deferred |
| Permissions and refusals | no separate frame | malformed `400 Supplier bill · unreadable`; duplicate `409 Supplier bill · document exists`; `422 Supplier bill · supplier not found`, `goods received not found`, `supplier mismatch`, `due before issue`, `basis invalid`, `period inverted`, line refusals; owner/supervisor cannot write | present |

- **Missing (recorded, owning slice):** interactive form and controls (UI
  slice). 2100 payables register and payout clearing are delivered in W4-03.
- **Invented:** none. `costKind` is stored as supplied text; tax is explicit per
  line and never inferred from a global rate; the bill snapshots supplier name.

## Rework this forced

- `StockStore.RecordBill` validates supplier/link/date/basis/service period and
  each line, then writes the bill header and ordered lines atomically; no
  duplicate bill number is allowed.
- `node scripts/smoke-stock.mjs` exercises `FB-8841` for 32.0 kg at 72.00,
  role/CSRF/malformed refusals, unknown supplier, due-before-issue, duplicate,
  and verifies the resulting 2,304.00 net/total and linked lot evidence.

## Interactive UI (2026-12-18)

The interactive form or action for this frame is now wired in
`src/Chiga.Worker/public/screens.js` and covered by
`tests/e2e/specs/product-ui-actions.spec.mjs`; see
`docs/product/parity/product-ui-actions.md`. Earlier "UI deferred" notes in
this record describe the pre-UI contract slice only.
