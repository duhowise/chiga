# 96–98 Product forms — parity with `96 Record a product line` (frame 13119) and `97 Change a product line` (frame 13166) and `98 Record a product` (frame 13217)

**Frames:** `96 Record a product line` (frame 13119; `designs/renders/96.png`) · `97 Change a product line` (frame 13166; `designs/renders/97.png`) · `98 Record a product` (frame 13217; `designs/renders/98.png`)

**Project:** Chiga · **Slice:** W1-02 · **Scope:** design-slice plus the
product-line and product form contracts. W0-04 delivered the generic PWA
shell; the interactive forms land with the configuration UI slice.

**Frame evidence:** per-frame `design.audit` + `design.assert --failOn high` on
ids 13119, 13166, 13217 — score 100, 0 findings; PNGs `designs/renders/96.png`
(2432 × 1312), `97.png` (2432 × 1368), `98.png` (2432 × 1312), all scale 2,
re-exported and inspected 2026-12-17.
**Source:** `designs/build.py` → `build.json` → `figcraft-cli run --out
designs/nsuosika.figcraft`; page `06 Documents`.
**Worker evidence:** `POST /configuration/product-lines`,
`PUT /configuration/product-lines/:code`, `POST /configuration/products` and
`PUT /configuration/products/:sku` in `src/Chiga.Worker/TenantDurableObject.cs`
→ `src/Chiga.Core/ProductStore.cs`; smoke `node scripts/smoke-products.mjs`;
unit tests `ProductStoreTests`; copy audit `python3 scripts/copy-audit.py`.

## Frame sections and labels

| Frame | Frame's own words |
| --- | --- |
| `96 Record a product line` | Page head `Record a product line` · `Owner · 1 December 2026 · draft`; chip `Draft · nothing posted`; banner `DRAFT` `On submit · bottled · carton · 12 L`; card `Product line`; fields `Code` `Bottled`, `Atomic unit` `carton`, `Units per sellable` `24`, `Unit volume` `500 ml`, `Sellable volume` `12 L`, `Returnable` `No`; actions `Record the product line`, `Cancel` |
| `97 Change a product line` | Page head `Change a product line` · `Owner · 1 December 2026 · draft`; chip `Draft · nothing changed`; banner `DRAFT` `On submit · sachet · bag · 15 L`; card `Product line`; fields `Line` `Sachet`, `Code` `sachet`, `Atomic unit` `bag`, `Units per sellable` `30`, `Unit volume` `500 ml`, `Sellable volume` `15 L`, `Returnable` `No`; actions `Change the line`, `Cancel` |
| `98 Record a product` | Page head `Record a product` · `Owner · 1 December 2026 · draft`; chip `Draft · nothing posted`; banner `DRAFT` `On submit · SACHET-500 · Sachet 500 ml`; card `Product`; fields `Product line` `Sachet`, `SKU` `SACHET-500`, `Name` `Sachet 500 ml`, `Volume` `15000 ml`, `Shelf life days` `90`, `Tax rate` `SACHET-EXEMPT`; actions `Record the product`, `Cancel` |

## Verdict

| Frame / field / action | Frame | Worker contract | Verdict |
| --- | --- | --- | --- |
| 96 `Code` | yes | `ProductLineCreateRequest.code` is one of `sachet`, `bottled`, `dispenser19l`; blank `422 Product line · code required`, unknown `422 Product line · code invalid`, duplicate `409 Product line · code exists`; code is immutable after create | present |
| 96 `Atomic unit` | yes | `atomicUnit` trimmed, required and max 32 (`Product line · atomic unit required`, `Product line · atomic unit too long`) | present |
| 96 `Units per sellable` / `Unit volume` | yes | positive integers; zero/negative refused (`Product line · units invalid`, `Product line · unit volume invalid`); overflow refused (`Product line · volume overflow`) | present |
| 96 `Sellable volume` | yes | derived as `unitsPerSellable × unitVolumeMl` (24 × 500 = 12000 ml = 12 L); never accepted as a separate stored field | present (derived) |
| 96 `Returnable` | yes | boolean `returnable`; stored on the line and surfaced in the list | present |
| 96 `Record the product line` / `Cancel` | yes | `POST /configuration/product-lines` returns `201 ProductLineResponse`; `Cancel` is wizard navigation and belongs to the configuration UI slice | present (contract); UI deferred |
| 97 `Line` select | yes | `GET /configuration/product-lines` supplies configured lines; the selected line's `code` is the immutable identifier | present (contract); option rendering deferred |
| 97 `Code` (read-only) | yes | update has no code field; `PUT /configuration/product-lines/:code` cannot rewrite the code | present |
| 97 `Atomic unit` / `Units per sellable` / `Unit volume` / `Returnable` | yes | `ProductLineUpdateRequest` updates the grammar after validation; a change that no longer matches a product's sellable volume is refused `422 Product line · in use`; a rebalanced grammar with the same volume is accepted | present |
| 97 `Sellable volume` | yes | recomputed from the updated grammar and returned as `sellableVolumeMl`; the frame's sample 30 × 500 ml = 15 L | present (derived) |
| 97 `Change the line` / `Cancel` | yes | `PUT /configuration/product-lines/:code` returns `200 ProductLineResponse`; `Cancel` is UI navigation | present (contract); UI deferred |
| 98 `Product line` | yes | `ProductCreateRequest.lineCode` must name a configured line; blank `422 Product · product line required`, absent `404 Product · line not found` | present |
| 98 `SKU` | yes | required, trimmed, max 64 (`Product · SKU required`, `Product · SKU too long`); immutable after create; duplicate `409 Product · SKU exists` | present |
| 98 `Name` | yes | required, trimmed, max 200 (`Product · name required`, `Product · name too long`) | present |
| 98 `Volume` | yes | must equal the selected line's sellable volume; mismatch `422 Product · volume mismatch`; the sample `15000 ml` equals sachet 30 × 500 ml | present |
| 98 `Shelf life days` | yes | positive integer (`Product · shelf life invalid`) | present |
| 98 `Tax rate` | yes | optional `taxRateCode` max 64, returned on the product and resolved through the line in the list; blank means no tax rate. Tax-rate catalogue and existence validation arrive in W1-03 | present (contract); rate catalogue deferred to W1-03 |
| 98 `Record the product` / `Cancel` | yes | `POST /configuration/products` returns `201 ProductResponse`; `Cancel` is UI navigation | present (contract); UI deferred |
| Draft banner and chips | yes | forms are drafts until submit; the API writes only on submit and has no draft table | present (design); UI deferred |
| Permissions, CSRF and refusals | yes | reads need `Configuration.ProductLines.Read` / `Configuration.Products.Read`; writes need the matching `.Write` permission and `X-CSRF-Token`; anonymous `401 Session · signed out`; missing CSRF `403 Access · not permitted`; malformed bodies `400 Product line · unreadable` / `400 Product · unreadable` | present |

- **Missing:** none at the W1-02 contract/design scope. Interactive forms and
  draft banners belong to the configuration UI slice; the W1-03 tax-rate
  catalogue supplies the `Tax rate` select options and existence validation.
- **Invented:** none; no draft table or extra form control was added.

## Rework this forced

- W1-02 added 19 design verification identities in total (311 overall),
  including exact 96/97/98 control and action lists, 25 form controls/actions,
  derived volume samples (24 × 500 = 12 L; 30 × 500 = 15 L), product sample
  15000 ml and page placement. Frame geometry and text did not change; all
  three renders were re-exported at scale 2 and inspected 2026-12-17.
- `ProductStore` validates the product against the line's current sellable
  volume on both create and update, keeps SKU and line immutable, and exposes
  the optional tax-rate code without inventing a tax-rate ledger in W1-02.
- `ProductLineStore.Update` re-checks every product on the line before writing a
  grammar change, so the form's refusal is proved in the core and not only in
  the UI.
