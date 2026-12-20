# 99 Record a tax rate — parity with `99 Record a tax rate` (frame 14238)

**Frames:** `99 Record a tax rate` (frame 14238; `designs/renders/99.png`)

**Project:** Chiga · **Slice:** W1-03 · **Scope:** design-slice plus the
tax-rate record contract. W0-04 delivered the generic PWA shell; the
interactive form lands with the configuration UI slice.

**Frame evidence:** per-frame `design.audit` + `design.assert --failOn high` on
id 14238 — score 100, 0 findings; PNG `designs/renders/99.png` (2432 × 1968,
scale 2) re-exported and inspected 2026-12-17.
**Source:** `designs/build.py` → `build.json` → `figcraft-cli run --out
designs/nsuosika.figcraft`; page `06 Documents`.
**Worker evidence:** `POST /api/v1/tenants/:tenant/configuration/tax-rates` in
`src/Chiga.Worker/TenantDurableObject.cs` → `src/Chiga.Core/TaxRateStore.cs`;
smoke `node scripts/smoke-pricing.mjs`; unit tests `PricingTaxCreditTests`;
copy audit `python3 scripts/copy-audit.py`.

## Frame sections and labels

| Section | Frame's own words |
| --- | --- |
| Page head | `Record a tax rate` · `Owner · 1 December 2026 · draft` · chip `Draft · nothing posted` |
| Banner | `DRAFT` · `On submit · VAT-STD · Standard rate · 3 parts · 20.0%` |
| Rate card | Label `Rate`; fields `Code` `VAT-STD`, `Name` `Standard rate`, `Product line` `Sachet`, `Effective from` `1 Jan 2027`, `Effective to` `31 Dec 2027`, `Base` `Line net` |
| Parts card | Label `Parts`; action `Add part`; columns `Seq`, `Part`, `Percent`, `Type`, `Direction`, `Inclusive`, `Posting key`, `Base`, `Fixed amount`, and a `Remove` control per row |
| Part rows | `1` · `VAT` · `15.0` · `percent` · `output` · `No` · `2200` · `line_net` · `—`; `2` · `NHIL` · `2.5` · `percent` · `output` · `No` · `2201` · `line_net` · `—`; `3` · `GETFund` · `2.5` · `percent` · `output` · `No` · `2202` · `line_net` · `—` |
| Parts foot | `3 parts` · `20.0%` |
| Actions | `Record the rate`, `Cancel` |

## Verdict

| Frame / field / action | Frame | Worker contract | Verdict |
| --- | --- | --- | --- |
| `Code` | yes | required, trimmed, max 64 (`Tax rate · code required`, `Tax rate · code too long`) | present |
| `Name` | yes | required, trimmed, max 200 (`Tax rate · name required`, `Tax rate · name too long`) | present |
| `Product line` | yes | `lineCode` required and must name a configured product line (`422 Tax rate · product line required`, `404 Tax rate · product line not found`) | present |
| `Effective from` / `Effective to` | yes | `yyyy-MM-dd`; start required, end optional and inclusive; malformed dates refused, end before start `422 Tax rate · window invalid`; an overlapping rate on the same line `422 Tax rate · overlaps` | present |
| `Base` | yes | rate base is `line_net` or `ex_factory` (`422 Tax rate · base invalid`) | present |
| `Add part` / `Remove` | yes | API accepts an ordered parts list of any valid length; UI Add/Remove controls belong to the configuration UI slice; the store rejects an empty list (`Tax rate · parts required`) | present (contract); UI deferred |
| Part `Seq` | yes | positive integer, distinct across the rate (`Tax rate · part sequence invalid`, `Tax rate · part sequence duplicate`); response is ordered by `seq` | present |
| Part `Part` | yes | required, trimmed, max 100 (`Tax rate · part name required`, `Tax rate · part name too long`) | present |
| Part `Percent` | yes | 0–100 decimal (`Tax rate · percent invalid`); fixed parts carry 0 (`Tax rate · percent conflict`) | present |
| Part `Type` | yes | `percent` or `fixed_per_unit` (`Tax rate · amount type invalid`) | present |
| Part `Direction` | yes | `output` or `input` (`Tax rate · direction invalid`) | present |
| Part `Inclusive` | yes | boolean, stored and returned per part | present |
| Part `Posting key` | yes | required, trimmed, max 32 (`Tax rate · posting key required`, `Tax rate · posting key too long`) | present |
| Part `Base` | yes | `line_net` or `ex_factory` per part (`Tax rate · part base invalid`); parts can carry their own base as the frame's rates table draws | present |
| Part `Fixed amount` | yes | for `fixed_per_unit`: required non-negative minor amount + three-letter currency (`Tax rate · fixed amount required`, `fixed amount invalid`, `fixed amount currency invalid`); a percent part may not carry one (`Tax rate · fixed conflict`) | present |
| Sum-of-parts check | yes | `totalPercent` is the sum of percent parts (`20.0` for the sample 15 + 2.5 + 2.5); `ComputeTaxMinor` computes each part on the supplied base, rounds each part to the minor unit, and sums the parts — never a blended 20% | present (check) |
| Draft banner and chip | yes | forms are drafts until submit; the API has no draft table and writes only on submit | present (design); UI deferred |
| `Record the rate` / `Cancel` | yes | `POST /configuration/tax-rates` returns `201 TaxRateResponse`; `Cancel` and `33 Tax rates` navigation belong to the UI | present (contract); UI deferred |
| Permissions, CSRF and refusals | yes | writes need `Configuration.TaxRates.Write` + `X-CSRF-Token`; anonymous `401 Session · signed out`; missing CSRF `403 Access · not permitted`; malformed body `400 Tax rate · unreadable` | present |

- **Missing:** the interactive form rendering, `Add part`/`Remove` behavior
  and the draft banner are deferred to the configuration UI slice. The
  `On submit` banner is a preview computed client-side from the same part sum.
- **Invented:** none; no draft table, no second parts table, and no stored
  blended rate.

## Rework this forced

- `TaxRateStore.Create` validates the complete rate and every part before the
  first write; a refused rate writes no header and no part rows.
- Part rows are stored under the rate's id with `seq` as part of the primary
  key; decimal percentages are stored as invariant decimal text, not floating
  point, so `2.5` and `6.25` read back exactly.
- The sum-of-parts check is explicit in two places: `TaxRateResponse.TotalPercent`
  recomputes the sum of percent parts on every read, and
  `TaxRateStore.ComputeTaxMinor` rounds each part individually. Unit tests pin
  the 15% + 2.5% + 2.5% sample (100 000 → 20 000; 101 → 21, not 20) and the
  fixed-per-unit levy (5 × 12 = 60).
- W1-03 added 25 design verification identities (336 total), including the
  six rate controls, nine part columns, two actions, part sum 20.0 and page
  placement; frame geometry and text did not change and `99.png` was
  re-exported at scale 2 and inspected 2026-12-17.

## Interactive UI (2026-12-18)

The interactive form or action for this frame is now wired in
`src/Chiga.Worker/public/screens.js` and covered by
`tests/e2e/specs/product-ui-actions.spec.mjs`; see
`docs/product/parity/product-ui-actions.md`. Earlier "UI deferred" notes in
this record describe the pre-UI contract slice only.
