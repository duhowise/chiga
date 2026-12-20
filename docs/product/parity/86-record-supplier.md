# 86 Record a supplier — parity with `86 Record a supplier` (frame 13193)

**Frames:** `86 Record a supplier` (frame 13193; `designs/renders/86.png`)

**Project:** Chiga · **Slice:** W2-06 · **Scope:** design-slice plus the supplier
register contract. The form screen itself is the UI slice.

**Frame evidence:** per-frame `design.audit` + `design.assert --failOn high` on
id 12341 (page `06 Documents`); PNG `designs/renders/86.png` (2432 × 1200,
scale 2) exported and inspected 2026-12-17.
**Source:** `designs/build.py` → `build.json` → `figcraft-cli run --out
designs/nsuosika.figcraft`.
**Worker evidence:** `GET`/`POST /api/v1/tenants/:tenant/payables/suppliers` in
`src/Chiga.Worker/TenantDurableObject.cs` → `src/Chiga.Core/StockStore.cs`;
smoke `node scripts/smoke-stock.mjs`; tests `StockLedgerTests`.

## Frame own words

| Section | Frame's own words |
| --- | --- |
| Header | `Record a supplier` · `Accountant · 1 December 2026 · draft` · chip `Draft · nothing posted`; banner `On submit · PLASTIC · Plastic Ltd` |
| Supplier card | `Supplier`: `Code PLASTIC`, `Name Plastic Ltd`, `Type Film`, `State Active` |
| Actions | `Record the supplier` · `Cancel` |

## Verdict

| Section / field / action | Frame | Worker contract | Verdict |
| --- | --- | --- | --- |
| Code, name, type controls | yes | `SupplierCreateRequest` maps `code`, `name`, `type`; code is trimmed and uppercased; required, maximum lengths; duplicate code refused `409 Supplier · code exists` | present (contract) |
| State control | yes | `SupplierResponse.active` is `true` on record; `GET /payables/suppliers` returns active; a deactivate workflow is not in W2-06 | present (derived); missing deactivate action (recorded) |
| `Record the supplier` | yes | `POST /payables/suppliers` returns `201 SupplierResponse`; write bridge `Payables.Bills.Write` / `Receivables.CreditNotes.Write` + CSRF (accountant) | present (contract); UI deferred |
| `Cancel` / navigation | yes | no write; targets `17 Payables` (cancel) and `85 Record a supplier bill` in design | present (design); UI deferred |
| Supplier list | no separate frame | `GET /payables/suppliers` returns `items`, `total`, readable by owner/supervisor/accountant through documented read bridge | present (contract) |
| Permissions and refusals | no separate frame | malformed `400 Supplier · unreadable`; `422 Supplier · code required`, `name required`, `type required`, length refusals; duplicate `409 Supplier · code exists`; anonymous `401 Session · signed out`; missing CSRF 403; supervisor/owner write 403 | present |

- **Missing (recorded, owning slice):** supplier deactivate/reactivate and
  payables register (W4-03); interactive form and links (UI slice).
- **Invented:** none. Supplier code/name/type are stored once and snapshotted
  onto bills at posting.

## Rework this forced

- `StockStore.CreateSupplier` validates code/name/type, canonicalizes the code
  and refuses duplicates case-insensitively.
- `node scripts/smoke-stock.mjs` creates `PLASTIC / Plastic Ltd / Film`,
  verifies duplicate 409, supervisor/owner write 403, missing CSRF 403,
  malformed 400, and supervisor read through `Stock.GoodsReceived.Read`.

## Interactive UI (2026-12-18)

The interactive form or action for this frame is now wired in
`src/Chiga.Worker/public/screens.js` and covered by
`tests/e2e/specs/product-ui-actions.spec.mjs`; see
`docs/product/parity/product-ui-actions.md`. Earlier "UI deferred" notes in
this record describe the pre-UI contract slice only.
