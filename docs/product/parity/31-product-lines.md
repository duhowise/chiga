# 31 Product lines — parity with `31 Product lines` (frame 1834)

**Frames:** `31 Product lines` (frame 1834; `designs/renders/31.png`)

**Project:** Chiga · **Slice:** W1-02 · **Scope:** design-slice plus the
product-line grammar and product CRUD contract. W0-04 delivered the generic PWA
shell; the interactive configuration screen lands with the configuration UI
slice.

**Frame evidence:** per-frame `design.audit` + `design.assert --failOn high` on
id 1834 — score 100, 0 findings; PNG `designs/renders/31.png` (2896 × 2832,
scale 2) re-exported and inspected 2026-12-17.
**Source:** `designs/build.py` → `build.json` → `figcraft-cli run --out
designs/nsuosika.figcraft`; page `01 Owner`.
**Worker evidence:** `GET /api/v1/tenants/:tenant/configuration/product-lines` and
`GET …/product-lines/:code`; `POST`/`PUT` routes; implementation in
`src/Chiga.Worker/TenantDurableObject.cs` → `src/Chiga.Core/ProductStore.cs`;
smoke `node scripts/smoke-products.mjs`; unit tests
`ProductStoreTests`; copy audit `python3 scripts/copy-audit.py`.

## Frame sections and labels

| Section | Frame's own words |
| --- | --- |
| Page head | `Product lines · configuration` · `Unit and grammar per line` · chip `3 lines · 1 in use` |
| Table columns | `Line`, `Atomic unit`, `Units per sellable`, `Sellable volume`, `Capacity unit`, `Returnable`, `Tax rate`, `State` |
| Table rows | `Sachet` · `bag` · `30 sachets` · `15 L` · `bags/hour` · `no` · `SACHET-EXEMPT` · `in use`; `Bottled` · `carton` · `12 or 24` · `500 · 750 · 1 500 ml` · `bottles/hour` · `no` · `—` · `not configured`; `19 L dispenser` · `bottle` · `1` · `19 L` · `fills/hour` · `yes` · `—` · `not configured` |
| Table foot | `3 lines` · `1 in use` · `1 of 3` (Returnable) · `1 of 3` (Tax rate) |
| Line rules card | Label `Line rules`: `Unit of sale` `bag → carton → bottle`; `Capacity unit` `bags/hour → bottles/hour`; `Returnables` `none → crates and deposits`; `Tax` `1 part → 4 parts` |
| In production card | Label `In production`: `Runs today · sachet` `2`; `Batches` `B-0412-A · B-0412-B`; `Returnable stock` `none`; `Returnable lines carry a container deposit; the sachet line has none` |
| Actions | `Record a product line`, `Change a product line`, `Record a product`, `Open the price list`, `Open the tax rates` |

## Verdict

| Section / row / field | Frame | Worker contract | Verdict |
| --- | --- | --- | --- |
| Page head and `3 lines · 1 in use` chip | yes | `ProductLineListResponse` returns `items`, `total` and `inUse`; values are computed from configured lines and whether each line has a product | present |
| `Line` / `Atomic unit` / `Units per sellable` / `Sellable volume` / `Returnable` | yes | each configured line exposes `code`, `label`, `atomicUnit`, `unitsPerSellable`, `unitVolumeMl`, derived `sellableVolumeMl` and `returnable`; `ProductLineStore` validates the grammar and rejects overflow | present |
| `Capacity unit` | yes | derived from the line code: `sachet → bags/hour`, `bottled → bottles/hour`, `dispenser19l → fills/hour`; no stored capacity column | present (derived) |
| `Tax rate` | yes | `taxRateCode` is resolved from the first product on the line carrying a tax-rate code, otherwise `null` (rendered `—`); tax-rate registration is W1-03 | present (contract); rate catalogue deferred to W1-03 |
| `State` | yes | `state` is `in use` when the line has at least one product, otherwise `not configured` | present |
| Configured `Sachet` row | yes | onboarding seeds `sachet` with `bag`, 30 × 500 ml = 15 L, `bags/hour`, non-returnable; the smoke proves the seeded product puts the line `in use` | present |
| Unconfigured `Bottled` / `19 L dispenser` rows | yes | known codes, labels and derived capacity units are declared by `ProductLineStore.KnownLines`/`CapacityUnits`; the API lists configured lines, and the screen draws the known unconfigured placeholders until each is configured | present (design); placeholder rendering belongs to the configuration UI slice |
| `Line rules` card | yes | the four rules are the product-line contract: atomic unit grammar, derived capacity unit, returnable flag and per-product tax rate; no second rules table is stored | present (design/domain) |
| `In production` card | yes | `Runs today · sachet` / `Batches` are production facts read by `06 Production run`, not product-line configuration; returnable stock `none` and `Returnable lines carry a container deposit; the sachet line has none` state the sachet line's position and point at the returnable ledger (`Returnables · customer deposits`, R-46) | present (design); production counts are read from `06 Production run` |
| `Record a product line` / `Change a product line` / `Record a product` actions | yes | `POST /configuration/product-lines`, `PUT /configuration/product-lines/:code` and `POST /configuration/products`; gated by `Configuration.ProductLines.Write` / `Configuration.Products.Write` | present (contract) |
| `Open the price list` / `Open the tax rates` actions | yes | link targets are drawn in the design; their screens and routes belong to W1-03 | present (design); W1-03 deferred |
| Permissions, CSRF and refusals | yes | reads need `Configuration.ProductLines.Read`, writes need `…ProductLines.Write` + `X-CSRF-Token`; refusals are `Product line · code required`, `code invalid`, `code exists`, `atomic unit required`, `atomic unit too long`, `units invalid`, `unit volume invalid`, `volume overflow`, `in use`, `not found`, `unreadable` | present |

- **Missing:** none at the W1-02 contract/design scope. The interactive
  configuration screen and W1-03 price-list/tax-rate screens are deferred.
- **Invented:** none; `capacityUnit`, `label` and `state` are derived
  presentation fields, not a second ledger or stored duplicate.

## Rework this forced

- `ProductLineStore` derives `sellableVolumeMl` and `capacityUnit` from the
  grammar; capacity unit matches the frame's line-specific words
  (`bags/hour`, `bottles/hour`, `fills/hour`) without adding a stored column.
- `ProductLineStore.Update` refuses a grammar change whose sellable volume would
  stop matching any existing product (`Product line · in use`), while allowing a
  rebalanced grammar that keeps the same sellable volume and allowing changes to
  an unconfigured line.
- `ProductStore`/`ProductLineStore` expose `taxRateCode` on products and
  resolve it through the line for the list; W1-03 owns the tax-rate catalogue
  and any existence validation.
- W1-02 added 19 design verification identities (311 total) covering the eight
  columns, three rows, footer counts, four rules, 25 form controls/actions,
  two three-line form samples and page placement; frame geometry and text did
  not change; `31.png`, `96.png`, `97.png` and `98.png` were re-exported at
  scale 2 and inspected 2026-12-17.
