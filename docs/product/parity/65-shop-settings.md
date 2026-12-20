# 65 Shop settings — parity with `65 Shop settings` (frame 3351)

**Frames:** `65 Shop settings` (frame 3351; `designs/renders/65.png`)

**Project:** Chiga · **Slice:** W1-01 · **Scope:** design-slice plus the
effective-dated settings contract. W0-04 delivered the generic PWA shell; the
interactive settings screen lands with the configuration UI slice.

**Frame evidence:** per-frame `design.audit` + `design.assert --failOn high` on
id 3351 — score 100, 0 findings; PNG `designs/renders/65.png` (2896 × 2912,
scale 2) re-exported and inspected 2026-12-17.
**Source:** `designs/build.py` → `build.json` → `figcraft-cli run --out
designs/nsuosika.figcraft`; page `01 Owner`.
**Worker evidence:** `GET /api/v1/tenants/:tenant/configuration/settings`,
`GET …/settings/:key?as_of=`, `PUT …/settings/:key` in
`src/Chiga.Worker/TenantDurableObject.cs` → `src/Chiga.Core/ConfigurationStore.cs`;
smoke `node scripts/smoke-configuration.mjs`; unit tests
`ConfigurationStoreTests.Settings_Are_Effective_Dated_And_A_Blank_Value_Is_Valid`;
copy audit `python3 scripts/copy-audit.py`.

## Frame sections and labels

| Section | Frame's own words |
| --- | --- |
| Page head | `Settings` · `Shop identity · effective-dated` · `As of 18:40 · 1 setting` |
| Rail | Owner: `Shop settings` selected |
| Identity card | Label `Identity`; rows `Trading name` `—`, `Manifest name` `—`, `Payment instruction` `—`, `Effective from` `—`, `Authority` `Owner` |
| Action | `Save` |

## Verdict

| Section / field / action | Frame | Worker contract | Verdict |
| --- | --- | --- | --- |
| Page heading `Shop settings` / `Settings` | yes | route family is `/configuration/settings`; the owner navigation carries the screen in the design; the screen UI is deferred | present (design) |
| `Trading name` | yes | setting key `shop.name`; seeded by onboarding from today's trading name; `GET …/settings/shop.name?as_of=yyyy-MM-dd` returns the row in force; blank/absent before the effective date is `404 Settings · not found` | present |
| `Manifest name` | yes | setting key `shop.manifest_name`; seeded by onboarding (defaults to the trading name); a blank value is a valid stored value | present |
| `Payment instruction` | yes | setting key `shop.payment_instruction`; seeded by onboarding when non-blank; blank value is valid | present |
| `Effective from` | yes | each setting row carries `effectiveFrom` (`yyyy-MM-dd`); `GET` returns the greatest effective date ≤ `as_of` (or today when omitted); a same key + same date write corrects the row in place | present |
| `Authority` | yes | `SettingResponse.authority`; onboarding and settings writes record `Owner` (the authority for shop identity settings) | present |
| `Save` action | yes | authenticated `PUT …/settings/:key` with `X-CSRF-Token` accepts `{ value, effectiveFrom }`, returns `200 SettingResponse`; missing CSRF `403 Access · not permitted`; anonymous `401 Session · signed out` | present |
| Settings list | yes | `GET …/configuration/settings` returns `{ items: SettingResponse[] }` ordered by key and effective date; the design's `1 setting` chip reflects the list count | present |
| Validation refusals | state words required | blank key `422 Settings · key required`; key over 200 `422 Settings · key too long`; null value `422 Settings · value required`; value over 4000 `422 Settings · value too long`; malformed date `422 Settings · effective from invalid`; bad lookup date `422 Settings · date invalid`; malformed body `400 Settings · unreadable`; missing row `404 Settings · not found` | present |
| Permissions | yes | `Configuration.Settings.Read` on both GET routes and `Configuration.Settings.Write` on PUT; denied sessions return `403 Access · not permitted` | present |
| Effective-dated history | not drawn | every `(key, effective_from)` is a separate row; a new date appends a future row without changing the row in force today; same-date correction updates the existing row | present (contract) |

- **Missing:** none at the W1-01 contract/design scope. The interactive settings
  screen is deferred to the configuration UI slice; the PWA currently delivers
  the generic shell.
- **Invented:** none; no extra on-screen controls or second ledger were added.

## Rework this forced

- The frame draws five identity fields including `Authority`; the first backend
  pass exposed only key/value/effectiveFrom. Parity review added an `authority`
  column to `configuration_settings` and `authority: "Owner"` to
  `SettingResponse` so the frame's fifth field is present in the contract. The
  database remains at 19 schema-owned tables.
- Smoke coverage proves effective-dated lookup (`as_of` before today vs today vs
  future), same-date correction without a duplicate row, blank value read-back,
  CSRF refusal, and the state-word refusals.
- `Ops · tenant health` was aligned to migration `0006 · configuration`
  (6 applied · 19 tables · 168 KB for the fixture-loaded Ashaiman tenant) and
  re-exported/inspected.
