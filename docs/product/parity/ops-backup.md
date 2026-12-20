# Ops · backup — parity with `Ops · backup` (frame 16986)

**Frames:** `Ops · backup` (frame 16986; `designs/renders/ops-backup.png`)

**Project:** Chiga · **Slice:** W6-04, extended in W6-10 · **Scope:** platform
backup, restore, audit export and retention admin; the W6-10 extension adds
the per-tenant `Backup` / `Restore` actions, the `Import backup` panel and the
platform session gate on tenant backup/restore.

**Frame evidence:** per-frame `design.audit` + `design.assert --failOn high` on
id 16986 — score 100, 0 findings after the W6-10 redraw; PNG
`designs/renders/ops-backup.png` (2896 × 2040, scale 2) exported and inspected
2026-12-19 (stats row, nine-column table with row actions, `Restore check` and
`Import backup` controls).
**Source:** `designs/build.py` → `build.json` → `figcraft-cli run --out
designs/nsuosika.figcraft`; page `07 Platform`.
**Worker evidence:** `GET /api/v1/tenants/:tenant/backup/export`,
`POST /api/v1/ops/backup/:tenant/import`, `GET /api/v1/ops/backup`,
`GET /api/v1/tenants/:tenant/audit/export`,
`POST /api/v1/tenants/:tenant/retention/purge`,
`POST /api/v1/tenants/:tenant/backup`, `POST /api/v1/tenants/:tenant/restore`
and the platform session routes on local `workerd` through
`node scripts/smoke-backup-admin.mjs` (`BACKUP ADMIN SMOKE PASS`), `smoke-ops`,
`smoke-telemetry`, `smoke-backup`, `smoke-close` and `smoke-tenant-do`; rules
in `src/Chiga.Core/TenantTransferStore.cs`, `CloseStore.ExportAudit` and
`RetentionStore.CheckPurge`; platform session in `src/Chiga.Worker/Worker.cs`;
UI in `src/Chiga.Worker/public/screens.js`; unit coverage in
`tests/Chiga.Tests/BackupTransferTests.cs` and `SettlementTests.cs`.
**UI evidence:** `tests/e2e/specs/product-ui-actions.spec.mjs` platform test
signs in at `/platform`, backs up and restores a tenant, reads the
`Import backup` controls, signs out and observes anonymous `401`.

## Frame sections and labels

| Section | Frame's own words |
| --- | --- |
| Title | `Ops backup` |
| Subtitle | `Backup · restore · audit export · retention` |
| Chip | `As of 15 Dec 2026 · 1 verified` |
| Rail | Platform: `Tenants`, `Tenant health`, `Alerts`, `Health`, `Telemetry`, `Backup` · `Not in this role · shop ledgers · shop users` |
| Stats | `Tenants` `2` · `Backups` `2` (`1 verified`) · `Audit exports` `1` · `Retention set` `1` · `Blocked` `1` |
| Tenants panel | `Tenants`; note `Restore preserves both identities · blank retention withholds purge`; columns `Tenant`, `Snapshot`, `Backup`, `Restore`, `Audit export`, `Retention`, `Purge`, `State`, `Action`; row `tenant:ashaiman` · `format 2 · 96 tables` · `15 Dec 06:00 · format 2` · `15 Dec 06:12 · Verified` · `AUD-0001 · 1,204 rows` · `6 of 6 set` · `Allowed` · `Verified` · `Backup` `Restore`; row `tenant:tema` · `format 2 · 96 tables` · `15 Dec 05:00 · format 2` · `—` · `—` · `Blank · purge withheld` · `Withheld` · `Blocked` · `Backup` `Restore` |
| Restore check card | `Restore check` — `Tenant` `tenant:ashaiman`; `Snapshot` `format 2 · 96 tables`; `Bags identity` `Check · 475 + 45 + 22 + 0 + 458 = 1,000 bags`; `Money identity` `Check · 6,155.00 − (−85.00) = 6,240.00 value loaded`; `Audit export` `AUD-0001 · 1,204 rows`; `Retention` `6 of 6 set`; `Purge` `Allowed` |
| Import panel | `Import backup`; `Tenant export package · format 2`; fields `Tenant` (`adom-nsuo`), `Package file` (`Choose file`); action `Import the package` |

## Verdict

| Section / column / state | Frame | Worker surface | Verdict |
| --- | --- | --- | --- |
| Title, subtitle, chip | yes | `BackupOverviewResponse` carries `asOf`/`asOfLabel`, `tenantCount`, `verifiedCount`, `blockedCount`; live Backup screen renders the platform header and `pageSubtitle(asOfLabel)` | present (W6-10) |
| Rail `Backup` item and withheld note | yes | sixth Platform rail item; `GET /api/v1/ops/backup` is platform-session gated and carries no shop ledger or user surface | present (design) |
| Stats row | yes | `stats()` reads `tenantCount`, `backupCount` (`verifiedCount verified`), `auditExportCount`, `retentionSetCount`, `blockedCount` | present (W6-10) |
| Tenants panel note | yes | `data.note` = `Restore preserves both identities · blank retention withholds purge` | present |
| `Tenant` | yes | platform rows use `tenant:{tenant}` from the `OPS` registry; import registers the restored tenant | present |
| `Snapshot` | yes | `snapshotLabel` = `format 2 · 96 tables` | present |
| `Backup` | yes | `backupLabel` = `d MMM HH:mm · format 2` from the latest `backup_checks` backup row, or `—` when none | present |
| `Restore` | yes | `restoreLabel` = `d MMM HH:mm · Verified` / `Failed` from the latest `backup_checks` restore row (R2 restore or fresh-object import), or `—` | present |
| `Audit export` | yes | `auditExportLabel` = `AUD-0001 · {n} rows`, the row count of the live audit export (`GET …/audit/export`) | present |
| `Retention` | yes | `retentionLabel` = `{n} of 6 set` when every class is answered, otherwise `Blank · purge withheld` | present |
| `Purge` | yes | `purgeLabel` = `Allowed` when retention is complete, otherwise `Withheld` | present |
| `State` | yes | `Verified` when retention is set, a backup exists and the latest restore is `ok`; `Blocked` when retention is blank; `Unverified` and `No backup` otherwise | present |
| `Action` | yes | per-tenant `Backup` and `Restore` controls post `POST /api/v1/tenants/:tenant/backup|restore` with the platform session cookie and CSRF header, then refresh the overview | present (W6-10) |
| `Restore check` card | yes | the live screen renders the first row carrying checks with `tenant`, `snapshotLabel`, the two identity check labels, `auditExportLabel`, `retentionLabel` and `purgeLabel` | present (W6-10) |
| `Import backup` panel | yes | `Tenant` input (`adom-nsuo` placeholder) and `Package file` file input post `POST /api/v1/ops/backup/:tenant/import` with the parsed format 2 package and platform CSRF; refusal states surface in the feedback box | present (W6-10) |
| Blank retention blocks purge | yes | `POST /api/v1/tenants/:tenant/retention/purge` refuses `409 Retention · not configured` while any class is blank; once all six are set it returns `state: ready` / `stateLabel: Ready` with cutoffs per class and the note `Retention gate · no rows removed`; import of a blank-retention export refuses `409 Retention · not configured` | present |
| Export / import | — | `GET /api/v1/tenants/:tenant/backup/export` returns `TenantExportPackage` format 2 with all 96 tables, row count and SHA-256 checksum; `POST /api/v1/ops/backup/:tenant/import` imports into a fresh object only; `BackupTransferTests` observe the refusals `Backup · unreadable`, `Backup · format invalid`, `Backup · tenant mismatch`, `Backup · newer schema`, `Backup · table missing`, `Backup · checksum mismatch`, `Backup · target not empty` and `Retention · not configured`, and the success carries both identity checks and `tables: 95`; `Backup · table invalid`, `Backup · column invalid` and `Backup · row invalid` are the remaining shape gates in the same validator (not separately exercised) | present |
| Audit export | — | `GET /api/v1/tenants/:tenant/audit/export` returns `AuditExportResponse { exportNo: AUD-0001, tenant, generatedAt, from, to, rowCount, checksum, rows }`; `?format=csv` returns `text/csv` attachment `AUD-0001.csv` with `x-audit-checksum` / `x-audit-rows`; `?format=xml` is `422 Audit export · format invalid`, bad dates `422 Audit export · period invalid` | present |

- **Missing:** none at W6-04/W6-10 scope; the Backup screen renders every
  frame section, column, control and state drawn on frame 16986.
- **Invented:** none. `Action` and `Import backup` controls post the gated
  `backup` / `restore` / `import` contract routes; the platform session and
  CSRF header are Worker-level auth, not product fields.

## Rework this forced

- W6-10 initially shipped the Backup row actions and import panel as an
  undrawn divergence; the frame was redrawn instead (`designs/build.py` →
  regenerate → audit/assert → measure → overlap → PNG export/inspected) with
  the stats row, nine columns including `Snapshot`, `Purge` and `Action`, the
  `Backup`/`Restore` button pairs, `Restore check` card and the `Import backup`
  form controls, and the live screen was aligned with the card.
- The original six-column layout was widened and then rebalanced to fit the
  nine columns: `tenant:ashaiman` was wrapping mid-word and `Withheld` was
  splitting (`Withhel` / `d`) on the first W6-10 render; column widths were
  corrected and the PNG re-exported and inspected.
- Adding a map-page frame after the role pages exposed a generator bug in
  `page_for("map")` (it renamed the current page instead of selecting the
  existing map page); `page_for` now tracks page ids/y and uses `page.select`,
  keeping every earlier frame id intact. `106 Tenants` and `Ops · alerts ·
  empty` heights were re-pinned 484 → 488 to keep the platform rail clear of
  its withheld note.
- The W6-04 backup-admin parity record previously carried a "platform React
  screen lands with the operations UI slice" deferral; W6-10 removes it.
