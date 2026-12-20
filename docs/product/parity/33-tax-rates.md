# 33 Tax rates — parity with `33 Tax rates` (frame 2804)

**Frames:** `33 Tax rates` (frame 2804; `designs/renders/33.png`)

**Project:** Chiga · **Slice:** W1-03 · **Scope:** design-slice plus the
effective-dated tax-rate and ordered-parts contract. W0-04 delivered the
generic PWA shell; the interactive configuration screen lands with the
configuration UI slice.

**Frame evidence:** per-frame `design.audit` + `design.assert --failOn high` on
id 2804 — score 100, 0 findings; PNG `designs/renders/33.png` (2896 × 2992,
scale 2) re-exported and inspected 2026-12-17.
**Source:** `designs/build.py` → `build.json` → `figcraft-cli run --out
designs/nsuosika.figcraft`; page `01 Owner`.
**Worker evidence:** `GET`/`POST /api/v1/tenants/:tenant/configuration/tax-rates`,
`GET …/tax-rates/:id` and `POST …/tax-rates/:id/close` in
`src/Chiga.Worker/TenantDurableObject.cs` → `src/Chiga.Core/TaxRateStore.cs`;
smoke `node scripts/smoke-pricing.mjs`; unit tests `PricingTaxCreditTests`;
copy audit `python3 scripts/copy-audit.py`.

## Frame sections and labels

| Section | Frame's own words |
| --- | --- |
| Page head | `Tax rates · configuration` · `One rate · ordered parts · posting keys` · chip `2 rates · 5 parts · 1 in force` |
| Table columns | `Rate`, `Seq`, `Part`, `Base`, `Type`, `Value`, `Posting key`, `Recorded`, `State` |
| Table rows | `SACHET-EXEMPT` · `1` · `Exempt` · `net` · `percent` · `0.0%` · `2200` · `Auntie Akos · 1 Jan` · `in force`; `BOTTLED-DISTILLED` · `1` · `VAT` · `net` · `percent` · `15.0%` · `2200` · `Draft`; `BOTTLED-DISTILLED` · `2` · `NHIL` · `net` · `percent` · `2.5%` · `2201` · `Draft`; `BOTTLED-DISTILLED` · `3` · `GETFund` · `net` · `percent` · `2.5%` · `2202` · `Draft`; `BOTTLED-DISTILLED` · `4` · `Excise · distilled` · `ex-factory` · `percent` · `17.5%` · `2203` · `Draft` |
| Table foot | `2 rates` · `5 parts` · `1 in force` |
| Effective dating card | `Effective dating`: `SACHET-EXEMPT · from` `1 Jan 2026`; `BOTTLED-DISTILLED · from` `—`; `Rates changed since 2023` `3`; `Live by date, never by a status field` |
| Money card | `Money · GH¢`: `Sale today · sachet` `0.00`; `Tax on the day's sales` `0.00`; `2200 VAT payable` `0.00`; `Exempt · no tax posted` |
| History card | `Rate · history`: `Code`, `From`, `To`, `Recorded`, `Note`; foot `2 records` · `new row · never an edit` |
| Actions | `Record a tax rate`, `Open product lines`, `Open the price list` |

## Verdict

| Section / row / field | Frame | Worker contract | Verdict |
| --- | --- | --- | --- |
| Page head and chip | yes | `TaxRateListResponse` returns `items`, `total` (rates), `parts` (sum of part rows) and `inForce`; counts are computed from stored rates and today's business date | present |
| `Rate` | yes | each rate exposes `code` and `name`; code required/max 64, name required/max 200 | present |
| `Seq` / `Part` / `Base` / `Type` / `Value` / `Posting key` | yes | ordered `parts` each carry `seq`, `name`, `base`, `amountType`, `percent` or fixed amount, `postingKey`; returned in `seq` order | present |
| `Recorded` | yes | `createdBy` + `createdAt` on the rate; each part row shares the rate's recorded stamp | present |
| `State` | yes | derived by date, never stored: future → `Draft`, ended → `Superseded`, otherwise `in force` | present |
| Ordered parts on the same rate | yes | `TaxRateStore` accepts one rate with ordered parts, rejects duplicate/zero sequence numbers, and reads/applies parts by `seq` | present |
| Separate part bases | yes | each part carries its own base (`net` and `ex-factory` are both drawn on `BOTTLED-DISTILLED`); the rate's base is its default/base fact, and the calculation computes each part's percent against the supplied base | present (record fact) |
| Sum-of-parts check | yes | `totalPercent` is the sum of percent parts, never a blended applied rate; `TaxRateStore.ComputeTaxMinor` rounds each percent part to the minor unit and sums them | present |
| `SACHET-EXEMPT` row | yes | onboarding does not invent a rate; a configured shop can record a zero-percent exempt rate on the sachet line and it reports `in force` when its window contains today | present |
| `BOTTLED-DISTILLED` row | yes | the frame's four-part draft rate is shop configuration: VAT 15%, NHIL 2.5%, GETFund 2.5% and Excise 17.5% recorded as ordered parts, future-dated → `Draft` | present (when configured) |
| `Effective dating` card | yes | windows are inclusive; `SACHET-EXEMPT · from` is the row's `effectiveFrom`; `Rates changed since 2023` is a UI count over stored history; `BOTTLED-DISTILLED · from` is `—` when no such rate exists | present (contract); historical count is derived by UI |
| `Money · GH¢` card | yes | `Sale today · sachet`, `Tax on the day's sales` and posting-key payable totals are tax-return/reporting facts (W4), not tax-rate configuration; the frame's exempt state means `no tax posted` | present (design/domain); live report read deferred to W4 |
| `Rate · history` card | yes | each rate row and its effective window remain on the record; `GET …/tax-rates` returns the rows, `POST …/tax-rates/:id/close` ends a window, and a replacement starts after it | present |
| `Record a tax rate` action | yes | opens `99 Record a tax rate`; API `POST /configuration/tax-rates` | present (contract); UI deferred |
| `Open product lines` / `Open the price list` actions | yes | link targets are drawn; `31 Product lines` and `32 Price list` are W1-02/W1-03 screens | present (design) |
| Permissions, CSRF and refusals | yes | reads need `Configuration.TaxRates.Read`, writes need `Configuration.TaxRates.Write` + `X-CSRF-Token`; anonymous `401 Session · signed out`; missing CSRF `403 Access · not permitted`; refusals `Tax rate · unreadable`, `code required`, `code too long`, `name required`, `name too long`, `product line required`, `product line not found`, `base invalid`, `effective from invalid`, `effective to invalid`, `window invalid`, `date invalid`, `parts required`, `part required`, `part sequence invalid`, `part sequence duplicate`, `part name required`, `part name too long`, `percent invalid`, `amount type invalid`, `direction invalid`, `posting key required`, `posting key too long`, `part base invalid`, `fixed amount required`, `fixed amount invalid`, `fixed amount currency invalid`, `fixed conflict`, `percent conflict`, `overlaps`, `not found` | present |

- **Missing:** the interactive screen is deferred; the `Money · GH¢` report
  figures are now consumed by the W4-04 tax return and register, and `Rates
  changed since 2023` is a history count for the UI. The frame's shop-specific
  `BOTTLED-DISTILLED` parts only exist when the shop records them.
- **Invented:** none; `totalPercent` is a computed configuration check, not a
  blended rate applied to money; `state` is derived by date.

## Rework this forced

- `TaxRateStore` stores one rate header and ordered parts; validation covers
  code/name/line/base/window, sequence ordering, part names, percent range
  0–100, amount type (`percent` / `fixed_per_unit`), direction (`output` /
  `input`), inclusive flag, posting key and fixed-amount/percent mutual
  exclusion.
- Tax-rate overlap is refused per product line and inclusive window
  (`422 Tax rate · overlaps`). Closing a window is explicit and append-only;
  a replacement rate starts after the closed date.
- `totalPercent` is recomputed from the stored parts on every read;
  `ComputeTaxMinor` rounds each percent part individually (101 minor through
  15% + 2.5% + 2.5% is 15 + 3 + 3 = 21, not blended 20) and sums fixed parts
  by quantity.
- W1-03 added 25 design verification identities (336 total), including the
  nine columns, footer counts, three actions, history columns, six rate
  controls, nine part columns, two form actions, three bases, three derived
  state words, the part sum `15.0 + 2.5 + 2.5 = 20.0` and page placement;
  frame geometry and text did not change and `33.png` was re-exported at
  scale 2 and inspected 2026-12-17.

## Interactive UI (2026-12-18)

The interactive form or action for this frame is now wired in
`src/Chiga.Worker/public/screens.js` and covered by
`tests/e2e/specs/product-ui-actions.spec.mjs`; see
`docs/product/parity/product-ui-actions.md`. Earlier "UI deferred" notes in
this record describe the pre-UI contract slice only.
