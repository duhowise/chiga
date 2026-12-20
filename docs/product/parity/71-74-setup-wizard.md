# 71–74 Setup wizard — parity with `71 Setup · shop` (frame 338) and `72 Setup · owner` (frame 395) and `73 Setup · sachet line` (frame 453) and `74 Setup · money` (frame 518)

**Frames:** `71 Setup · shop` (frame 338; `designs/renders/71.png`) · `72 Setup · owner` (frame 395; `designs/renders/72.png`) · `73 Setup · sachet line` (frame 453; `designs/renders/73.png`) · `74 Setup · money` (frame 518; `designs/renders/74.png`)

**Project:** Chiga · **Slice:** W1-01 contract plus product UI · **Scope:**
design-slice, the public onboarding contract and the four-step Setup wizard
rendered by `src/Chiga.Worker/public/screens.js` at `/setup`.

**Frame evidence:** per-frame `design.audit` + `design.assert --failOn high` on
ids 330, 387, 445, 510 — score 100, 0 findings; PNGs
`designs/renders/71.png` (2432 × 1208), `72.png` (2432 × 1208), `73.png`
(2432 × 1424), `74.png` (2432 × 1336), all scale 2, re-exported and inspected
2026-12-17.
**Source:** `designs/build.py` → `build.json` → `figcraft-cli run --out
designs/nsuosika.figcraft`; page `00 Map`.
**Worker evidence:** `POST /api/v1/public/onboarding` in
`src/Chiga.Worker/Worker.cs` → `TenantDurableObject.OnboardAsync` →
`src/Chiga.Core/SetupStore.cs`; smoke `node scripts/smoke-configuration.mjs`
(fresh workerd); unit tests `ConfigurationStoreTests`; copy audit
`python3 scripts/copy-audit.py`.
**UI evidence:** `src/Chiga.Worker/public/screens.js` (`renderSetup`) renders
steps 1–4 with the frame's labels, `Show` password reveal, Back/Continue
navigation and `Open the shop` submission; `specs/product-ui.spec.mjs` audits
the first wizard step with axe, and a local browser pass opened a fresh shop
through all four steps and signed in as its owner.

## Frame sections and labels

| Frame | Frame's own words |
| --- | --- |
| Shared frame chrome | Page `Setup` · head `New shop · step N of 4` · chip `Step N of 4`; side panel `NsuoSika` · `nsuo · sika` · label `Setup` · `New shop` · `Shop · owner · sachet line · money` · label `Steps` · rows `1 Shop`, `2 Owner`, `3 Sachet line`, `4 Money` (current row highlighted) · `Runs · Stock · Routes · Cash` · `Access is issued by the owner` |
| `71 Setup · shop` | Title `Shop` · subtitle `Trading name · manifest name` · fields `Trading name` `Adom Nsuo Pure Water`, `Shop code` `adom-nsuo`, `Manifest name` `Adom Nsuo`, `Payment instruction` `Pay MTN MoMo · 024 400 0001` · actions `Access`, `Continue` |
| `72 Setup · owner` | Title `Owner` · subtitle `Owner account · sign-in` · fields `First name` `Auntie`, `Last name` `Akos`, `Phone or email` `owner@adomnsuo.gh`, `Password` `••••••••` with `Show` · actions `Back`, `Continue` |
| `73 Setup · sachet line` | Title `Sachet line` · subtitle `Sachet line · units · price` · fields `Units per bag` `30`, `ml per sachet` `500`, `Shelf life · days` `90`, `Product name` `Sachet water · bag`, `SKU` `SACHET-BAG`, `Bag price · GH¢` `12.00` · actions `Back`, `Continue` |
| `74 Setup · money` | Title `Money` · subtitle `Cash accounts · currency` · fields `Currency` `GHS`, `Cash box` `Cash box`, `MoMo wallet · optional` `MTN MoMo`, `Wallet number` `024 400 0001`, `Float target · GH¢` `500.00`; note `Leave the wallet fields blank if the shop has none` · actions `Back`, `Open the shop` |

## Verdict

| Section / field / action | Frame | Worker contract | Verdict |
| --- | --- | --- | --- |
| Shared step sequence and chrome | yes | one atomic onboarding call opens the shop; the rendered wizard walks `71 → 72 → 73 → 74 → 58 Access · sign in` with the current step highlighted | present |
| 71 `Trading name` | yes | `shopName` required, trimmed, max 256; blank refused `422 Setup · trading name required`; seeded as `shop.name` from today | present |
| 71 `Shop code` | yes | `shopCode` trimmed lower-case `^[a-z0-9]+(?:-[a-z0-9]+)*$` (2–64); invalid refused `422 Setup · shop code invalid`; also addresses the tenant DO | present |
| 71 `Manifest name` | yes | `manifestName` optional, max 256, defaults to the trading name; seeded as `shop.manifest_name` | present |
| 71 `Payment instruction` | yes | `paymentInstruction` optional, max 500, blank defaults to empty; seeded as `shop.payment_instruction` when non-blank | present |
| 71 `Access` / `Continue` actions | yes | `Access` navigates to `/login`; `Continue` advances to the Owner step; no server action invented | present |
| 72 `First name` / `Last name` | yes | `ownerFirstName` required (`422 Setup · first name required`), `ownerLastName` optional; joined into the owner user's name | present |
| 72 `Phone or email` | yes | `ownerLogin` required (`422 Setup · phone or email required`), trimmed, max 256; sign-in works through `POST .../access/sessions` | present |
| 72 `Password` / `Show` | yes | `ownerPassword` required (`422 Setup · password required`); stored as PBKDF2-SHA256, never returned; `Show` toggles the rendered input only | present |
| 72 owner authority | yes | onboarding calls `AccessStore.BootstrapOwner`: owner user, `owner` role and the five default bundles are seeded (owner holds 53 permissions, including settings and retention write) | present |
| 73 `Units per bag` / `ml per sachet` | yes | `unitsPerBag` and `sachetVolumeMl` required integers > 0, product overflow refused; line `sachet` atomic unit `bag` carries both; sellable volume = `unitsPerBag × sachetVolumeMl` (30 × 500 = 15000 ml) | present |
| 73 `Shelf life · days` | yes | `shelfLifeDays` required integer > 0; stored on `configuration_products` (`422 Setup · shelf life invalid`) | present |
| 73 `Product name` / `SKU` | yes | `productName` required max 200; `productSku` required max 64; stored on the opening product (`422 Setup · product name required`, `Setup · SKU required`) | present |
| 73 `Bag price · GH¢` | yes | `bagPriceMinor` required integer > 0 in minor units (12.00 → 1200); refused `422 Setup · bag price invalid`; stored as the opening `retail` / `Opening` effective-dated price in `configuration_price_items` | present |
| 73 `Back` / `Continue` actions | yes | wizard navigation only; no server side-step invented | present |
| 74 `Currency` | yes | three ASCII letters, upper-cased (`GHS`); invalid refused `422 Setup · currency invalid`; applied to cash/MoMo accounts and opening price | present |
| 74 `Cash box` | yes | `cashAccountName` required max 200 (`422 Setup · cash box required`); creates `money_accounts` row `cash` / kind `cash` with float target 0 | present |
| 74 `MoMo wallet · optional` / `Wallet number` | yes | `momoWalletName` and `momoMsisdn` are a pair: name without number → `422 Setup · wallet number required`; number without name → `422 Setup · wallet name required`; both blank creates no MoMo account and returns `momoAccountCode: null`; both present creates `momo` account | present |
| 74 `Float target · GH¢` | yes | `momoFloatTargetMinor` optional integer ≥ 0 (500.00 → 50000); negative refused `422 Setup · float target invalid` | present |
| 74 optional-wallet note | yes | matches server behaviour: blank wallet fields create only the cash box (`cash`) and no `momo` account | present |
| 74 `Back` / `Open the shop` actions | yes | `Open the shop` posts to `/api/v1/public/onboarding` and redirects to `/login?tenant=…&created=1`; `201 OnboardingResponse` returns tenant and account facts; a second onboarding for the same code returns `409 Setup · shop code exists` | present |
| Failure states | state words required | malformed JSON `400 Setup · unreadable`; validation refusals `422`; duplicate `409 Setup · shop code exists`; validation runs before the first write so a refused setup leaves no schema or rows behind | present |

- **Missing:** none; the live wizard starts with empty shop/owner inputs and
  the frame's sample defaults for the sachet grammar (30 × 500 ml); the frame's
  sample values are shown as placeholders where fields are empty.
- **Invented:** none; no extra controls or second ledger were added. The
  onboarding API writes settings, the sachet line/product/opening price and
  money accounts into the tenant's own SQLite database and appends one `setup`
  audit event.
- **Rework:** W6-06 rendered the four wizard steps from `screens.js`, aligned
  the subtitles, field order and `Open the shop` action to frames 71–74, and
  added the `Leave the wallet fields blank if the shop has none` note; a browser
  pass opened a fresh shop and signed in as its owner with the Overview screen
  showing the empty-day state instead of an error.

## Rework this forced

- `SetupStore.Validate` runs before `ApplyPending` and before any write; the
  configuration smoke proves every invalid request leaves no tenant tables, and
  a duplicate shop code leaves the owner and product rows unchanged.
- Shop code is normalised to lower-case and validated as a DNS-safe slug before
  the Worker obtains the Durable Object stub, avoiding orphan objects for bad
  input.
- The setup design previously sat beside W0 frames without verification
  identities; W1-01 added 13 checks covering four steps, step numbers/labels,
  19 controls, sachet grammar (30 × 500 = 15000), retention classes/floor and
  shop-settings fields. `Ops · tenant health` was aligned to migration
  `0006 · configuration` (6 applied · 19 tables · 168 KB for the fixture-loaded
  Ashaiman tenant; a freshly onboarded shop with settings/product rows measured
  176 KB in the configuration smoke).
