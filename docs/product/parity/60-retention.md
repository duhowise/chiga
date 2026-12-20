# 60 Retention · record classes — parity with `60 Retention · record classes` (frame 2918)

**Frames:** `60 Retention · record classes` (frame 2918; `designs/renders/60.png`)

**Project:** Chiga · **Slice:** W1-01, extended in W6-04 · **Scope:** design-slice plus the blank
retention register, effective-dated policy rows and import block. W0-04
delivered the generic PWA shell; the interactive retention screen lands with
the configuration UI slice.

**Frame evidence:** per-frame `design.audit` + `design.assert --failOn high` on
id 2918 — score 100, 0 findings; PNG `designs/renders/60.png` (2896 × 2832,
scale 2) re-exported and inspected 2026-12-18 after the W6-04 purge-gate
alignment.
**Source:** `designs/build.py` → `build.json` → `figcraft-cli run --out
designs/nsuosika.figcraft`; page `01 Owner`.
**Worker evidence:** `GET/POST /api/v1/tenants/:tenant/configuration/retention`
in `src/Chiga.Worker/TenantDurableObject.cs` → `src/Chiga.Core/ConfigurationStore.cs`;
smoke `node scripts/smoke-configuration.mjs`; unit tests
`ConfigurationStoreTests.Retention_Ships_Blank_Blocked_And_Refuses_Invalid_Policies`;
copy audit `python3 scripts/copy-audit.py`.

## Frame sections and labels

| Section | Frame's own words |
| --- | --- |
| Page head | `Retention` · `Record classes · period and authority` · `As of 18:40 · 6 unconfigured` |
| Rail | Owner: `Retention` selected |
| Record-class table | Columns `Record class`, `Period · months`, `Effective from`, `Authority`, `State`; rows `Production`, `Quality`, `Stock`, `Sales`, `Money`, `Identity` — each `—` · `—` · `—` · `Unconfigured`; foot `6 classes` · `6 unconfigured` |
| Import card | Label `Import`; `Import · blocked · retention_unconfigured` `Blocked`; `Period blank · purge withheld` `—` |
| Foot note | `A blank row is a real record · counsel owns the period` |

## Verdict

| Section / row / state | Frame | Worker contract | Verdict |
| --- | --- | --- | --- |
| Six record classes | yes | `RetentionStore.RecordClasses` = `production`, `quality`, `stock`, `sales`, `money`, `identity`; each `RetentionClassResponse` carries `recordClass` and `recordClassLabel` = `Production`, `Quality`, `Stock`, `Sales`, `Money`, `Identity` in frame order | present |
| `Period · months` | yes | `periodMonths` nullable integer; blank is `null`, never `0`; the register ships blank for every class | present |
| `Effective from` | yes | `effectiveFrom` nullable `yyyy-MM-dd`; blank rows have no effective date until a row is recorded; each policy write is an append-only effective-dated row | present |
| `Authority` | yes | `authority` nullable text stored on each policy row (for example `counsel`); blank register has `null` | present |
| `State` | yes | `state` is `unconfigured` until a positive period is recorded, then `set`; the frame's `Unconfigured` is the display label of `unconfigured` | present |
| Foot counts | yes | `classesUnconfigured` = 6 for a blank register; 0 once every class has a positive period; `GET …/configuration/retention` returns the register | present |
| `Import · blocked · retention_unconfigured` / `Blocked` | yes | `importBlocked: true` and `blockCode: "retention_unconfigured"` while any class is unconfigured; both clear to `false` / `null` only when every class has an answered period | present |
| `Period blank · purge withheld` | yes | a blank row is stored as a real record (`period_months` NULL, authority/note preserved) and still counts as unconfigured; `RetentionStore.RequireImportAllowed()` throws `409 Retention · not configured` while the register is blocked | present (refusal gate) |
| `counsel owns the period` | yes | periods below the statutory floor of 72 months are refused `422 Retention · below statutory floor`; shortening an answered period requires a reason note (`422 Retention · reason required`) | present |
| Permissions and CSRF | yes | `Configuration.Retention.Read` on GET and `Configuration.Retention.Write` on POST; anonymous `401 Session · signed out`; missing/wrong `X-CSRF-Token` `403 Access · not permitted` | present |
| State-word refusals | state words required | null body `400 Retention · unreadable`; unknown class `422 Retention · record class unknown`; `periodMonths ≤ 0` `422 Retention · period invalid`; bad date `422 Retention · effective from invalid`; `409 Retention · not configured` on import check while blocked | present |
| Import action | not drawn | the frame shows the Import card and blocked state with no action button; no import endpoint or control is invented in W1-01 — the block is enforced by the core gate (`RequireImportAllowed`), exercised by the W6-04 backup import | present (contract) |
| Purge gate (W6-04) | `Period blank · purge withheld` | `POST /api/v1/tenants/:tenant/retention/purge` (`Configuration.Retention.Write`) refuses `409 Retention · not configured` while any class is blank; once all six classes carry a period it returns `state: ready` / `stateLabel: Ready`, six `RetentionPurgeClassResponse` rows with `cutoffDate = today − periodMonths` (`2020-12-15` for 72 months at fixed time 2026-12-15), and `note: Retention gate · no rows removed`; no row is deleted | present |

- **Missing:** none at the W1-01 contract/design scope. The interactive
  retention screen is deferred to the configuration UI slice; the PWA currently
  delivers the generic shell.
- **Invented:** none on the frame. The API also carries `note` and `setBy` audit
  metadata (not drawn as controls); the note is required only when shortening a
  period, and the setter is the signed-in login.

## Rework this forced

- The greenfield frame names six record classes (`Production`, `Quality`,
  `Stock`, `Sales`, `Money`, `Identity`), while the old backend used a
  different class vocabulary. The frame is the source of truth: the store
  validates against the six frame classes and maps each key to its frame label.
  `RetentionClassResponse.recordClassLabel` was added during parity review so
  the API exposes the exact frame words without a duplicate client map.
- The register ships blank and import-blocked (`6 unconfigured`). A blank row
  is accepted and kept as a real record; setting all six classes to 72 months
  clears the block; 36 months and 0 are refused; 96 → 84 shortening without a
  note is refused.
- Migration `0006 · configuration` adds `configuration_retention_policies` with
  an index on `record_class`; `Ops · tenant health` was aligned to 6 applied ·
  19 tables · 168 KB for the fixture-loaded Ashaiman tenant.

## W6-04 alignment

- The frame id moved to **2838** when the Platform rail gained its sixth item;
  the frame itself is unchanged and re-exported/inspected on 2026-12-18.
- The purge endpoint is the frame's `Period blank · purge withheld` row made
  callable: `CheckPurge()` throws while the register is blocked, and returns the
  per-class `cutoffDate` and `Retention gate · no rows removed` when all six
  classes are answered. `POST /api/v1/ops/backup/:tenant/import` runs the same
  `RequireImportAllowed` gate against the *package's* retention policies before
  any row is inserted, so a blank-retention export is refused
  `409 Retention · not configured` exactly as the frame's Import card shows.
