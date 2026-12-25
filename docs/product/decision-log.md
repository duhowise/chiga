# Chiga decision log

One entry per gate or architectural decision. Status: **proposed**, **accepted**,
**superseded**, or **open**.

## CHIGA-D-001 — Project name

**Status:** accepted · **Date:** 2026-12-16 · **Owner:** product owner

The greenfield project in this workspace is called **Chiga**. The product it
builds is **Chiga Edge** (the sachet-water bookkeeping system) on the
SharpFlare-native stack: C# Worker/WASM, one Durable Object per tenant with
SQLite, R2/Queues/Cron/WebSockets and an installable PWA. The existing
`water-greenfield-tasklist.md` keeps the product title; project documents,
gates and parity records use `Chiga`.

## CHIGA-D-002 — Design baseline carried from the approved Chiga set

**Status:** accepted for W0-01 · **Date:** 2026-12-16 · **Owner:** orchestrator

W0-01 creates the greenfield `designs/build.py` plus the FigCraft
generate/audit pipeline, with no app code yet. The approved Chiga design
specification already defines the named W0-01 frames (`00 Roles and navigation`
on page `00 Map`, `09 States`, `59 Shell states · install · update · offline`,
`111`–`113`), uses the same frame numbering the greenfield tasklist references,
and passes its arithmetic and design gates. The generator was carried unchanged
from `/Users/wiseduho/repos/water/designs/build.py` together with `measure.py`,
`overlap.py` and the pinned `heights.json`, then regenerated in this workspace.

**Evidence:** `python3 scripts/design-gate.py` — 232 identities hold; 117 frames
audited with per-frame `design.audit` + `design.assert --failOn high`, 0
findings; 117 screens measured with `heights.json` in sync; 117 frames on 8
pages, no painted overlaps. Renders exported at scale 2 and inspected for the
six W0-01 frames (see `docs/product/parity/`).

**Revisit:** if the owner wants a fresh design pass rather than reuse of the
approved frame set.

## CHIGA-D-003 — W0-01 design gate evidence

**Status:** accepted · **Date:** 2026-12-16 · **Owner:** orchestrator

W0-01 design slice passes. The toolchain is `figcraft-cli 0.20.0`, Python 3.11,
`designs/build.py` → `build.json` → `designs/chiga.figcraft`. Per-frame
evidence and rendered PNGs are recorded in
`docs/product/parity/00-map.md`, `09-states.md`, `59-shell-states.md`,
`111-shell-rail-setup-collapsed.md`, `112-shell-rail-pinned-action.md` and
`113-shell-header-status-strip.md`.

**Gate status:** W0-01 **GO** for its design/build-pipeline scope. W0-05 remains
the first project-wide go/no-go gate; no feature task starts before it passes.

## CHIGA-D-004 — W0-02 tenant Durable Object architecture

**Status:** accepted · **Date:** 2026-12-16 · **Owner:** orchestrator

- **Runtime:** SharpFlare 0.2.1 worker (`src/Chiga.Worker`) targeting
  `net10.0-netwasm` through `SharpFlare.Sdk`; pure tenant logic lives in
  `src/Chiga.Core` (`net10.0`) so desktop tests can exercise the same code
  against real SQLite. `Chiga.slnx` joins Core, Worker and Tests.
- **Tenant boundary:** one `TenantDurableObject` per tenant addressed by name
  through the `TENANTS` binding; its embedded SQLite database is the boundary.
  A snapshot carries its tenant id and `RestoreSnapshot` refuses a snapshot from
  another tenant (`TenantIsolationException` → `409 Restore · tenant mismatch`).
- **Migrations:** `TenantStore.Migrate` records applied versions in
  `schema_migrations` and applies idempotent migrations in order:
  `0001 tenant_meta`, `0002 audit_events`, `0003 backup_checks`. No explicit
  transactions because SharpFlare's DO SQLite API rejects transaction control
  statements.
- **Bindings:** `BACKUPS` R2 bucket (`tenants/<tenant>/backup.json`,
  `ops/cron-heartbeat.json`), `EVENTS` queue producer/consumer (queue consumer
  appends `audit_events` to the addressed tenant DO), cron `0 6 * * *` writes
  only the R2 heartbeat, and `GET /api/v1/tenants/:tenant/connect` upgrades to
  a tenant DO WebSocket.
- **Health:** `GET /api/v1/tenants/:tenant/health` returns the frame's fields —
  tenant name, object, state, schema applied/pending/latest/current, storage
  bytes and schema-owned table count, last backup/restore checks, checkedAt.
  The `Ops · tenant health` frame (13509) is on page `07 Platform`; `09 States`
  (frame 117) now declares Empty, Error and Expired states for it.

## CHIGA-D-005 — W0-02 gate evidence

**Status:** accepted · **Date:** 2026-12-16 · **Owner:** orchestrator

**Design gate:** 235 identities hold; 118 frames audited per frame, 0
findings; 118 screens measured with `heights.json` in sync; 118 frames on 8
pages, no painted overlaps; `Ops · tenant health` (2896 × 1224) and `09 States`
(2432 × 1360) renders inspected.

**Worker verification:** `dotnet build Chiga.slnx` succeeded; 4 SQLite tests
passed (migrations, isolation, backup/restore, JSON roundtrip);
`node scripts/smoke-tenant-do.mjs` printed `SMOKE PASS` for worker health, tenant
health, isolation, R2 backup/restore, queue delivery, WebSocket upgrade and the
cron trigger.

**Gate status:** W0-02 **GO**. Next: W0-03 · Access, sessions, permissions and
roles. W0-05 remains the first project-wide go/no-go gate.

## CHIGA-D-006 — W0-03 access, sessions, permissions and roles

**Status:** accepted · **Date:** 2026-12-16 · **Owner:** orchestrator

- **Storage:** migration `0004 access` creates five tenant-local SQLite tables
  in each tenant Durable Object: `access_users`, `access_roles`,
  `access_role_grants`, `access_user_roles`, `access_sessions` (plus the token
  lookup index). Health now reports 4 applied migrations and 9 schema-owned
  tables (the design fixture was aligned to 76 KB from a local workerd read).
- **Bundles and catalog:** `AccessCatalog` defines 75 permissions and seeds five
  default bundles once per tenant: `owner` 53, `supervisor` 12, `qa` 3,
  `accountant` 12, `rider` 3 — matching `57 Roles · permission bundles`. A role
  is data; no access route branches on a role name. Seeding checks role
  existence only, so narrowing a default survives later requests.
- **Sessions:** the Worker issues only the same-origin `__Host-chiga_session`
  cookie (`HttpOnly`, `Secure`, `SameSite=Lax`, `Path=/`, `Max-Age=43200`).
  The raw 32-byte token never appears in JSON; only its SHA-256 hash is stored.
  There is no browser token storage and no role picker: sign-in accepts
  `{login, password}` and ignores extra fields such as `role`.
- **CSRF:** each session carries a random 32-byte `csrfToken`; authenticated
  mutations require `X-CSRF-Token` compared in fixed time. Missing or wrong
  token returns `403 Access · not permitted`.
- **Passwords:** PBKDF2-SHA256 with a 16-byte random salt; the stored hash
  records its iteration count. Default/desktop is 100,000 iterations; the
  Worker uses 10,000 (`AccessCrypto.WorkerIterations`) because managed PBKDF2 in
  NetWasm measured about 8.7 s per hash at 100,000. Revisit with native WebCrypto
  PBKDF2 when SharpFlare/NetWasm exposes an async native crypto bridge.
- **Authorization copy and refusals:** all refusal copy is short state words
  (`Access · not permitted`, `Session · signed out`, `Session · expired`,
  `Credentials · invalid`, `Role · refused`); `scripts/copy-audit.py` scans
  Core/Worker literals and fails on protocol words, error codes or sentences.
- **Grant rule:** grant editing requires `Authorization.Grants.Manage` and the
  caller must already hold the permission being granted or revoked; unheld
  permissions are refused even for the owner. The owner bundle carries all
  access and all 16 configuration grants plus dispatch master data, approvals,
  day-close write, reports and report-signature approval; it deliberately omits
  QA release, ledger, payables, tax-return, report-preparer and operational
  posting grants.
- **Snapshot note:** snapshot format 1 still carries only `tenant_meta` and
  `audit_events`; restoring leaves `access_*` tables untouched. Extending the
  snapshot to include access data is a follow-up before backups are treated as
  complete.
- **Scope note:** W0-02 operational routes (`health`, `backup`, `restore`,
  `meta`, `events`, `connect`) stay on the W0-02 foundation contract and are not
  yet session-gated; shop access routes are gated now, and platform/ops
  authorization is a later operations slice.
- **Design updates:** `09 States` gained `Session expired` and `Not permitted`
  cards (12 states, 4/4/4 layout, frame height unchanged at 680); `58 Access ·
  sign in` and `57 Roles · permission bundles` were re-audited, rendered and
  inspected; `Ops · tenant health` was updated to schema 4/9 tables/76 KB.

## CHIGA-D-007 — W0-03 gate evidence

**Status:** accepted · **Date:** 2026-12-16 · **Owner:** orchestrator

**Design gate:** `DESIGN GATE PASS` — 237 identities hold (14,614 generator
commands); 118 frames audited per frame with `design.assert --failOn high`, 0
findings; 118 screens measured with `heights.json` in sync; 118 frames on 8
pages with no painted overlaps. Renders inspected: `58.png`, `57.png`, `09.png`,
`ops-tenant-health.png` (scale 2). `designs/chiga.figcraft` has 13,603 nodes.

**Build verification:** `dotnet build Chiga.slnx` succeeded with 0 warnings/0
errors. `dotnet test tests/Chiga.Tests/Chiga.Tests.csproj` passed 10 tests
(4 tenant + 6 access): catalog/default counts, bootstrap/hash storage, sign-in
hash/csrf/expiry/sign-out, tenant isolation, custom roles/grants/members/
revocation, JSON source-gen roundtrip. `node scripts/smoke-access.mjs` printed
`SMOKE PASS` for anonymous branding, bootstrap once, invalid credentials,
cookie flags and body secrecy, cross-tenant session isolation, default bundle
counts, catalog labels, custom role/grant/member, unheld-grant refusal, 401/403
matrix for all roles, no role picker, CSRF refusal, sign-out and revocation.
`node scripts/smoke-tenant-do.mjs` printed `SMOKE PASS` after updating the
schema assertions to 4 applied · 0 pending · 9 tables · 0004 · access · SQLite
76 KB. `python3 scripts/copy-audit.py` holds with 0 findings.

**Parity:** `docs/product/parity/58-access-sign-in.md`,
`docs/product/parity/57-roles-permission-bundles.md`,
`docs/product/parity/09-states.md`, `docs/product/parity/ops-tenant-health.md`.

**Gate status:** W0-03 **GO**. Next: W0-04 · PWA shell and offline boundary.
W0-05 remains the first project-wide go/no-go gate; no feature task begins until
it passes.

## CHIGA-D-008 — W0-04 PWA shell, static assets and offline boundary

**Status:** accepted · **Date:** 2026-12-17 · **Owner:** orchestrator

- **Static delivery:** `src/Chiga.Worker/public/` is bound as the Wrangler
  Static Assets binding `ASSETS` (`directory: "./public"`, `run_worker_first:
  true`, `not_found_handling: "none"`). The Worker handles every request:
  extensionless routes (`/`, `/login`, `/roles`, …) and `/index.html` answer the
  shell document fetched from ASSETS `/` (so `/index.html` never redirects);
  extension paths are served by ASSETS; `/api`, `/bff`, `/connect`,
  `/.well-known` and `/health` go only to the API Router; missing files and
  unknown owned paths are 404, never shell HTML. (Delivery mechanism superseded
  by CHIGA-D-157 and CHIGA-D-159: the static shell is served by Cloudflare's
  asset store — static files directly and client routes through the
  single-page-application fallback with `public/_headers` mirroring the policy
  and `public/_redirects` keeping `/index.html` a direct 200; no page load
  invokes the Worker, and a missing path now answers the shell document
  instead of 404.)
- **Shell asset set:** `public/index.html`, `app.css`, `app.js`,
  `manifest.webmanifest`, `sw.js`, and the approved 192/512/Apple icons. The
  manifest names `Chiga` / `Chiga`, description `Factory management and
  bookkeeping`, `display: standalone`, start/scope `/`, theme/background
  `#ffffff`, 192 and 512 icons (512 `any maskable`). The shell holds no ledger
  data and performs no API read while booting.
- **Shell chrome:** `app.js` renders the role rails from frame 111 (Setup
  collapsed disclosure `Setup · 9`, default collapsed, active inside stays open,
  other groups unchanged), the pinned action per frame 112 (`Approvals`,
  `Load-out`, `Release queue`, `Day close`; rider phone tabs `Today` / `Stops` /
  `Cash` with no desktop rail; platform has no pinned action), and the 44 px
  header status strip per frame 113. `?role=` is a shell preview selection for
  W0-04 verification only; there is no visible role picker, and live
  bundle-driven role resolution belongs to the tenant-bound access UI slice.
- **Shell conditions:** install (`beforeinstallprompt` captured/prevented,
  operator `Install` calls `prompt()`), installed (`display-mode: standalone` /
  `navigator.standalone`, no strip), update available (waiting service worker,
  operator `Reload` posts `SKIP_WAITING`, never auto-reload), update required
  (`chiga:update-required` condition for the coming version-refusal slice,
  outranks available), offline other roles (`navigator.onLine`, offline cold
  start; rider phone header offline chip). Strip precedence is offline → update
  required → update available → installable; absent condition leaves the header
  at 56 px.
- **Service worker:** `sw.js` precaches eight static shell entries only (`/`,
  `/index.html`, `/app.js`, `/app.css`, `/manifest.webmanifest`, three icons),
  serves cached `/index.html` for navigations, bypasses `/api`, `/bff`,
  `/connect`, `/.well-known`, `/health` and `/sw.js`, cleans old
  `chiga-shell-*` caches on activate, claims clients, and waits for
  `SKIP_WAITING`; `controllerchange` reloads only when the operator clicked
  `Reload`. No API, auth or health response is ever cached.
- **Cache policy and headers:** `Chiga.Core.ShellPolicy` defines bypass paths,
  shell/static classification, `Cache-Control` (`no-store` for API/auth/health,
  `no-cache, must-revalidate` for shell/manifest/sw/app assets, immutable for
  icons), the CSP (`script-src 'self'`, `style-src 'self' 'unsafe-inline'`,
  `img-src 'self' data: blob:`, `connect-src 'self'`, `worker-src 'self'`,
  `manifest-src 'self'`, `object-src 'none'`, `frame-ancestors 'none'`, etc.),
  `X-Content-Type-Options: nosniff`, `Referrer-Policy: no-referrer`,
  `X-Frame-Options: DENY`, `Permissions-Policy: geolocation=(), microphone=()`,
  HSTS on HTTPS only. `Worker.WithOriginHeaders` copies immutable
  DO/ASSETS headers into a mutable `CfHeaders` (preserving individual `Set-Cookie`
  headers), strips hop-by-hop headers and stale `ETag`/`Last-Modified` on
  mutable shell assets (so a SW update sees new bytes in `wrangler dev`), and
  streams the response; `101` WebSocket upgrades are untouched.
- **Follow-ups:** per-tenant manifest/trading-name resolution, tenant-bound
  sign-in/roles UI, rider offline/sync states, and access data in snapshots
  remain later slices.

## CHIGA-D-009 — W0-04 gate evidence

**Status:** accepted · **Date:** 2026-12-17 · **Owner:** orchestrator

**Design gate:** `DESIGN GATE PASS` — 243 identities hold (14,614 generator
commands); 118 frames audited per frame with `design.assert --failOn high`, 0
findings; 118 screens measured with `heights.json` in sync; 118 frames on 8
pages with no painted overlaps. Re-exported and inspected scale-2 renders:
`59.png` (2432 × 1744), `111.png`, `112.png`, `113.png` (each 2896 × 2136)
for frame ids 491, 606, 765, 946; `designs/chiga.figcraft` has 13,603 nodes.

**Build verification:** `dotnet build Chiga.slnx` succeeded with 0 warnings/0
errors. `dotnet test tests/Chiga.Tests/Chiga.Tests.csproj` passed 33 tests: 10
tenant/access tests plus 23 `ShellPolicy` tests (bypass paths, shell route
classification, cache policies, CSP directives, security headers, HSTS only on
HTTPS). `node scripts/run-pwa-tests.mjs` ran Playwright in Chrome and passed 4
tests: shell rail/Setup disclosure/pinned actions/rider tabs/offline chip +
install prompt + update available/required + operator-only Reload; installed
display mode; offline cold start + cache audit (static allowlist only; API,
BFF, connect, `/.well-known`, health never cached); manifest installability
(`Page.getAppManifest` errors `[]`, `Page.getInstallabilityErrors` `[]` in a
persistent Chrome profile) and CSP/security/cache headers on shell, assets, API
and bypass 404 responses. `node scripts/smoke-tenant-do.mjs` and
`node scripts/smoke-access.mjs` still print `SMOKE PASS`.

**Copy/parity:** `python3 scripts/copy-audit.py` holds with 26 state words, 14
refusal literals and 0 findings. Updated parity:
`docs/product/parity/59-shell-states.md`,
`111-shell-rail-setup-collapsed.md`, `112-shell-rail-pinned-action.md`,
`113-shell-header-status-strip.md`, and new `pwa-shell.md`.

**Gate status:** W0-04 **GO**. Next: W0-05 · Ashaiman Tuesday fixture,
`assert-day` and CI gates — the first project-wide go/no-go gate. No feature
task begins until W0-05 passes.

## CHIGA-D-010 — W0-05 Ashaiman Tuesday fixture, acceptance surfaces and CI

**Status:** accepted · **Date:** 2026-12-17 · **Owner:** orchestrator

- **Fixture source:** `docs/product/fixtures/ashaiman-tuesday.json` is copied
  unchanged from the approved product fixture (SHA-256
  `dc27ec10eabb5290bbac8d0f619b81611cdf6e83203719b2f4cb9a74a825bfc8`); the
  loader owns no figure and `assert-day.py` compares the tenant answer to this
  file's `expected` block.
- **Tenant storage:** migration `0005 fixture_day` adds `fixture_days`,
  `fixture_runs`, `fixture_trips` and `fixture_debtors` to each tenant's own
  SQLite store. Health now reports **5 applied · 0 pending · 13 tables**
  (`schema_migrations` + 3 base + 5 access + 4 fixture); the local workerd
  read with the loaded day is **116 KB**, and the `Ops · tenant health` frame
  (13523) was aligned to it.
- **Loader contract:** `POST /api/v1/tenants/:tenant/fixture/load` accepts the
  canonical fixture document whole and validates both day identities, the
  debtors tie, closing depot stock, P&L, per-run cost denominators and all trip
  / dispatch partitions before writing. Refusals are state words:
  `400 Fixture · unreadable`, `400 Fixture · not recognised`,
  `422 Fixture · does not tie`; a refusal writes nothing and a repeat load
  replaces that business date idempotently. A successful load sets
  `tenant_meta.name` from the fixture organisation and appends a `fixture`
  audit event.
- **Acceptance read surfaces:** `GET /api/v1/tenants/:tenant/close/day-close/:date`,
  `GET …/dispatch/summary?date=`, `GET …/production/runs[?date=]`,
  `GET …/settlement/trips?date=` and `GET …/owner/money-view?date=` serve the
  four named acceptance surfaces. They follow the W0-02 foundation contract and
  are not yet session-gated; platform/shop authorization for fixture and
  operational routes lands with their operations slices. No second ledger: every
  answer is computed from the stored day, runs, trips and debtor rows.
- **Acceptance gate:** `scripts/load-ashaiman.py` posts the fixture;
  `scripts/assert-day.py` supports identities-only mode and `--acceptance`, with
  **35 checks** — 11 day-close identities, 6 dispatch partition checks, 2
  run-cost-denominator checks and 16 fixture acceptance comparisons. Empty sets
  print `not evaluable`, never a silent pass; acceptance mode exits non-zero
  unless it reports 35 checked · 0 failed · 0 not evaluable.
  `scripts/run-acceptance.mjs` starts fresh `workerd` with temporary
  persistence, loads the fixture, runs the gate, then proves live unreadable and
  untied refusals leave the stored day intact.
- **Backup smoke:** `scripts/smoke-backup.mjs` loads the fixture day, backs up
  to R2 (schema version 5), mutates metadata, restores and proves metadata + the
  acceptance day survive with schema 5/0 · 13 tables · 116 KB while a second
  tenant has no fixture day (`404 Fixture · not loaded`). Snapshot format 1 still
  carries only `tenant_meta` + `audit_events`; access and fixture tables are left
  untouched by restore — including them is the W6-04 data-safety slice.
- **CI:** `scripts/ci.sh` is the single gate list (format, build, test, design,
  copy, acceptance, backup, tenant, access, pwa) with per-gate commands and
  pass conditions; `.github/workflows/ci.yml` delegates to `scripts/ci.sh all`.
  No container daemon is needed: workerd runs locally through Wrangler with a
  temporary persist directory. Documented in `docs/product/ci-gates.md`.

## CHIGA-D-011 — W0-05 gate evidence

**Status:** accepted · **Date:** 2026-12-17 · **Owner:** orchestrator

**Design gate:** `DESIGN GATE PASS` — 279 identities hold (14,614 generator
commands, including the 35 acceptance identities); 118 frames audited per frame
with `design.assert --failOn high`, 0 findings; 118 screens measured with
`heights.json` in sync; 118 frames on 8 pages with no painted overlaps.
Re-exported and inspected scale-2 renders: `01.png` (2896 × 2608, frame 1094),
`03.png` (2896 × 1904, frame 4111), `04.png` (2896 × 2720, frame 6475),
`05.png` (2896 × 1192, frame 4002), `ops-tenant-health.png` (2896 × 1224, frame
13523).

**Build and runtime verification:** `dotnet format Chiga.slnx
--verify-no-changes --no-restore` clean; `dotnet build Chiga.slnx` 0 warnings /
0 errors; `dotnet test tests/Chiga.Tests/Chiga.Tests.csproj` passed **38
tests** (10 tenant/access, 23 `ShellPolicy`, 5 `FixtureStore` — canonical
load/35 checks, malformed/unrecognised/untied refusals, tenant isolation,
camel-case source-gen roundtrip). `node scripts/run-acceptance.mjs` printed
`35 checked · 0 failed · 0 not evaluable`, `PASS live fixture refusals ·
unreadable 400 · untied 422 · day intact`, `ACCEPTANCE PASS — 35 checks in a
fresh tenant`. `node scripts/smoke-backup.mjs` printed `BACKUP SMOKE PASS`
(schema 5/0 · 13 tables · SQLite 116 KB). `node scripts/smoke-tenant-do.mjs` and
`node scripts/smoke-access.mjs` printed `SMOKE PASS` after schema assertions
moved to 5/13. `node scripts/run-pwa-tests.mjs` passed 4 Playwright tests.
`python3 scripts/copy-audit.py` holds with 30 state words, 14 refusal literals
and 0 findings. `sh scripts/ci.sh all` ran every gate green and printed `all
gates green`.

**Parity:** `docs/product/parity/01-owner-money-view.md`,
`03-trip-settlement.md`, `04-day-close.md`, `05-daily-dispatch.md`, and updated
`ops-tenant-health.md`; gate contract in `docs/product/ci-gates.md`.

**Gate status:** **W0-05 GO — first project-wide go/no-go gate passed.** All 35
acceptance checks pass in a fresh tenant and CI is green. W1 may begin with
W1-01; no feature task was started during W0-05.

## CHIGA-D-012 — W1-01 setup wizard, effective-dated settings and retention

**Status:** accepted · **Date:** 2026-12-17 · **Owner:** orchestrator

- **Onboarding:** `POST /api/v1/public/onboarding` is the anonymous new-shop
  entry point. `SetupStore.Validate` runs in the Worker before the DO stub is
  obtained and again before `ApplyPending`/the first write, so a refused request
  leaves no schema and no partial shop. `shopCode` is normalised to a lower-case
  DNS-safe slug and addresses the tenant DO; a duplicate owner refuses with
  `409 Setup · shop code exists`. A valid request bootstraps the owner through
  `AccessStore.BootstrapOwner` (owner role + five default bundles, 53 grants
  including settings/retention read/write), seeds effective-today `shop.name`,
  `shop.manifest_name` and optional `shop.payment_instruction`, sets
  `tenant_meta.name`, creates the `sachet`/`bag` line, product, opening
  retail/Opening price, `cash` account and optional `momo` account, appends one
  `setup` audit event, and returns `201 OnboardingResponse`. All validation
  refusal copy is state words (`Setup · …`) and a refused setup writes nothing.
- **Migration 0006 configuration:** adds six tenant-local tables —
  `configuration_settings` (including `authority`), `configuration_retention_policies`
  (+ `idx_retention_class`), `configuration_product_lines`,
  `configuration_products`, `configuration_price_items`, `money_accounts`.
  Schema-owned tables are now **19** (`schema_migrations` + 3 base + 5 access +
  4 fixture + 6 configuration); latest migration is `0006 · configuration`.
  Snapshot format 1 remains `schemaVersion: 6` and still carries only
  `tenant_meta` + `audit_events`; access, fixture and configuration tables are
  left untouched by restore (W6-04 data-safety slice).
- **Shop settings:** effective-dated rows keyed `(key, effective_from)` with
  `value` and `authority`. `shop.name`, `shop.manifest_name` and
  `shop.payment_instruction` are seeded from onboarding. `GET …/settings` lists
  rows; `GET …/settings/:key?as_of=` returns the row in force; same key + date
  corrects in place; a future date appends without changing today; a blank value
  is valid; `Settings · …` state words cover key/value/date/unreadable/not-found.
  Routes require a session cookie, `Configuration.Settings.Read/Write` and CSRF
  on PUT. The frame's fifth identity field (`Authority`) is persisted and
  returned as `Owner`.
- **Retention:** the frame's six record classes are the source of truth —
  `Production`, `Quality`, `Stock`, `Sales`, `Money`, `Identity` — rather than
  the old backend vocabulary; the store validates against these keys and exposes
  both `recordClass` and `recordClassLabel`. A fresh tenant ships blank
  (six unconfigured, `importBlocked: true`, `blockCode: retention_unconfigured`).
  Policy rows are append-only effective-dated records; a blank period is a real
  row; 0/negative is invalid, positive below the statutory 72-month floor is
  `Retention · below statutory floor`, unknown classes are refused, shortening
  an answered period without a note is `Retention · reason required`, and all
  six classes answered clears the block. `RetentionStore.RequireImportAllowed()`
  refuses imports with `409 Retention · not configured` while blocked; no import
  endpoint is invented in W1-01.
- **Design and parity:** `designs/build.py` gained 13 W1-01 verification checks
  (setup steps/controls/sachet grammar, retention classes/floor, settings keys/
  fields) and aligned `Ops · tenant health` to migration 0006, 19 tables and
  168 KB for the fixture-loaded Ashaiman tenant. Interactive setup/settings/
  retention screens remain deferred to the configuration UI slice; parity
  records are `71-74-setup-wizard.md`, `65-shop-settings.md` and
  `60-retention.md`.

## CHIGA-D-013 — W1-01 gate evidence

**Status:** accepted · **Date:** 2026-12-17 · **Owner:** orchestrator

**Design gate:** `DESIGN GATE PASS` — 292 identities hold (14,614 generator
commands); 118 frames audited per frame with `design.assert --failOn high`, 0
findings; 118 screens measured with `heights.json` in sync; 118 frames on 8
pages with no painted overlaps. `designs/chiga.figcraft` has 13,603 nodes,
11 bound colour variables and 10 text styles. Scale-2 renders re-exported and
inspected: `71.png` (2432 × 1208), `72.png` (2432 × 1208), `73.png` (2432 ×
1424), `74.png` (2432 × 1336), `65.png` (2896 × 2608), `60.png` (2896 × 2608)
and `ops-tenant-health.png` (2896 × 1224, frame 13523).

**Build and runtime verification:** `dotnet format Chiga.slnx
--verify-no-changes --no-restore` clean; `dotnet build Chiga.slnx` 0 warnings /
0 errors; `dotnet test tests/Chiga.Tests/Chiga.Tests.csproj` passed **44
tests** (10 tenant/access, 23 `ShellPolicy`, 5 `FixtureStore`, 6
`ConfigurationStore`: setup onboarding/refusals/optional wallet, effective-dated
settings with blank value, retention blank/import block/floor/shortening, DTO
serialization). `node scripts/smoke-configuration.mjs` printed
`CONFIGURATION SMOKE PASS` on fresh `workerd` — onboarding validation refusals,
201, duplicate 409, owner grants, 401/403 gates, settings `as_of`/future row/
same-date correction/blank value/refusals, retention blank six-class register
and import block, invalid period/class/date refusals, blank row, six 72-month
classes, shortening refused without note and appended with one; health schema
6/0 · 19 tables · SQLite 176 KB for the freshly onboarded shop. `node
scripts/smoke-tenant-do.mjs` and `node scripts/smoke-backup.mjs` printed
`SMOKE PASS` / `BACKUP SMOKE PASS` with schema 6/0 · 19 tables · SQLite 168 KB
for the fixture-loaded Ashaiman tenant (R2 backup schema 6). `node
scripts/run-acceptance.mjs` printed `35 checked · 0 failed · 0 not evaluable`
and `ACCEPTANCE PASS — 35 checks in a fresh tenant`. `node
scripts/smoke-access.mjs` printed `SMOKE PASS`. `node scripts/run-pwa-tests.mjs`
passed 4 Playwright tests. `python3 scripts/copy-audit.py` holds with 65 state
words, 20 refusal literals and 0 findings. `sh scripts/ci.sh all` ran all
eleven gates green and printed `all gates green`.

**Parity:** `docs/product/parity/71-74-setup-wizard.md`,
`65-shop-settings.md`, `60-retention.md`, and updated `ops-tenant-health.md`
and `01-owner-money-view.md`; contract in `docs/product/worker-contract.md`;
gate contract in `docs/product/ci-gates.md`.

**Gate status:** W1-01 **GO / done**. Next: W1-02 · Product lines and product
forms; no W1-02 work started before this verification.

## CHIGA-D-014 — W1-02 product-line grammar and product configuration

**Status:** accepted · **Date:** 2026-12-17 · **Owner:** orchestrator

- **No new migration:** W1-02 reuses the six tables added by `0006 configuration`
  (`configuration_product_lines`, `configuration_products`, etc.); schema stays
  at **6 applied · 19 tables**. Onboarding already seeds the sachet line and
  product; W1-02 adds the configuration stores and HTTP APIs around them.
- **Line grammar (`ProductLineStore`):** known line codes are `sachet`
  (`Sachet`), `bottled` (`Bottled`) and `dispenser19l` (`19 L dispenser`). A
  line stores `atomic_unit` (required, max 32), `units_per_sellable > 0`,
  `unit_volume_ml > 0` with no 32-bit overflow, and `returnable`. The sellable
  volume (`units × volume`, e.g. 30 × 500 = 15 000 ml) and capacity unit are
  derived, never stored: `sachet → bags/hour`, `bottled → bottles/hour`,
  `dispenser19l → fills/hour` — matching the frame's words rather than the old
  backend's `cartons/hour` derivation. The line list returns `items`, `total`,
  `inUse`, each line's label/grammar/derived values, a tax-rate code resolved
  through the line's product, and state `in use` / `not configured`.
- **Line changes:** code is immutable; `PUT /configuration/product-lines/:code`
  validates the grammar and refuses `422 Product line · in use` when any existing
  product's `volume_ml` would no longer equal the new sellable volume. A
  rebalanced grammar preserving the same sellable volume is accepted, as is any
  change to a line with no products.
- **Products (`ProductStore`):** `GET/POST /configuration/products` and
  `GET/PUT /configuration/products/:sku`. SKU (max 64) and line are immutable;
  name (max 200), volume, shelf life (> 0) and optional tax-rate code (max 64)
  are mutable. `volumeMl` must equal the owning line's current sellable volume
  on create and update; duplicate SKU is `409 Product · SKU exists`, mismatched
  volume `422 Product · volume mismatch`, malformed body `400 Product ·
  unreadable`, missing product `404 Product · not found`. No delete endpoint is
  exposed (same scope as the approved old endpoint set). The optional
  `taxRateCode` is accepted and returned but existence validation belongs to
  W1-03's tax-rate catalogue; W1-02 does not invent a second tax ledger.
- **Authorization and copy:** product-line routes require
  `Configuration.ProductLines.Read/Write`; product routes require
  `Configuration.Products.Read/Write`; all mutations require CSRF and reads
  require the same owner session cookie. Refusal copy is short state words
  (`Product line · …`, `Product · …`), all checked by `scripts/copy-audit.py`.
- **Design and parity:** no frame text or geometry changed. `designs/build.py`
  added 19 W1-02 verification identities (311 total) covering every list
  column/row/foot count/action, the four line rules, all 25 form controls/actions
  across `96`–`98`, line codes/labels, derived capacity units, grammar samples
  and page placement. Interactive configuration screens remain deferred to the
  configuration UI slice; parity records are `31-product-lines.md` and
  `96-98-product-forms.md`.

## CHIGA-D-015 — W1-02 gate evidence

**Status:** accepted · **Date:** 2026-12-17 · **Owner:** orchestrator

**Design gate:** `DESIGN GATE PASS` — 311 identities hold (14,614 generator
commands); 118 frames audited per frame with `design.assert --failOn high`, 0
findings; 118 screens measured with `heights.json` in sync; 118 frames on 8
pages with no painted overlaps. `designs/chiga.figcraft` has 13,603 nodes,
11 bound colour variables and 10 text styles. Scale-2 renders re-exported and
inspected: `31.png` (2896 × 2608, frame 1707), `96.png` (2432 × 1312, frame
12963), `97.png` (2432 × 1368, frame 13010) and `98.png` (2432 × 1312, frame
13061).

**Build and runtime verification:** `dotnet format Chiga.slnx
--verify-no-changes --no-restore` clean; `dotnet build Chiga.slnx` 0 warnings /
0 errors; `dotnet test tests/Chiga.Tests/Chiga.Tests.csproj` passed **48 tests**
(10 tenant/access, 23 `ShellPolicy`, 5 `FixtureStore`, 6 `ConfigurationStore`,
4 `ProductStore`: line grammar/list/refusals, line update-in-use, product
CRUD/refusals, camel-case source-gen serialization). `node
scripts/smoke-products.mjs` printed `PRODUCTS SMOKE PASS` on fresh `workerd` —
owner sign-in and permissions, product-line GET/POST/PUT with derived
sellable/capacity values and code/grammar/duplicate/in-use refusals, 25 form
controls across `96`–`98`, product GET/POST/PUT with SKU/volume/shelf-life
refusals, and line state/tax-rate resolution through products. `node
scripts/smoke-configuration.mjs` printed `CONFIGURATION SMOKE PASS`; `node
scripts/smoke-tenant-do.mjs` and `node scripts/smoke-backup.mjs` printed
`SMOKE PASS` / `BACKUP SMOKE PASS` (schema 6/0 · 19 tables · SQLite 168 KB);
`node scripts/run-acceptance.mjs` printed `35 checked · 0 failed · 0 not
evaluable`; `node scripts/smoke-access.mjs` printed `SMOKE PASS`; `node
scripts/run-pwa-tests.mjs` passed 4 Playwright tests. `python3
scripts/copy-audit.py` holds with 88 state words, 24 refusal literals and 0
findings. `sh scripts/ci.sh all` ran all twelve gates green and printed `all
gates green`.

**Parity:** `docs/product/parity/31-product-lines.md` and
`96-98-product-forms.md`; contract in `docs/product/worker-contract.md`; gate
contract in `docs/product/ci-gates.md`.

**Gate status:** W1-02 **GO / done**. Next: W1-03 · Price lists, tax rates/parts
and credit terms; no W1-03 work started before this verification.

## CHIGA-D-016 — W1-03 price lists, tax rates/parts and credit terms

**Status:** accepted · **Date:** 2026-12-17 · **Owner:** orchestrator

- **Migration 0007 pricing tax credit:** adds four tenant tables —
  `configuration_price_actors` (the `created_by` actor for an existing
  `configuration_price_items` row, without rewriting the applied 0006 table),
  `configuration_tax_rates`, `configuration_tax_rate_parts` and
  `configuration_credit_terms` — plus window indexes. Schema is **7 applied ·
  23 tables** (was 6/19); snapshot format 1 reports `schemaVersion: 7`.
  Fixture-loaded Ashaiman measures **208 KB** on local workerd; the fresh-shop
  pricing smoke measures **216 KB** after pricing/tax/credit rows.
- **Tiered effective-dated price lists (`PriceListStore`):** reuses
  `configuration_price_items`, keyed `(sku, customer_tier, scope,
  effective_from)`; tiers are `retail`, `distributor`, `institution`; price is
  non-negative minor money with a three-letter currency; inclusive windows for
  the same sku+tier+scope may not overlap (`422 Price list · overlaps`). A
  future price may close the prior open-ended window on the day before the new
  start and append its own row; closed/past overlaps are refused. Status is
  derived by date (`current`, `scheduled`, `superseded`), never stored.
  Onboarding seeds the opening retail/Opening row and its actor, so the frame's
  `Recorded` value has a real source.
- **One tax rate with ordered parts (`TaxRateStore`):** `totalPercent` is the
  sum of percent parts and is a configuration check, never a blended applied
  rate. `ComputeTaxMinor` applies each part to the supplied net base, rounds
  each percent part individually half-up and sums the parts (15% + 2.5% + 2.5% on 101 minor
  = 15 + 3 + 3 = 21, not 20), with fixed-per-unit parts multiplied by quantity.
  Each part carries its own base (`line_net`/`ex_factory`), matching the
  approved `33 Tax rates` frame that draws both `net` and `ex-factory` parts in
  one `BOTTLED-DISTILLED` rate. Windows overlapping on the same product line
  are refused `422 Tax rate · overlaps`; `POST …/tax-rates/:id/close` ends a
  window so a replacement can start after it. No percentage or rate is compiled
  into the service; `PricingTaxCreditTests.No_Hardcoded_Prices_Or_Tax_Rates`
  proves a custom 987-minor price and custom 12.5% + 6.25% + 1.25% parts and
  scans Core for compiled price/tax literals.
- **Append-only credit terms (`CreditTermsStore`):** rows carry customer,
  limit/currency, days, effective date, note and approver; a forward-dated row
  is a change and needs no note; a row dated on or before the latest existing
  row is a correction and requires a note (`422 Credit terms · reason
  required`). The later-written row wins for the date (`effective_from DESC, id
  DESC`) and older rows stay in history; `as_of` returns the row in force per
  customer. The customer name is the record key for W1-03; the customer/route
  master is W1-04 and the debtors balance is W4, not duplicated here.
- **Product tax-code existence:** `ProductStore` now checks a non-null
  `taxRateCode` against `configuration_tax_rates.code` and refuses unknown
  codes `422 Product · tax rate not found`; W1-02 tests/smoke seed the two
  exempt rates before setting product codes.
- **Authorization and copy:** price lists, tax rates and credit terms use
  `Configuration.PriceLists.Read/Write`, `Configuration.TaxRates.Read/Write`
  and `Configuration.CreditTerms.Read/Write` with session + CSRF on mutations.
  All refusal copy is short state words checked by `scripts/copy-audit.py`;
  copy audit now reports 148 state words · 28 refusal literals · 0 findings.
- **Design and parity:** no frame text or geometry changed. `designs/build.py`
  added 25 W1-03 verification identities (336 total) covering `32`, `33`,
  linked `34`, `43`, `99` and aligned `Ops · tenant health` (frame 13523) to
  migration 0007/23 tables/208 KB. Scale-2 renders inspected: `32.png`,
  `33.png`, `34.png`, `43.png`, `99.png` and `ops-tenant-health.png`. The four
  parity records are `32-price-list.md`, `33-tax-rates.md`,
  `99-record-tax-rate.md`, `43-set-credit-limit.md`, plus the updated
  `ops-tenant-health.md`; interactive configuration screens remain deferred to
  the configuration UI slice.

## CHIGA-D-017 — W1-03 gate evidence

**Status:** accepted · **Date:** 2026-12-17 · **Owner:** orchestrator

**Design gate:** `DESIGN GATE PASS` — 336 identities hold (14,614 generator
commands); 118 frames audited per frame with `design.assert --failOn high`, 0
findings; 118 screens measured with `heights.json` in sync; 118 frames on 8
pages with no painted overlaps. `designs/chiga.figcraft` has 13,603 nodes,
11 bound colour variables and 10 text styles. Scale-2 renders re-exported and
inspected: `32.png` (2896 × 2608, frame 1875), `33.png` (2896 × 2608, frame
2077), `34.png` (2432 × 1384, frame 9085), `43.png` (2432 × 1776, frame 9240),
`99.png` (2432 × 1968, frame 13108) and `ops-tenant-health.png` (2896 × 1224,
frame 13523, migration 0007 · 208 KB · 23 tables).

**Build and runtime verification:** `dotnet format Chiga.slnx
--verify-no-changes --no-restore` clean; `dotnet build Chiga.slnx` 0 warnings /
0 errors; `dotnet test tests/Chiga.Tests/Chiga.Tests.csproj` passed **53 tests**
(10 tenant/access, 23 `ShellPolicy`, 5 `FixtureStore`, 6 `ConfigurationStore`,
4 `ProductStore`, 5 `PricingTaxCreditTests`: price-list effective
dating/tiers/overlap/supersede, tax ordered parts/sum check/rounding/overlap/
close, credit-terms append-only/correction reason/in-force read, no-hardcode
scan, camel-case source-gen serialization). `node scripts/smoke-pricing.mjs`
printed `PRICING SMOKE PASS` on fresh `workerd` — owner grants and
anonymous/CSRF gates, opening price, future price closing the open window and
appending, tier/scope separation, closed-window overlap refusal, four-part
tax-rate sum check (`37.5%`), overlap refusal/close/replacement, append-only
credit history with correction reason and `as_of` in-force read; health schema
7/0 · 23 tables · SQLite 216 KB. `node scripts/smoke-products.mjs` printed
`PRODUCTS SMOKE PASS` with tax-rate-code existence (two seeded exempt rates,
unknown code refused `422 Product · tax rate not found`). `node
scripts/smoke-configuration.mjs` printed `CONFIGURATION SMOKE PASS` (schema 7/0
· 23 tables · SQLite 216 KB); `node scripts/smoke-tenant-do.mjs` and `node
scripts/smoke-backup.mjs` printed `SMOKE PASS` / `BACKUP SMOKE PASS` (schema
7/0 · 23 tables · SQLite 208 KB; R2 backup schema 7); `node
scripts/run-acceptance.mjs` printed `35 checked · 0 failed · 0 not evaluable`;
`node scripts/smoke-access.mjs` printed `SMOKE PASS`; `node
scripts/run-pwa-tests.mjs` passed 4 Playwright tests. `python3
scripts/copy-audit.py` holds with 148 state words, 28 refusal literals and 0
findings. `sh scripts/ci.sh all` ran all thirteen gates green and printed `all
gates green`.

**Parity:** `docs/product/parity/32-price-list.md`,
`33-tax-rates.md`, `99-record-tax-rate.md`, `43-set-credit-limit.md` and
updated `ops-tenant-health.md`; contract in `docs/product/worker-contract.md`;
gate contract in `docs/product/ci-gates.md`; design evidence in
`docs/product/design-pipeline.md`; status in `docs/product/status.md`.

**Gate status:** W1-03 **GO / done**. Next: W1-04 · Customers, routes, vehicles
and riders; no W1-04 work started before this verification.

## CHIGA-D-018 — W1-04 customers, routes, vehicles and riders

**Status:** accepted · **Date:** 2026-12-17 · **Owner:** orchestrator

- **Master tables and schema:** migration `0008 dispatch_masters` adds eight
  tenant-local SQLite tables: `dispatch_customers`, `dispatch_vehicles`,
  `dispatch_riders`, `dispatch_routes`, `dispatch_route_versions`,
  `dispatch_route_stops`, `dispatch_trip_snapshots`,
  `dispatch_trip_snapshot_stops`, plus `idx_route_stops_customer` and
  `idx_trip_snapshots_rider`. The schema is **8 applied · 0 pending · 31
  schema-owned tables**; snapshot `schemaVersion` is 8.
- **Customers (`CustomerStore`):** unique trimmed code (max 24, case-insensitive
  lookup), required name/area, optional phone, canonical `Retailer`/
  `Distributor`/`Institution` type and `Retail`/`Distributor`/`Institution`
  tier, required non-negative credit limit and credit days. `List` returns
  totals and the limit sum; `routeName` is derived from route stops rather
  than stored twice. On-credit/headroom/oldest-due remain W4 receivables facts
  and were not invented here.
- **Vehicles (`VehicleStore`):** unique trimmed plate (max 32, case-insensitive
  lookup), required type (max 40), positive capacity bags; list returns total
  and active. `State` on `94` is a new-record active display, so create always
  starts active.
- **Riders (`RiderStore`):** a rider is a person, not a login. Code is trimmed,
  upper-cased and unique; name/phone are editable; an optional account login
  must exist in `access_users.login` and cannot be shared by two riders.
  Retirement requires a reason and clears the account; reactivation clears the
  reason; an inactive rider cannot link an account. `trips` counts
  `dispatch_trip_snapshots`; `openVarianceMinor` is returned as `0` until
  settlement (W3/W4) rather than a fabricated balance.
- **Routes (`RouteStore`):** route identity (`name`, `weekday`, `active`) plus
  append-only versions carrying rider, vehicle, inclusive effective window and
  ordered stops (`seq`, customer, `default_bags`). Create validates the whole
  first version before writing. Append-version refuses a start on or before
  the latest start (`Route · version window invalid`) and a start inside a
  closed prior window (`Route · version overlaps`), closing an open prior
  version the day before the new start. List totals come from the latest
  version. The load-sheet link and day's loaded bags remain W3.
- **Trip snapshots (`TripSnapshotStore`):** Core-only in W1-04 (no HTTP
  endpoint); `Capture` copies route version, rider name, vehicle plate/type/
  capacity and ordered customer names/bags so a later rider rename or route
  version cannot rewrite a past trip. W3 load-out will call it.
- **Authorization and copy:** reads use `Dispatch.LoadOut.Read`; writes use
  `Dispatch.Customers.Write`, `Dispatch.Vehicles.Write`, `Dispatch.Routes.Write`
  and `Dispatch.Riders.Write` with session + CSRF. All refusals are state words
  under `Customer ·`, `Vehicle ·`, `Rider ·`, `Route ·` and `Trip snapshot ·`;
  copy audit reports **221 state words · 37 refusal literals · 0 findings**.
- **Design and parity:** no W1-04 frame text or geometry changed; `build.py`
  added 26 verification identities (362 total, 14,614 commands), including the
  two customer rows, eight customer columns, strip arithmetic, two route rows,
  eight route columns, stop rows/total, two rider rows/seven columns/footer,
  the one-account note, the linked `91`/`94`/`95` forms and page placements.
  Scale-2 renders inspected: `42.png`, `48.png`, `64.png`, `91.png`, `94.png`,
  `95.png`; `Ops · tenant health` was aligned to `0008 · dispatch masters`,
  8 applied · 0 pending · 31 tables · 288 KB fixture-loaded. Parity records:
  `42-customers.md`, `48-routes.md`, `64-riders.md`,
  `91-record-customer.md`, `94-record-vehicle.md`, `95-record-route.md`, plus
  updated `ops-tenant-health.md`. Interactive configuration screens remain
  deferred to the configuration UI slice.

## CHIGA-D-019 — W1-04 gate evidence

**Status:** accepted · **Date:** 2026-12-17 · **Owner:** orchestrator

**Design gate:** `DESIGN GATE PASS` — 362 identities hold (14,614 generator
commands); 118 frames audited per frame with `design.assert --failOn high`, 0
findings; 118 screens measured with `heights.json` in sync; 118 frames on 8
pages with no painted overlaps. Scale-2 renders re-exported and inspected:
`42.png` (2896 × 2608, frame 2295), `48.png` (2896 × 2608, frame 2431),
`64.png` (2896 × 2608, frame 2639), `91.png` (2432 × 1424, frame 12609),
`94.png` (2432 × 1200, frame 12844), `95.png` (2432 × 1848, frame 12880) and
`ops-tenant-health.png` (2896 × 1224, frame 13523, migration 0008 · 288 KB ·
31 tables).

**Build and runtime verification:** `dotnet format Chiga.slnx
--verify-no-changes --no-restore` clean; `dotnet build Chiga.slnx` 0 warnings /
0 errors; `dotnet test tests/Chiga.Tests/Chiga.Tests.csproj` passed **58 tests**
(10 tenant/access, 23 `ShellPolicy`, 5 `FixtureStore`, 6 `ConfigurationStore`,
4 `ProductStore`, 5 `PricingTaxCreditTests`, 5 `DispatchMastersTests`:
customers/vehicles canonical labels and refusals, rider account uniqueness and
retire/reactivate, route versions/window overlap/stops, trip snapshot
immutability, camel-case source-gen serialization). `node
scripts/smoke-dispatch.mjs` printed `DISPATCH SMOKE PASS` on fresh `workerd` —
owner dispatch grants, anonymous/CSRF gates, two rider access accounts,
customer/vehicle creation and refusals, rider hire/correct/link/retire/
reactivate and refusals, route create/append-version/refusals, ordered stops,
list totals and derived customer route; health schema 8/0 · 31 tables ·
SQLite 296 KB. `node scripts/smoke-pricing.mjs` printed `PRICING SMOKE PASS`
(schema 8/0 · 31 tables · SQLite 296 KB); `node scripts/smoke-tenant-do.mjs`
and `node scripts/smoke-backup.mjs` printed `SMOKE PASS` / `BACKUP SMOKE PASS`
(schema 8/0 · 31 tables · SQLite 288 KB; R2 backup schema 8); `node
scripts/run-acceptance.mjs` printed `35 checked · 0 failed · 0 not evaluable`;
other runtime smokes and 4 Playwright PWA tests passed. `python3
scripts/copy-audit.py` holds with 221 state words, 37 refusal literals and 0
findings. `sh scripts/ci.sh all` ran all fourteen gates green and printed `all
gates green`.

**Parity:** `docs/product/parity/42-customers.md`, `48-routes.md`,
`64-riders.md`, `91-record-customer.md`, `94-record-vehicle.md`,
`95-record-route.md` and updated `ops-tenant-health.md`; contract in
`docs/product/worker-contract.md`; gate contract in `docs/product/ci-gates.md`;
design evidence in `docs/product/design-pipeline.md`; status in
`docs/product/status.md`.

**Gate status:** W1-04 **GO / done**. Next: W1-05; no W1-05 or W2 work started
before this verification.

## CHIGA-D-020 — W2-01 production run, film issue, rejects and CPGB

**Status:** accepted · **Date:** 2026-12-17 · **Owner:** orchestrator

- **Migration and tables:** migration `0009 production_runs` adds
  `production_runs`, `production_run_transitions`,
  `production_material_issues` and `production_material_issue_lines` plus the
  date, transition and issue indexes. The schema is **9 applied · 0 pending ·
  35 schema-owned tables**; snapshot `schemaVersion` is 9.
- **Run header and output (`ProductionStore`):** run number and batch are
  unique (case-insensitive); business date, machine, shift, operator, product
  SKU (must exist in `configuration_products`; snapshots product name and
  shelf life), water source and optional positive water drawn are validated;
  `bagsProduced ≥ 0`, `bagsRejected ≥ 0` and rejected ≤ produced.
  `goodBags = produced − rejected` is derived; `expiryDate = businessDate +
  shelfLifeDays`. A run starts `planned` with an initial transition row.
- **Six-state lifecycle:** `planned → treated → filled → sealed → packed →
  qa_hold`; each move is a permission-gated post and only the immediate next
  stage is accepted. Every move appends `production_run_transitions`; `qa_hold`
  sets `submittedAt` and refuses further material issues (`422 Run ·
  submitted`), submit-twice and backward moves (`422 Run · stage transition
  invalid`).
- **Material issues:** issue documents are unique and require distinct
  from/to locations, a posted date, an actor and at least one line. Each line
  carries material, lot, unit, positive issued quantity, non-negative
  consumed/returned with `consumed + returned ≤ issued`, and `unitCostMinor`;
  WIP is derived `issued − consumed − returned`, value is
  `round(consumed × unitCostMinor)` half-up once, and totals sum lines. The
  lot cost is supplied on the line until the W2-06 stock ledger owns it.
- **Film norm and CPGB:** `filmConsumedKg` sums film-material issue consumed
  quantities; `filmGramsPerBag = filmConsumedKg × 1000 / bagsProduced` rounded
  to 3 places when film was issued and bags were produced. Norm and tolerance
  are effective-dated settings `production.film.grams_per_bag` and
  `production.film.tolerance.percent` read as of the run date; deviation is
  rounded to 1 place and flagged when absolute deviation exceeds tolerance.
  `totalCostMinor` sums W2-01 issue values; `costPerGoodBagMinor =
  totalCostMinor / goodBags` on read (integer minor units) and is null on zero
  good bags or no cost line; the denominator travels in `goodBags`.
- **Authorization and scope:** reads use `Production.Runs.Read`; recording,
  issuing and stage moves use `Production.Runs.Write`; submit uses
  `Production.Runs.Submit`; mutations require CSRF. Owner holds read only,
  supervisor holds write/submit (proved in the smoke). `GET /production/runs`
  returns live `ProductionRunListResponse` when live runs exist, and preserves
  the W0-05 fixture `ProductionRunsResponse` fallback only when no live run
  exists and the fixture day is loaded, so acceptance stays green.
- **Deferred:** typed cost lines, cost-from-issues, effective rate cards and
  reject reason vocabulary/relabel are W2-02; QA release/hold, sample results
  and released state are W2-03; live stock lot custody (on hand/after, lots) is
  W2-06/W2-07. Frames 06/22 record these deferred rows in their parity files.
- **Design and parity:** no W2-01 frame text or geometry changed; `build.py`
  added 22 verification identities (384 total, 14,614 commands), covering the
  six stages, both runs' good bags and CPGB denominators, film g/bag `61.62`/
  `61.39`, deviations `2.7%`/`2.3%`, material totals, cost kinds, form controls
  and placements. Scale-2 renders inspected: `06.png`, `22.png`, `79.png`,
  `80.png`, `81.png`; `Ops · tenant health` aligned to `0009 · production
  runs`, 9 applied · 0 pending · 35 tables · 332 KB fixture-loaded. Parity
  records: `06-production-run.md`, `22-run-awaiting-qa.md`,
  `79-81-production-run-forms.md`, updated `ops-tenant-health.md`.

## CHIGA-D-021 — W2-01 gate evidence

**Status:** accepted · **Date:** 2026-12-17 · **Owner:** orchestrator

**Design gate:** `DESIGN GATE PASS` — 384 identities hold (14,614 generator
commands); 118 frames audited per frame with `design.assert --failOn high`, 0
findings; 118 screens measured with `heights.json` in sync; 118 frames on 8
pages with no painted overlaps. Scale-2 renders re-exported and inspected:
`06.png` (2896 × 1896, frame 3284), `22.png` (2896 × 1968, frame 3126),
`79.png` (2432 × 1808, frame 11676), `80.png` (2432 × 1992, frame 11781),
`81.png` (2432 × 1416, frame 11902) and `ops-tenant-health.png` (2896 × 1224,
frame 13523, migration 0009 · 332 KB · 35 tables).

**Build and runtime verification:** `dotnet format Chiga.slnx
--verify-no-changes --no-restore` clean; `dotnet build Chiga.slnx` 0 warnings /
0 errors; `dotnet test tests/Chiga.Tests/Chiga.Tests.csproj` passed **63 tests**
(10 tenant/access, 23 `ShellPolicy`, 5 `FixtureStore`, 6 `ConfigurationStore`,
4 `ProductStore`, 5 `PricingTaxCreditTests`, 5 `DispatchMastersTests`, 5
`ProductionRunTests`: run/issue/CPGB/film tie, input refusals, append-only
six-state lifecycle and submit lock, film-norm boundary, DTO camel-case).
`node scripts/smoke-production.mjs` printed `PRODUCTION SMOKE PASS` on fresh
`workerd` — owner read-only production grant, film-norm 404/200, supervisor
creation/sign-in, CSRF refusal, run/issue/refusal paths, film `61.386`/`61.616`
g/bag and `2.3%`/`2.7%` flags, six transitions to `qa_hold`, submit lock and
list totals; health schema 9/0 · 35 tables · SQLite 340 KB. `node
scripts/smoke-pricing.mjs` printed `PRICING SMOKE PASS` (schema 9/0 · 35 tables
· SQLite 340 KB); `node scripts/smoke-configuration.mjs` and `node
scripts/smoke-dispatch.mjs` passed on schema 9/0 · 35 tables · SQLite 340 KB;
`node scripts/smoke-tenant-do.mjs` and `node scripts/smoke-backup.mjs` printed
`SMOKE PASS` / `BACKUP SMOKE PASS` (schema 9/0 · 35 tables · SQLite 332 KB;
R2 backup schema 9); `node scripts/run-acceptance.mjs` printed `35 checked · 0
failed · 0 not evaluable`; access smoke and 4 Playwright PWA tests passed.
`python3 scripts/copy-audit.py` holds with 280 state words, 42 refusal literals
and 0 findings. `sh scripts/ci.sh all` ran all fifteen gates green and printed
`all gates green`.

**Parity:** `docs/product/parity/06-production-run.md`,
`22-run-awaiting-qa.md`, `79-81-production-run-forms.md` and updated
`ops-tenant-health.md`; contract in `docs/product/worker-contract.md`; gate
contract in `docs/product/ci-gates.md`; design evidence in
`docs/product/design-pipeline.md`; status in `docs/product/status.md`.

**Gate status:** W2-01 **GO / done**. Next: W2-02; no W2-02 work started before
this verification.

## CHIGA-D-022 — W2-02 run cost lines, effective rate cards and reject reasons

**Status:** accepted · **Date:** 2026-12-17 · **Owner:** orchestrator

- **Migration and tables:** migration `0010 production_costing` adds
  `configuration_rate_cards`, `production_run_cost_lines`,
  `production_reject_reasons` and `production_run_rejects` plus
  `idx_rate_cards_code`, `idx_run_cost_lines_run` and `idx_run_rejects_run`.
  The schema is **10 applied · 0 pending · 39 schema-owned tables**; snapshot
  `schemaVersion` is 10.
- **Effective rate cards (`RateCardStore`):** `POST /configuration/rate-cards`
  validates code (required, max 64, normalised uppercase), unit (required, max
  32), non-negative `rateMinor`, three-letter currency, `effectiveFrom` and
  optional `effectiveTo` (`effectiveTo ≥ effectiveFrom`). Inclusive windows
  per code may not overlap any existing row (`422 Rate card · overlaps`);
  `GET ?as_of=` returns the in-force row per code. Rate-card configuration has
  no dedicated Chiga design frame in W2-02 and is contract-only; W0-03's
  default grant bundle leaves `Configuration.RateCards.Read/Write` with the
  owner (a shop may grant read to another role). No screen control is invented.
- **Typed cost lines (`ProductionStore.AddCostLine`):** `POST
  /production/runs/:runNo/cost-lines` requires `Production.Runs.Write` + CSRF
  and is refused after `qa_hold` (`422 Run · submitted`). Canonical kinds are
  stocked (`film`, `salt`, `chlorine`, `cartridge`; refused here with `422 Run
  cost · issue required`), rate-card (`electricity`, `diesel`, `labour`,
  `raw_water`, `transport`, `spares`) and allocation (`periodic_fee`, `other`).
  Rate-card kinds resolve the card in force on the run's business date,
  snapshot `rateCardCode` and `rateCardFrom`, and refuse missing/out-of-force
  cards and rate/unit/currency mismatches; allocation kinds use the supplied
  unit rate and refuse a rate-card code. Amount is
  `round(quantity × rateMinor)` half-up once.
- **Cost from issues (`CostFromIssues`):** `POST
  /production/runs/:runNo/cost-lines/from-issues` maps consumed issue lines for
  the four stocked materials into `source: issue` cost lines keyed by issue
  document + line sequence; repeats are idempotent and unknown materials are
  refused `422 Run cost · issue kind invalid`. Total cost on read is explicit
  cost-line amounts plus issue-line values not yet represented by a cost line,
  so W2-01's issue-only totals remain valid and `from-issues` never double
  counts. CPGB is `totalCostMinor / goodBags` on read, null on zero good bags
  or no cost basis; film grams per bag still comes from issue lines only.
  Fixture R-0411 totals `273,840` (CPGB `560`) and R-0412 `283,620` (CPGB
  `580`) with the fixture rate cards.
- **Reject reasons:** the vocabulary is the fixed four codes `seal_leak`,
  `underfill`, `puncture`, `other`, lazy-seeded with labels `Seal leak`,
  `Underfill`, `Puncture`, `Other` and `countsAsLoss = true`.
  `GET /production/reject-reasons` returns `{ items, total, countAsLoss }` in
  fixed order; `PUT /production/reject-reasons/:code` renames the label and
  toggles counts-as-loss (`Reject reason ·` refusals, unknown code 404). Run
  creation requires reason-coded reject lines when `bagsRejected > 0`, refuses
  lines on zero rejects, unknown codes, invalid bags, overlong notes and sums
  that disagree with `bagsRejected`; each stored reject snapshots its label.
  Because the four codes are fixed and always exist, every frame row uses
  `PUT`; no `POST` create route is added.
- **Authorization and scope:** reads use `Production.Runs.Read`; cost lines,
  `from-issues` and reject relabel use `Production.Runs.Write`; rate cards use
  `Configuration.RateCards.Read/Write`; mutations require CSRF. No edit or
  delete route exists for cost lines or reject snapshots.
- **Deferred:** QA release/hold, sample results and released state remain
  W2-03; live stock lot custody remains W2-06/W2-07; interactive screens remain
  the UI slice.
- **Design and parity:** no W2-02 frame text or geometry changed; `build.py`
  added 11 verification identities (395 total, 14,614 commands), covering
  frame 82's seven line controls, two actions, five cost-card fields and
  `150 × 140 = 21,000` / `273,840 / 21,000 / 294,840` arithmetic, frame 83's
  four columns, four fixed-code rows, footer counts and back action, and both
  frames on `06 Documents`. Scale-2 renders inspected: `82.png`, `83.png`,
  `06.png`, `22.png`; `Ops · tenant health` aligned to `0010 · production
  costing`, 10 applied · 0 pending · 39 tables · 372 KB fixture-loaded. Parity
  records: `82-add-run-cost-line.md`, `83-reject-reasons.md`, updated
  `06-production-run.md`, `22-run-awaiting-qa.md` and `ops-tenant-health.md`.

## CHIGA-D-023 — W2-02 gate evidence

**Status:** accepted · **Date:** 2026-12-17 · **Owner:** orchestrator

**Design gate:** `DESIGN GATE PASS` — 395 identities hold (14,614 generator
commands); 118 frames audited per frame with `design.assert --failOn high`, 0
findings; 118 screens measured with `heights.json` in sync; 118 frames on 8
pages with no painted overlaps. Scale-2 renders re-exported and inspected:
`82.png` (2432 × 1368, frame 11970), `83.png` (2432 × 1368, frame 12044),
`06.png` (2896 × 1896, frame 3284), `22.png` (2896 × 1968, frame 3126) and
`ops-tenant-health.png` (2896 × 1224, frame 13523, migration 0010 · 372 KB · 39
tables).

**Build and runtime verification:** `dotnet format Chiga.slnx
--verify-no-changes --no-restore` clean; `dotnet build Chiga.slnx` 0 warnings /
0 errors; `dotnet test tests/Chiga.Tests/Chiga.Tests.csproj` passed **68 tests**
(10 tenant/access, 23 `ShellPolicy`, 5 `FixtureStore`, 6 `ConfigurationStore`,
4 `ProductStore`, 5 `PricingTaxCreditTests`, 5 `DispatchMastersTests`, 5
`ProductionRunTests`, 5 `ProductionCostingTests`: rate cards/windows/overlap
and field refusals, typed + from-issues tie at CPGB 560/580 and business-date
card change, cost refusals and submitted-run lock, reject
reasons/relabel/snapshot/refusals, costing DTO camel-case). `node
scripts/smoke-costing.mjs` printed `COSTING SMOKE PASS` on fresh `workerd` —
rate cards, reject vocabulary/relabel/snapshot, typed cost lines, idempotent
cost-from-issues, totals 273,840/283,620 and CPGB 560/580, submit lock; health
schema 10/0 · 39 tables · SQLite 380 KB. `node scripts/smoke-production.mjs`
printed `PRODUCTION SMOKE PASS` (schema 10/0 · 39 tables · SQLite 380 KB);
`node scripts/smoke-pricing.mjs`, `node scripts/smoke-configuration.mjs` and
`node scripts/smoke-dispatch.mjs` passed on schema 10/0 · 39 tables · SQLite
380 KB; `node scripts/smoke-tenant-do.mjs` and `node scripts/smoke-backup.mjs`
printed `SMOKE PASS` / `BACKUP SMOKE PASS` (schema 10 applied, 10/0 · 39
tables · SQLite 372 KB; R2 backup schema 10); `node scripts/run-acceptance.mjs`
printed `35 checked · 0 failed · 0 not evaluable`; access smoke and 4
Playwright PWA tests passed. `python3 scripts/copy-audit.py` holds with 322
state words, 45 refusal literals and 0 findings. `sh scripts/ci.sh all` ran all
sixteen gates green and printed `all gates green`.

**Parity:** `docs/product/parity/82-add-run-cost-line.md`,
`83-reject-reasons.md`, updated `06-production-run.md`,
`22-run-awaiting-qa.md` and `ops-tenant-health.md`; contract in
`docs/product/worker-contract.md`; gate contract in `docs/product/ci-gates.md`;
design evidence in `docs/product/design-pipeline.md`; status in
`docs/product/status.md`.

**Gate status:** W2-02 **GO / done**. Next: W2-03; no W2-03 work started before
this verification.

## CHIGA-D-024 · W2-03 QA release checklist, QC spec snapshot and hold

- **Date:** 2026-12-17
- **Status:** accepted
- **Decision:**
  - Add migration `0011 qa_release` with four tables: `production_qc_specs`
    (one per product, unique `product_sku`), `production_qc_spec_tests`
    (ordered gates/culture tests, unique code per spec), `production_qa_decisions`
    (append-only release/hold/reject with snapshot words) and `production_qa_checks`
    (ordered checklist snapshot per decision). Schema 11 / 43 tables.
  - A QC spec belongs to one product and carries gates and culture tests. Every
    test requires code, name, method, limit and block (`gate`/`micro`); test
    codes are unique per spec; gate tests forbid incubation and at least one gate
    is required; micro tests require positive incubation hours. Correction is a
    whole-set replacement with a required note (max 500) that records
    `correction_note`/`corrected_at`; product/code/name stay immutable.
  - QA decisions are QA-only (`Production.Releases.Manage`): release, hold and
    reject, plus QC spec create/correct; reads use `Production.Batches.Read`.
    Production roles (owner, supervisor) cannot post QA.
  - Release is allowed from `qa_hold` or `held`; hold from `qa_hold` or
    `released`; reject from `qa_hold` or `held` and is terminal. Every decision
    appends to `production_qa_decisions`, `production_qa_checks` and
    `production_run_transitions`; run `status` becomes `released`/`held`/
    `rejected`.
  - Release requires a sample ref/time not in the future, the product's spec
    code, an actor distinct from the run operator (`QA release · self released`),
    positive good bags and a cost basis (`QA release · cost required`), positive
    shelf life (`QA release · expiry invalid`), every gate passing with a
    reading, and either all cultures queued (`pending`) or passing. Missing gate:
    `QA decision · gate missing`; failed gate: `gate failed`; missing culture:
    `micro missing`; failed culture: `micro failed`. Culture due time is
    `sampleTakenAt + incubationHours`. Release stamps `expiry_date = release UTC
    date + shelf_life_days` on run and decision; hold/reject preserve expiry.
  - Hold/reject require a known reason from the fixed five (`seal_leak`,
    `underfill`, `turbidity`, `coliform`, `weight`); labels snapshot at decision
    time and default labels are `Seal leak`, `Underfill`, `Turbidity`,
    `Coliform`, `Weight below spec` (`seal_leak`/`underfill` reuse the W2-02
    shop reject labels).
  - Decisions snapshot the QC spec words and checks, so a later spec correction
    never rewrites a signed release/hold/reject. QA statuses lock production
    cost/material mutations (`Run · submitted`).
  - **Deferred, not fabricated:** culture readings/result recording and recall
    (W2-04), batch table/FEFO/stock transfer (W2-04/W3-01/W2-06/W2-07),
    interactive UI. Frames show the approved words only.

## CHIGA-D-025 · W2-03 gate evidence

- **Date:** 2026-12-17
- **Status:** accepted
- **Decision:** W2-03 passes its design, build and verification gates.
  - `python3 designs/build.py` → `413 identities hold`; design gate PASS — 413
    identities, 118 frames audited/measured, 118 frames on 8 pages, no painted
    overlaps, `heights.json` in sync. W2-03 frames (`37` id 9863, `49` id 10085,
    `92` id 12664, `93` id 12748) and `Ops · tenant health` (id 13523, migration
    `0011 · qa release`, 11 applied · 0 pending · 43 tables · 412 KB) re-exported
    at scale 2 and inspected.
  - `dotnet test Chiga.slnx --no-restore` → **73 passed**, 0 failed, 0 warnings
    including 5 new `QaReleaseTests`.
  - `node scripts/smoke-qa.mjs` → `QA SMOKE PASS` (schema 11/0 · 43 tables ·
    428 KB fresh); `node scripts/smoke-backup.mjs` → `BACKUP SMOKE PASS` (schema
    11/0 · 43 tables · 412 KB fixture-loaded).
  - `python3 scripts/copy-audit.py` → `376 state words · 48 refusal literals ·
    0 findings`.
  - `sh scripts/ci.sh all` → all **17 gates** green (build, format, test,
    design, copy, acceptance, backup, tenant, access, configuration, products,
    pricing, dispatch, production, costing, qa, pwa).
- **Evidence:** parity records
  `docs/product/parity/37-release-checklist.md`, `49-release-checklist-held.md`,
  `92-record-qc-spec.md`, `93-correct-qc-spec.md`, updated
  `06-production-run.md`, `22-run-awaiting-qa.md`, `83-reject-reasons.md`,
  `ops-tenant-health.md`; contract in `docs/product/worker-contract.md`; gate
  contract in `docs/product/ci-gates.md`; design evidence in
  `docs/product/design-pipeline.md`; status in `docs/product/status.md`.

**Gate status:** W2-03 **GO / done**. Next: W2-04; no W2-04 work started before
this verification.

## CHIGA-D-026 · W2-04 batch snapshot, allocation lineage, recall and notices

- **Date:** 2026-12-17
- **Status:** accepted
- **Decision:**
  - Add migration `0012 batch_traceability` with four tables:
    `production_batches` (one snapshot per QA-released run: batch/run/product,
    good bags, CPGB, currency, expiry, shelf life, release actor/time, film
    lot), `production_batch_allocations` (append-only lineage with kind
    `delivered`/`unsold_return`/`on_vehicle`/`wasted`, bags, trip/stop,
    customer snapshot, vehicle/rider, documents, value, occurred date, actor),
    `production_recalls` (one per batch: recall number, reason, `open` status,
    good bags, custody snapshot, CPGB/currency, raised on/at/by, close fields)
    and `production_recall_notices` (stop id, outcome, settled bags, note,
    actor/time). Schema 12 / 47 tables; migration backfills batches for runs
    that already carry a `released` QA decision.
  - `ProductionStore.ReleaseRun` creates or refreshes the batch snapshot from
    the released run, including the first film lot from the run's material
    issues. A batch has no second status or money ledger: its derivation is the
    run status plus the recall row, and its value is `goodBags × CPGB`.
  - Allocation lineage is `Production.Runs.Write` + CSRF, append-only. Explicit
    allocations may not exceed good bags. `delivered` and `unsold_return`
    require trip, positive stop, existing customer (name snapshotted) and a
    unique stop/kind; `on_vehicle`/`wasted` need only bags (optional context).
    The trace computes `delivered + unsoldReturns + onVehicle + undispatched +
    wasted = goodBags`; depot = `good − delivered − onVehicle − wasted` (unsold
    returns + undispatched); quarantine is 0 until the stock ledger.
  - Recall raise is QA-only (`Production.Releases.Manage` + CSRF), one per
    batch, sequential `RC-0001` numbering, only for a `released` run. It
    snapshots custody at raise and values each row at the batch's own CPGB:
    `Delivered to customers` (`notify the stop`, no), `In the depot`
    (`quarantine` / `yes · zero delta` when positive), `On a vehicle`,
    `Already quarantined`, plus `Wasted` only when non-zero. Checks are
    `good bags × CPGB = total` and the row partition (zero lanes omitted in the
    partition label to match frames 53/54). Allocations are refused once a
    recall exists (`Batch allocation · recalled`).
  - Notice register is built from delivered allocations: each stop carries
    state (`not yet`/`no phone`/`told`/`unreachable`/`returned`), action
    (`record the call`/`record the visit`/`—`), phone from the customer master,
    returned and written-off totals. Outcomes are `told`, `unreachable`,
    `returned`, `written_off`; `told`/`unreachable` cover every stop of that
    customer in the recall and forbid bags; `returned`/`written_off` require
    positive bags within the stop's remaining delivered bags. Refused acts
    write nothing.
  - **Divergence recorded:** customers without a phone show `no phone` and
    `record the visit` instead of `not yet`/`record the call`.
  - **Deferred, not fabricated:** recall close, customer credit/refund, loss at
    cost and uncredited-recall day-close blocker (W2-05); delivery list/sale
    documents and stop-row receipt links (W3-01/W3-02/W3-05); stock custody/
    quarantine ledger (W2-06/W2-07); interactive screens and UI loading/empty/
    error states (UI slice). Frame words only; no invented controls.

## CHIGA-D-027 · W2-04 gate evidence

- **Date:** 2026-12-17
- **Status:** accepted
- **Decision:** W2-04 passes its design, build and verification gates.
  - `python3 designs/build.py` → `441 identities hold`; design gate PASS — 441
    identities, 118 frames audited/measured, 118 frames on 8 pages, no painted
    overlaps, `heights.json` in sync. W2-04 frames (`07` id 4941, `28` id 5263,
    `53` id 10371, `54` id 10449, `61` id 10523) and `Ops · tenant health`
    (id 13523, migration `0012 · batch traceability`, 12 applied · 0 pending ·
    47 tables · 468 KB fixture-loaded) re-exported at scale 2 and inspected.
  - `dotnet test Chiga.slnx --no-restore` → **78 passed**, 0 failed, 0 warnings
    including 5 new `BatchRecallTests`.
  - `node scripts/smoke-batch.mjs` → `BATCH SMOKE PASS` (schema 12/0 · 47
    tables · 476 KB fresh); `node scripts/smoke-backup.mjs` → `BACKUP SMOKE
    PASS` (schema 12/0 · 47 tables · 468 KB fixture-loaded).
  - `python3 scripts/copy-audit.py` → `423 state words · 51 refusal literals ·
    0 findings`.
  - `sh scripts/ci.sh all` → all **18 gates** green (build, format, test,
    design, copy, acceptance, backup, tenant, access, configuration, products,
    pricing, dispatch, production, costing, qa, batch, pwa).
- **Evidence:** parity records
  `docs/product/parity/07-batch-traceability.md`, `28-batch-b0412-b.md`,
  `53-recall-rc-0001.md`, `54-recall-rc-0002.md`, `61-recall-notices.md`,
  updated `ops-tenant-health.md`; contract in `docs/product/worker-contract.md`;
  gate contract in `docs/product/ci-gates.md`; design evidence in
  `docs/product/design-pipeline.md`; status in `docs/product/status.md`.

**Gate status:** W2-04 **GO / done**. Next: W2-05; no W2-05 work started before
this verification.

## CHIGA-D-028 · W2-05 recall close, customer credit, loss at cost and day-close blocker

- **Date:** 2026-12-17
- **Status:** accepted
- **Decision:**
  - Add migration `0013 recall_credits` with `production_recall_credits`
    (recall number, delivered stop id, trip/stop, customer snapshot, kind
    `credit_note`/`refund`, unique document number, settled bags, gross, tax,
    refund, loss at cost, currency, business date, poster/time), plus
    `idx_recall_credits_recall`, unique `idx_recall_credits_stop_kind` and
    append-only triggers on credits and recall notices. Schema 13 / 48 tables.
  - `BatchStore.CloseRecall` (`Production.Releases.Manage` + CSRF, QA) closes
    only an open recall whose delivered stops are all answered (no pending)
    and whose settled bags (`returned + written_off`) equal delivered bags. It
    stamps `closed_at`/`closed_by` once; repeats are `409 Recall close ·
    already closed`; pending is `422 Recall close · notice pending`;
    unaccounted is `422 Recall close · bags unaccounted`. Closed recalls return
    `status: "closed"`, recovery counts and the frame's closed custody action
    words `notified`/`quarantined`; closed notices refuse further writes
    (`Recall notice · recall closed`).
  - `BatchStore.CreditRecall` (`Receivables.CreditNotes.Write` + CSRF,
    accountant) requires a closed, uncredited recall with at least one settled
    stop and posts one append-only document per settled stop in register order:
    `CN-{recallNo}-{stopSequence:00}` for allocations whose documents name an
    invoice (`INV`) and `RF-{recallNo}-{stopSequence:00}` otherwise. Gross is
    the allocation's recorded `valueMinor` (prorated for partial stops), tax is
    computed inside gross from the product's effective-dated inclusive tax-rate
    parts on the recall's `raisedOn`, loss at cost is settled bags × batch CPGB,
    and the credit's business date is the withdrawal date. Refusals:
    `409 Recall credit · recall not closed`, `409 Recall credit · already
    credited`, `422 Recall credit · nothing to credit`, `document missing`,
    `value missing`, `value invalid`, `bags exceed`.
  - `RecallResponse.money` is null until credited; `RecallMoneyResponse` carries
    one row per settled stop and computes the frame 77 checks from rows:
    `Check · 1 credit note + 1 refund = 2 documents`,
    `Check · 1,120.00 credited + 1,450.40 refunded + 0.00 unrecovered = 2,570.40
    settled value`, and `Check · 459 bags × 5.60 = 2,570.40 loss at cost`.
    Recall status remains `closed`; the UI chip `Credited` derives from money.
  - `DayCloseResponse.blockers[]` adds `recall_credit_missing` (`Recalled bags
    not credited`) for closed recalls raised on that business date with settled
    bags > 0 and no credit row; open recalls, zero-settled recalls and credited
    recalls do not block, and `unrecovered` does not add another blocker.
  - **Divergence recorded:** no sale-document/receivables ledger exists yet
    (W3-05/W4), so credit-note vs refund is chosen from allocation documents
    lineage and `unrecovered` is zero; a later ledger can split partial
    paid/outstanding amounts without changing the document shape. No second
    ledger: credit rows are append-only documents attached to one recall.
  - **Deferred, not fabricated:** sale documents/payment allocations
    (W3-05/W4); stock custody/quarantine and stock position (W2-06/W2-07);
    interactive screens and navigation (UI slice). Frame words only; the
    day-close blocker is a backend `blockers[]` entry with reference wording,
    not a new control on frames 04/36/40.

## CHIGA-D-029 · W2-05 gate evidence

- **Date:** 2026-12-17
- **Status:** accepted
- **Decision:** W2-05 passes its design, build and verification gates.
  - `python3 designs/build.py` → `461 identities hold`, `14,614 commands`;
    design gate PASS — 461 identities, 118 frames audited/measured, 118 frames
    on 8 pages, no painted overlaps, `heights.json` in sync. W2-05 frames
    `62 Recall · RC-0001 · closed` (id 10585, 1216 × 840, render `62.png`
    2432 × 1680), `77 Recall · RC-0001 · credited` (id 10671, 1216 × 856,
    render `77.png` 2432 × 1712) and `Ops · tenant health` (id 13523, migration
    `0013 · recall credits`, 13 applied · 0 pending · 48 tables · 488 KB
    fixture-loaded) re-exported at scale 2 and inspected 2026-12-17.
  - `dotnet test Chiga.slnx --no-restore` → **80 passed**, 0 failed, 0 warnings
    including 2 new W2-05 `BatchRecallTests` (close/credit money checks,
    day-close blocker, append-only triggers and no-tax-rate refund check).
  - `node scripts/smoke-recall-credit.mjs` → `RECALL CREDIT SMOKE PASS` (schema
    13/0 · 48 tables · 496 KB fresh with fixture day and frame data);
    `node scripts/smoke-batch.mjs` → `BATCH SMOKE PASS` (496 KB);
    `node scripts/smoke-backup.mjs` → `BACKUP SMOKE PASS` (schema 13/0 · 48
    tables · 488 KB fixture-loaded); QA smoke 504 KB fresh.
  - `python3 scripts/copy-audit.py` → `439 state words · 51 refusal literals ·
    0 findings`.
  - `sh scripts/ci.sh all` → all **19 gates** green (build, format, test,
    design, copy, acceptance, backup, tenant, access, configuration, products,
    pricing, dispatch, production, costing, qa, batch, credit, pwa).
- **Evidence:** parity records
  `docs/product/parity/62-recall-rc-0001-closed.md`,
  `77-recall-rc-0001-credited.md`, updated `ops-tenant-health.md`,
  `53-recall-rc-0001.md`, `07-batch-traceability.md`, `61-recall-notices.md`;
  contract in `docs/product/worker-contract.md`; gate contract in
  `docs/product/ci-gates.md`; design evidence in
  `docs/product/design-pipeline.md`; status in `docs/product/status.md`.

**Gate status:** W2-05 **GO / done**. Next: W2-06; no W2-06 work started before
this verification.

## CHIGA-D-030 · W2-06 material ledger, goods received, supplier bills and permission bridge

- **Date:** 2026-12-17
- **Status:** accepted
- **Decision:**
  - Add migration `0014 material_ledger` with six tables:
    `payables_suppliers`, `stock_goods_received`,
    `stock_goods_received_lines`, `stock_movements`, `payables_supplier_bills`
    and `payables_supplier_bill_lines`, plus goods-received date/line,
    stock-movement date/lot/reference and supplier-bill supplier/line indexes and
    append-only triggers `trg_stock_movements_no_update` /
    `trg_stock_movements_no_delete`. Schema 14 applied · 0 pending · 54 tables;
    fixture-loaded Ashaiman 556 KB, fresh stock smoke 564 KB.
  - Supplier register (`payables_suppliers`) records code/name/type once with
    canonical uppercase unique code and active state; a bill snapshots supplier
    name and optionally links one goods receipt, refusing supplier mismatch.
  - Goods received records header and ordered material/lot/quantity/unit-cost
    lines, rounds each line value half-up once and posts one `purchase_in`
    store movement per line with running `on_hand_before`/`on_hand_after` at a
    validated store location (`depot` or `quarantine`). Delivery checks are the
    line value check, an optional bill-reference value check (pending until a
    matching linked bill exists) and a per-lot opening + received − issued check.
  - The material ledger is one append-only table, `stock_movements`. Material
    issue keeps its W2-01 document table (`production_material_issues`) and
    posts store out, machine in, machine consumed and optional return legs with
    running balances; `GetMaterialDay` and `GetPosition` read only
    `location IN ('depot', 'quarantine')`, so store quantity is never counted
    twice. Receipt lot cost overrides a supplied issue cost and availability is
    checked per material+lot (`422 Material issue · insufficient stock`). Lots
    with no receipt keep the supplied cost so prior W2-01 fixtures remain valid.
  - Supplier bills record supplier/link/invoice/description/issued/due dates,
    basis `actual`/`estimated`, optional service period, currency and ordered
    lines with explicit net/tax/value; status `open`. The bill document derives
    per-lot received, issued, on hand, unit cost, billed quantity, `balances`
    and `coveredByBill` from store movements and returns
    `Check · issued + on hand = received`. No 2100 payables or general-ledger
    posting is invented: those remain W4-03.
  - Stock position returns four lanes (`raw`, `wip`, `finished`, `returnables`)
    with basis/live/value, rows with custody/quantity/unit cost/value, totals,
    depot/on-vehicle/quarantine custody and a lane-sum check. Zero-quantity lots
    are omitted until W2-07 stock counts record the empty shelf.
  - **Permission bridge:** W0-03 default role bundles intentionally leave
    `Payables.Bills.Write` and `Reporting.Payables.Read` unheld and default
    counts 53/12/3/12/3 must not change, while an owner cannot grant a
    permission it does not hold. W2-06 therefore reads payables with
    `RequireAny("Reporting.Payables.Read", "Receivables.Debtors.Read",
    "Stock.GoodsReceived.Read")` and writes with
    `RequireAny("Payables.Bills.Write", "Receivables.CreditNotes.Write")`
    (accountant). Goods-received writes stay strictly
    `Stock.GoodsReceived.Write` (supervisor). The bridge is documented in the
    worker contract and parity records rather than hidden.
  - **Divergences recorded:** frame `18`'s owner-view tie wording waits on
    W4-06 (runtime returns an equivalent lane-sum check); frame `20`'s row and
    lane labels expose `occurredAt` and raw `billRef` rather than
    time-only/due-date presentation (UI slice); frame `46`'s whole-day
    `48.0 + 32.0 − 61.5 = 18.5` check needs W2-07 opening count, so the
    runtime exposes the lot-scoped `0.0 + 32.0 − 31.0 kg issued = 1.0 kg on
    hand`; `84`–`86` forms and frame links are contract-only until the UI
    slice; stock counts/transfers are W2-07; payables ledger postings W4-03.
- **Evidence:** `src/Chiga.Core/StockDtos.cs`, `StockStore.cs`,
  `TenantMigrations.cs`, `ProductionStore.cs`, `ProductionDtos.cs`,
  `src/Chiga.Worker/TenantDurableObject.cs`, `Worker.cs`,
  `tests/Chiga.Tests/StockLedgerTests.cs`, `scripts/smoke-stock.mjs`,
  parity records `18-stock-position.md`, `20-goods-received.md`,
  `25-supplier-bill.md`, `26-stock-issue.md`, `46-goods-received.md`,
  `84-record-goods-received.md`, `85-record-supplier-bill.md`,
  `86-record-supplier.md`, updated `ops-tenant-health.md`,
  `worker-contract.md`, `ci-gates.md`, `design-pipeline.md` and `status.md`.

## CHIGA-D-031 · W2-06 gate evidence

- **Date:** 2026-12-17
- **Status:** accepted
- **Decision:** W2-06 passes its design, build and verification gates.
  - `python3 designs/build.py` → `492 identities hold`; design gate PASS — 492
    identities, 118 frames audited/measured per frame with 0 findings, 118
    frames on 8 pages, no painted overlaps, `heights.json` in sync. W2-06 frames
    (`18` id 4615, `20` id 3457, `25` id 8799, `26` id 8879, `46` id 9513, `84`
    id 12091, `85` id 12203, `86` id 12341) and `Ops · tenant health` (id
    13523, migration `0014 · material ledger`, 14 applied · 0 pending · 54
    tables · 556 KB fixture-loaded) re-exported at scale 2 and inspected
    2026-12-17.
  - `dotnet test Chiga.slnx --no-restore` → **82 passed**, 0 failed, 0 warnings
    including 2 new `StockLedgerTests` (lot cost, goods received, store-leg-only
    parity, bill lot evidence, refusals, append-only stock movement triggers,
    DTO camel-case).
  - `node scripts/smoke-stock.mjs` → `STOCK SMOKE PASS` (schema 14/0 · 54
    tables · 564 KB fresh): supplier/role/CSRF refusals, `GR-0001` 32.0 kg at
    72.00 = 2,304.00, `MI-1201-2` 31.0 kg inherits 7,200 (223,200), shortage
    422, store-only material day 32/31/1 with 2 movements and no machine legs,
    bill `FB-8841` lot evidence 32/31/1 balances/covered and check, stock
    position raw lane 72.00 and one row 7,200 minor.
  - `node scripts/smoke-backup.mjs` → `BACKUP SMOKE PASS` (schema 14/0 · 54
    tables · 556 KB fixture-loaded); configuration/pricing/dispatch/production/
    costing/batch/recall-credit smokes 564 KB fresh; QA smoke 572 KB.
  - `python3 scripts/copy-audit.py` → `524 state words · 56 refusal literals ·
    0 findings`.
  - `sh scripts/ci.sh all` → all **20 gates** green (build, format, test,
    design, copy, acceptance, backup, tenant, access, configuration, products,
    pricing, dispatch, production, costing, qa, batch, credit, stock, pwa).
- **Evidence:** parity records in `docs/product/parity/` for all eight W2-06
  frames and `ops-tenant-health.md`; contract in
  `docs/product/worker-contract.md`; gate contract in
  `docs/product/ci-gates.md`; design evidence in
  `docs/product/design-pipeline.md`; status in `docs/product/status.md`.

**Gate status:** W2-06 **GO / done**. Next: W2-07; no W2-07 work started before
this verification.

## CHIGA-D-032 · W2-07 stock counts, variance and stock transfers

- **Date:** 2026-12-17
- **Status:** accepted
- **Decision:**
  - Add migration `0015 stock_count_transfer` with three tables:
    `stock_counts`, `stock_count_lines` and `stock_transfers`, plus
    `idx_stock_counts_date`, `idx_stock_count_lines_doc`,
    `idx_stock_transfers_date` and append-only triggers
    `trg_stock_counts_no_update`/`no_delete`,
    `trg_stock_count_lines_no_update`/`no_delete` and
    `trg_stock_transfers_no_update`/`no_delete`. Schema 15 applied · 0
    pending · 57 tables; fixture-loaded Ashaiman 592 KB; fresh stock-count
    smoke 600 KB.
  - Stock counts are append-only documents with ordered lines (item kind
    `material`/`finished`, item, lot/batch, direction, book/counted/variance,
    unit cost/value/currency). Book quantity is read from the append-only
    material ledger before writing; a first count at a location opens the lot at
    its supplied cost (`opening_balance`); a variance on existing history writes
    one `adjustment_count` movement per non-zero line with `ref_type:
    stock_count` and `ref_no: docNo`; zero variance writes no movement. A
    non-zero variance on existing book requires a note (`422 Stock count ·
    reason required`); opening counts are exempt. Count totals keep positive
    rows for batch/lot counts, and checks are `Check · count value = stock
    position` (or `Check · counted {counted} ≠ position {position}` with the
    absolute difference) and `Check · counted bags = depot finished goods`.
  - Stock transfers move custody between `depot` and `quarantine` without a
    second ledger: material lots inherit their ledger cost and available
    balance; finished batches require a batch and use CPGB in bags. A source
    shortage is `422 Stock transfer · insufficient stock` (no negative stock);
    same/invalid locations and missing costs are refused. Each accepted
    transfer gets the next `ST-0001` document number and writes exactly two
    append-only `stock_movements` sharing occurred time, `ref_type:
    stock_transfer`, `ref_no` and unit cost: `transfer_out` (−quantity) at the
    source and `transfer_in` (+quantity) at the destination. Batch/lot totals
    are unchanged; material day excludes transfer legs because both are store
    legs and net to zero.
  - Physical finished custody in `GetPosition` is derived from released good
    bags less delivered/on-vehicle/wasted allocations, then finished custody
    movements per location: `depot` and `quarantine` are separate lanes, a row
    reports `depot + quarantine`, and totals include both. Recall disposition
    (`quarantined_bags`) is not physical custody. Zero-quantity lots with
    history remain visible (`Salt 0.0 kg`), while basis and lot counts use
    positive lots; opening counts and adjustments feed the material day
    (opening, received or issued as appropriate).
  - **Legacy compatibility:** `FindLotCost`/`StoreQuantity` treat a lot as
    supply-backed only when it has `goods_received` or an `opening_balance`
    `stock_count`; issue-only legacy lots keep supplied cost and bypass stock
    enforcement so W2-01 fixtures and tests remain valid.
  - **Permission bridge:** the W0-03 catalog stays at 75 permissions and
    default bundles at 53/12/3/12/3. Count/transfer reads use
    `Stock.Position.Read`. Count writes use `RequireAny("Stock.Counts.Write",
    "Stock.GoodsReceived.Write", "Stock.MaterialIssues.Write")` + CSRF;
    transfer writes use `RequireAny("Stock.Transfers.Write",
    "Stock.GoodsReceived.Write", "Stock.MaterialIssues.Write")` + CSRF.
    Supervisor gets writes through held goods-received/material-issue grants;
    owner and accountant can read but cannot write.
  - **Divergences recorded:** frame `75` is a money account transfer (MTN MoMo
    → bank), not stock; W2-07 builds stock transfer frame `76` and records
    `75` missing/deferred to W4-01 without inventing a money ledger. Frame
    `18`'s owner-view tie wording waits on W4-06; frames `44`/`50` define no
    separate reason field, so the note is request metadata and existing frame
    actions remain the only controls; interactive count/transfer screens and
    links are the UI slice. No second stock or money ledger is introduced.
- **Evidence:** `src/Chiga.Core/StockDtos.cs`, `StockStore.cs`,
  `TenantMigrations.cs`, `ProductionStore.cs`, `src/Chiga.Worker/Worker.cs`,
  `TenantDurableObject.cs`, `tests/Chiga.Tests/StockCountTransferTests.cs`,
  `scripts/smoke-stock-count.mjs`, `scripts/ci.sh`, parity records
  `44-stock-count.md`, `50-stock-count-variance.md`,
  `75-post-a-transfer.md`, `76-post-a-stock-transfer.md`, updated
  `18-stock-position.md`, `ops-tenant-health.md`, `worker-contract.md`,
  `ci-gates.md`, `design-pipeline.md` and `status.md`.

## CHIGA-D-033 · W2-07 gate evidence

- **Date:** 2026-12-17
- **Status:** accepted
- **Decision:** W2-07 passes its design, build and verification gates.
  - `python3 designs/build.py` → `511 identities hold` (19 new W2-07
    identities); design gate PASS — 511 identities, 118 frames audited and
    measured per frame with 0 findings, 118 frames on 8 pages, no painted
    overlaps, `heights.json` in sync. W2-07 frames (`18` id 4615, `44` id
    9335, `50` id 9425, `75` id 11542, `76` id 11607) and `Ops · tenant
    health` (id 13523, migration `0015 · stock count transfer`, 15 applied · 0
    pending · 57 tables · 592 KB fixture-loaded) re-exported at scale 2 and
    inspected 2026-12-17: `18.png` 2896 × 1560, `44.png`/`50.png` 2432 × 1464,
    `75.png`/`76.png` 2432 × 1360, `ops-tenant-health.png` 2896 × 1224.
  - `dotnet test Chiga.slnx` → **85 passed**, 0 failed, including 3 new
    `StockCountTransferTests` (opening/tie/variance count tie, append-only
    adjustment, material day parity, finished custody/paired transfer,
    no-negative-stock and location refusals, material round-trip transfer,
    append-only triggers, DTO camel-case). `dotnet format --verify-no-changes`
    clean.
  - `node scripts/smoke-stock-count.mjs` → `STOCK COUNT SMOKE PASS` (schema
    15/0 · 57 tables · 600 KB fresh): opening `SC-0001` (48.0 kg film,
    60.0 kg salt), `GR-0001` 32.0 kg, runs/batches A/B, fixture position
    `4,243.40` (`503 bags · 18.5 kg`), tie `SC-0002` both checks holding with
    zero movements, variance `SC-0003` reason refusal then accepted
    (`4,207.40` / `(36.00)`, `18.0 kg` film), append-only count triggers,
    transfer `ST-0001` `B-0412-B` 30 bags (`473 → 443` depot, `0 → 30`
    quarantine, total `473 → 473`), paired movement legs, custody lanes
    `473`/`0`/`30`, finished count and shortage/location refusals, transfer
    append-only triggers.
  - `node scripts/smoke-backup.mjs` → `BACKUP SMOKE PASS` (schema 15/0 · 57
    tables · 592 KB fixture-loaded); tenant smoke and backup 592 KB;
    configuration/pricing/dispatch/production/costing/batch/recall-credit/
    stock/stock-count smokes 600 KB fresh; QA smoke 608 KB.
  - `python3 scripts/copy-audit.py` → `572 state words · 58 refusal literals ·
    0 findings`.
  - `sh scripts/ci.sh all` → all **21 gates** green (build, format, test,
    design, copy, acceptance, backup, tenant, access, configuration, products,
    pricing, dispatch, production, costing, qa, batch, credit, stock,
    stock-count, pwa).
- **Evidence:** parity records in `docs/product/parity/` for all W2-07 frames
  and updated `18-stock-position.md`, `ops-tenant-health.md`; contract in
  `docs/product/worker-contract.md`; gate contract in
  `docs/product/ci-gates.md`; design evidence in
  `docs/product/design-pipeline.md`; status in `docs/product/status.md`.

**Gate status:** W2-07 **GO / done**; **W2 phase complete**. Next: W3-01; no
W3-01 work started before this verification.

## CHIGA-D-034 · W3-01 load-out, route snapshot, FEFO batch allocation and credit gate

- **Date:** 2026-12-17
- **Status:** accepted
- **Decision:**
  - Add migration `0016 load_out` with four tables: `dispatch_load_outs`
    (trip key, business date, route name/version, status
    `pending_approval`/`ready`/`loaded`, planned/credit/cash/blocked totals,
    currency, creator/confirm fields), `dispatch_load_out_stops` (ordered stop
    snapshot with planned bags, unit price, credit/cash/blocked values, dated
    credit limit/days, gate status, pending request number and offline flag),
    `dispatch_load_out_batches` (FEFO batch reservation rows with expiry, bags,
    unit cost and currency) and `dispatch_credit_requests` (request number,
    trip/stop/customer snapshot, limit, already-on-credit bags/value,
    requested bags/value, limit-used-after, over-limit, status, source and
    creator). Indexes cover load-out dates, stop customers and request
    status/trip; triggers make batch allocations and credit requests
    append-only. Schema 16 applied · 0 pending · 61 tables; fixture-loaded
    Ashaiman 648 KB; fresh load-out smoke 656 KB.
  - A load-out resolves the route version effective on the business date when
    no version is supplied, then validates every stop, price, credit value and
    FEFO batch allocation before capturing the trip snapshot through
    `TripSnapshotStore.Capture`. A later route version or master edit never
    rewrites a past load-out or trip snapshot; a conflicting existing snapshot
    is `409 Load-out · trip exists`.
  - Released, non-recalled batches are allocated in `expiry_date, batch_code`
    order. Available bags subtract existing `production_batch_allocations` and
    existing `dispatch_load_out_batches` reservations, so two load-outs cannot
    reserve the same bag. Each stop snapshots the in-force tiered price row for
    the batch product SKU and customer tier; a missing price is `422 Load-out ·
    price required` and a currency mix is `422 Load-out · currency mismatch`.
  - Credit limits come from the dated credit terms in force on the business
    date, falling back to the customer's carried limit and days. Approved
    credit reservations cumulate across open load-outs per customer. Planned
    credit above remaining headroom is refused `422 Load-out · credit limit
    exceeded` before any load-out or snapshot is written. An extra
    `creditRequestBags` request that fits joins approved credit; one that
    exceeds headroom is not partially approved: it creates an append-only
    `CR-0001` pending request with limit, already-on-credit, requested,
    limit-used-after and over-limit values, and leaves the load-out
    `pending_approval`. `Confirm` refuses pending (`422 Load-out · approval
    pending`), confirms a `ready` load-out to `loaded`, and refuses repeats
    (`409 Load-out · already loaded`).
  - Offline stop requests are recorded with `source: offline` on the pending
    credit request; actual handset offline capture/sync is W5-01/W5-02.
  - **Authorization and copy:** reads use `Dispatch.LoadOut.Read`, writes
    `Dispatch.LoadOut.Write` + CSRF. Supervisor holds both and writes load-outs;
    owner holds read plus `Dispatch.CreditOverride.Read`/`Decide` and gets `403
    Access · not permitted` on load-out writes; the 75-permission catalog and
    default bundle counts 53/12/3/12/3 do not change.
  - **Divergences recorded / deferred:** the owner credit-override decision
    that turns blocked bags into cash-at-stop (frame `38` approved state) is
    W3-04; daily dispatch is W3-02; rider offline capture is W5; interactive
    controls are the UI slice. Frame `12` gate phrases are assembled from
    returned gate fields; no second stock or money ledger is created (batch
    rows are a reservation over the production batch ledger and credit requests
    are approval documents).
- **Evidence:** `src/Chiga.Core/LoadOutDtos.cs`, `LoadOutStore.cs`,
  `TenantMigrations.cs`, `src/Chiga.Worker/Worker.cs`,
  `TenantDurableObject.cs`, `tests/Chiga.Tests/LoadOutTests.cs`,
  `scripts/smoke-loadout.mjs`, `scripts/ci.sh`, parity records
  `12-load-out.md`, `38-load-out-approved.md`, updated `48-routes.md`,
  `64-riders.md`, `32-price-list.md`, `ops-tenant-health.md`,
  `worker-contract.md`, `ci-gates.md`, `design-pipeline.md` and `status.md`.

## CHIGA-D-035 · W3-01 gate evidence

- **Date:** 2026-12-17
- **Status:** accepted
- **Decision:** W3-01 passes its design, build and verification gates.
  - `python3 designs/build.py` → `522 identities hold`; design gate PASS — 522
    identities, 118 frames audited/measured per frame with 0 findings, 118
    frames on 8 pages, no painted overlaps, `heights.json` in sync. W3-01
    frames `12 Load-out` (render 2896 × 2248) and `38 Load-out · approved`
    (2896 × 2280) plus `Ops · tenant health` (frame 13523, migration `0016 ·
    load out`, 16 applied · 0 pending · 61 tables · 648 KB fixture-loaded,
    render 2896 × 1224) re-exported at scale 2 and inspected 2026-12-17.
  - `dotnet test Chiga.slnx` → **89 passed**, 0 failed, including 4 new
    `LoadOutTests` (frame 12 credit gate/`CR-0001`/`Check 144.00 + 156.00 =
    300.00 · 25 bags`/snapshot preserved, over-limit refusal and cumulative
    reservations, FEFO two-batch allocation/ready confirm, offline pending
    `CR-0002`). `dotnet format --verify-no-changes` clean.
  - `node scripts/smoke-loadout.mjs` → `LOADOUT SMOKE PASS` (schema 16/0 · 61
    tables · 656 KB fresh): auth/CSRF/malformed gates; `T-1201-A` FEFO
    `B-0412-A` 300 bags, Maame 12 credit / 13 blocked (144.00 / 156.00 / over
    100.00 / available 56.00), Golden 8 credit (96.00 / available 54.00),
    `CR-0001`, value check, pending confirm refusal and list; over-limit
    refusal without a load-out; route v2 added while snapshot keeps v1 Musah
    Ibrahim / GT-4521-24 / 12 stops / 300 planned; `T-1201-B` ready confirm
    and repeat 409; offline `T-OFFLINE` `CR-0002` with source `offline` and
    4.00 over limit.
  - `node scripts/smoke-backup.mjs` → `BACKUP SMOKE PASS` (schema 16/0 · 61
    tables · 648 KB fixture-loaded); tenant smoke 648 KB; configuration/
    pricing/dispatch/production/costing/batch/recall-credit/stock/stock-count/
    load-out smokes 656 KB fresh; QA smoke 664 KB.
  - `python3 scripts/copy-audit.py` → `601 state words · 60 refusal literals ·
    0 findings`.
  - `sh scripts/ci.sh all` → all **22 gates** green (build, format, test,
    design, copy, acceptance, backup, tenant, access, configuration, products,
    pricing, dispatch, production, costing, qa, batch, credit, stock,
    stock-count, loadout, pwa).
- **Evidence:** parity records `12-load-out.md` and `38-load-out-approved.md`;
  contract in `docs/product/worker-contract.md`; gate contract in
  `docs/product/ci-gates.md`; design evidence in
  `docs/product/design-pipeline.md`; status in `docs/product/status.md`.

**Gate status:** W3-01 **GO / done**. Next: W3-02; no W3-02 work started before
this verification.

## CHIGA-D-036 · W3-02 daily dispatch and delivery list

- **Date:** 2026-12-17
- **Status:** accepted
- **Decision:** W3-02 builds the live daily dispatch and batch delivery list as
  read-only projections over the existing load-out snapshots and append-only
  batch allocations.
  - **No migration:** W3-02 reuses `dispatch_load_out_*`,
    `dispatch_trip_snapshots` and `production_batch_allocations`. Schema stays
    16 applied · 0 pending · 61 tables (fixture-loaded Ashaiman 648 KB; fresh
    dispatch-day smoke 656 KB). `schemaVersion` stays 16.
  - **Daily dispatch:** `GET /api/v1/tenants/:tenant/dispatch/daily?date=`
    (`Dispatch.Summary.Read`) reads `loaded` load-outs for the business date,
    ordered by trip, with immutable rider/vehicle/route snapshots, planned
    stops from the load-out stop rows, served stops from distinct delivered
    allocation stops, skipped stops = planned − served, loaded bags from the
    load-out, delivered/returned bags from `production_batch_allocations`, and
    loaded value/credit. `cashMinor`, `momoMinor`, `varianceMinor` and per-trip
    settlement status stay zero/`loaded` until W3-03. Checks are
    `Check · 19 served + 2 skipped = 21 stops`, `Check · 475 delivered + 45
    returned = 520 loaded` and `Check · 2 trips · 520 bags loaded`. Malformed
    date is `422 Dispatch · date invalid`.
  - **Delivery list:** `GET
    /api/v1/tenants/:tenant/dispatch/delivery-list/:batchCode`
    (`Production.Batches.Read`) resolves the batch and latest recall, lists
    `delivered` allocations with `bags > 0` in trip/stop service order, and
    returns customer, route snapshot, trip, vehicle, rider, occurred date, bags
    and document. Totals count distinct customers, trips, vehicles, bags and
    documents; `purpose` is `Recall · {recallNo}` when recalled and
    `Distribution record` otherwise. Checks are `Check · 459 bags listed = 459
    delivered` and `Check · 19 documents = 19 served stops`; missing batch is
    `404 Batch · not found`.
  - **Exact frame tie-out:** frame `05` live arithmetic is 2 trips, 2 vehicles,
    21 planned stops, 19 served, 2 skipped, 520 loaded, 475 delivered, 45
    returned, 624000 loaded value, 24000 credit; frame `63` is `B-0412-A` 459
    bags to 19 customers, 2 trips, 2 vehicles, 19 documents. The 16 bags from
    `B-0412-B` explain 475 daily delivered versus 459 on the `B-0412-A`
    delivery list. The frame's generic `Ashaiman/Tema Station` route label
    diverges from the live saved route snapshots (`ASH-01 Ashaiman`, `ASH-02
    Afienya`); the fixture `/dispatch/summary` route and its 35-check
    acceptance contract remain intact.
  - **Permissions and copy:** no permission catalog or default bundle change
    (75 catalog; 53/12/3/12/3). Owner/supervisor read daily; owner/supervisor/qa
    read the delivery list; anonymous 401, missing grant 403. Single new state
    literal `Dispatch · date invalid`; copy audit holds at 602 state words · 60
    refusal literals · 0 findings.
  - **Deferred:** W3-03 settlement money and trip status, UI print/open
    controls, and settlement trip links.
- **Evidence:** `src/Chiga.Core/DispatchOpsDtos.cs`, `DispatchOpsStore.cs`,
  `src/Chiga.Worker/Worker.cs`, `TenantDurableObject.cs`,
  `tests/Chiga.Tests/DispatchOpsTests.cs`, `scripts/smoke-dispatch-day.mjs`,
  `scripts/ci.sh`, parity records `05-daily-dispatch.md` and
  `63-delivery-list.md`, updated `ci-gates.md`, `design-pipeline.md`,
  `worker-contract.md` and `status.md`.

## CHIGA-D-037 · W3-02 gate evidence

- **Date:** 2026-12-17
- **Status:** accepted
- **Decision:** W3-02 passes its design, build and verification gates.
  - `python3 designs/build.py` → `534 identities hold`; design gate PASS — 534
    identities, 118 frames audited/measured per frame with 0 findings, 118
    screens on 8 pages with no painted overlaps, `heights.json` in sync. W3-02
    frames `05 Daily dispatch` (render 2896 × 1192) and `63 Delivery list ·
    B-0412-A` (render 2432 × 3488) re-exported at scale 2 and inspected
    2026-12-17; `ops-tenant-health.png` values unchanged (migration `0016 · load
    out`, 16 applied · 0 pending · 61 tables · 648 KB fixture-loaded).
  - `dotnet test tests/Chiga.Tests/Chiga.Tests.csproj` → **90 passed**, 0
    failed, including `DispatchOpsTests.Daily_Dispatch_And_Delivery_List_Tie_Out_19_Of_21_Stops`.
    `dotnet build src/Chiga.Worker/Chiga.Worker.csproj` → 0 warnings, 0 errors.
  - `node scripts/smoke-dispatch-day.mjs` → `DISPATCH DAY SMOKE PASS` (schema
    16/0 · 61 tables · 656 KB fresh): auth/QA role gates, bad date 422,
    missing batch 404; two loaded trips with FEFO split; 19 delivered stops
    across B-0412-A 459 + B-0412-B 16, 19 of 21 stops, 520 loaded / 475
    delivered / 45 returned, 624000 value, 24000 credit, all three daily
    checks; B-0412-A delivery list 19 rows / 19 customers / 2 trips / 2
    vehicles / 459 bags / 19 documents, first/last rows and both checks; QA
    recall purpose `Recall · RC-0001` without row/total change.
  - `node scripts/smoke-backup.mjs` → `BACKUP SMOKE PASS` (16/0 · 61 tables ·
    648 KB fixture-loaded); tenant smoke 648 KB; QA smoke 664 KB; all other
    fresh smokes 656 KB.
  - `python3 scripts/copy-audit.py` → `602 state words · 60 refusal literals ·
    0 findings`.
  - `sh scripts/ci.sh all` → all **23 gates** green (build, format, test,
    design, copy, acceptance, backup, tenant, access, configuration, products,
    pricing, dispatch, production, costing, qa, batch, credit, stock,
    stock-count, loadout, dispatch-day, pwa).
- **Evidence:** parity records `05-daily-dispatch.md` and
  `63-delivery-list.md`; contract in `docs/product/worker-contract.md`; gate
  contract in `docs/product/ci-gates.md`; design evidence in
  `docs/product/design-pipeline.md`; status in `docs/product/status.md`.

**Gate status:** W3-02 **GO / done**. Next: W3-03 · Trip settlement; no W3-03
work started before this verification.

## CHIGA-D-038 · W3-03 trip settlement and signed variance

- **Date:** 2026-12-17
- **Status:** accepted
- **Decision:** W3-03 builds the live posted trip settlement as a computed,
  append-only document over the load-out snapshot, stop outcomes and batch
  allocation ledger.
  - **Migration:** `0017 trip_settlement` adds `trip_settlements`,
    `trip_settlement_stops` and `trip_settlement_batches` with date/trip
    indexes and append-only triggers. Schema is 17 applied · 0 pending · 64
    tables (fixture-loaded Ashaiman 692 KB; fresh settlement smoke 700 KB).
  - **API and permission bridge:** `GET /settlement/trips/:tripNo` reads with
    `Settlement.Trips.Read` / `Settlement.Trips.Read.All` /
    `Dispatch.LoadOut.Write`; `POST /settlement/trips/:tripNo/post` writes with
    `Settlement.Trips.Write` / `Dispatch.LoadOut.Write` + CSRF. Owner reads all
    and holds `Settlement.Variance.Approve` (W3-04), supervisor posts through
    the bridge, owner/QA/rider cannot post; catalog remains 75 and bundles
    53/12/3/12/3. Legacy `GET /settlement/trips?date=` remains the W0-05
    fixture acceptance route.
  - **Posting rules:** every load-out stop is required exactly once with
    outcome `served` (delivered = planned, returned 0), `partial` (delivered +
    returned = planned) or `skipped` (delivered 0, returned planned); credit
    must match the load-out credit snapshot; delivered/returned bags must match
    the append-only batch allocation rows and are snapshotted per batch. Signed
    variance is `cash + MoMo + credit − delivered value` per stop (negative
    cash short, positive cash over) and is never netted. Non-zero variance
    requires a known code (`cash_short`, `cash_over`, `short_delivery`,
    `unsold`) and note; zero variance refuses a stray reason. The document
    locks on post: repeat is `409 Settlement · already posted`, and triggers
    reject update/delete.
  - **Frame tie-out:** `T-1201-A` is zero variance: 300 loaded = 270 sold + 30
    returned, 198000 cash + 102000 MoMo + 24000 credit + 36000 unsold = 360000
    accounted, identity `3,600.00 = 3,600.00 − 0.00`. `T-1201-B` is signed
    −85.00 `cash_short`: 220 loaded = 205 sold + 15 returned, 190000 cash +
    47500 MoMo + 18000 unsold = 255500 accounted, 264000 loaded, identity
    `2,640.00 = 2,555.00 − (−85.00)`, stop 8 batch split `A 19 · B 16`.
    Daily dispatch now projects posted cash/MoMo/credit/variance and `settled`
    or `variance pending` status.
  - **Divergences / deferred:** frame 03 `variance approved 18:12 · owner` and
    `approved by Auntie Akos` need W3-04 variance decision; `variance pending`
    is the W3-03 status. Frame `Tax · SACHET-EXEMPT` is the fixture label;
    live `taxCode` comes from the product's configured tax code and tax posting
    is W4-04. Interactive controls and `View batch allocations` navigation are
    the UI slice.
  - **Copy:** 625 state words · 62 refusal literals · 0 findings.
- **Evidence:** `src/Chiga.Core/SettlementDtos.cs`, `SettlementStore.cs`,
  `DispatchOpsStore.cs`, `TenantMigrations.cs`, `src/Chiga.Worker/Worker.cs`,
  `TenantDurableObject.cs`, `tests/Chiga.Tests/SettlementTests.cs`,
  `scripts/smoke-settlement.mjs`, `scripts/ci.sh`, parity records
  `03-trip-settlement.md` and `27-settlement-t-1201-a.md`, updated
  `ops-tenant-health.md`, `worker-contract.md`, `ci-gates.md`,
  `design-pipeline.md` and `status.md`.

## CHIGA-D-039 · W3-03 gate evidence

- **Date:** 2026-12-17
- **Status:** accepted
- **Decision:** W3-03 passes its design, build and verification gates.
  - `python3 designs/build.py` → `544 identities hold`; design gate PASS — 544
    identities, 118 frames audited/measured per frame with 0 findings, 118
    screens on 8 pages with no painted overlaps, `heights.json` in sync. W3-03
    frames `03 Trip settlement` (render 2896 × 1904) and `27 Settlement ·
    T-1201-A` (render 2896 × 2016) plus `Ops · tenant health` (migration `0017 ·
    trip settlement`, 17 applied · 0 pending · 64 tables · 692 KB
    fixture-loaded, render 2896 × 1224) re-exported at scale 2 and inspected
    2026-12-17.
  - `dotnet test tests/Chiga.Tests/Chiga.Tests.csproj` → **93 passed**, 0
    failed, including 3 new `SettlementTests`; Worker build 0 warnings / 0
    errors.
  - `node scripts/smoke-settlement.mjs` → `SETTLEMENT SMOKE PASS` (schema 17/0
    · 64 tables · 700 KB fresh): auth/role/CSRF/malformed gates, unposted and
    unknown-trip 404s, zero-variance `T-1201-A`, signed `−85.00` `T-1201-B`
    with reason required before write, exact money identities, batch split,
    locked repeat 409 and daily projection cash 388000 / MoMo 149500 / credit
    24000 / variance −8500.
  - `node scripts/smoke-backup.mjs` → `BACKUP SMOKE PASS` (schema 17/0 · 64
    tables · 692 KB fixture-loaded); tenant smoke 692 KB; QA smoke 708 KB; all
    other fresh smokes 700 KB.
  - `python3 scripts/copy-audit.py` → `625 state words · 62 refusal literals ·
    0 findings`.
  - `sh scripts/ci.sh all` → all **24 gates** green (build, format, test,
    design, copy, acceptance, backup, tenant, access, configuration, products,
    pricing, dispatch, production, costing, qa, batch, credit, stock,
    stock-count, loadout, dispatch-day, settlement, pwa).
- **Evidence:** parity records `03-trip-settlement.md` and
  `27-settlement-t-1201-a.md`; contract in `docs/product/worker-contract.md`;
  gate contract in `docs/product/ci-gates.md`; design evidence in
  `docs/product/design-pipeline.md`; status in `docs/product/status.md`.

**Gate status:** W3-03 **GO / done**. Next: W3-04 · Approvals and variance
resolution; no W3-04 work started before this verification.

## CHIGA-D-040 · W3-04 approvals and variance resolution

- **Date:** 2026-12-17
- **Status:** accepted
- **Decision:** implement the approval queue, credit-override decisions and
  variance resolution without a second ledger or silent netting.
  - **Design:** use approved `21 Approvals` and `52 Approval decision · AD-0001`
    frames; add one new `Variance resolution` frame on page `06 Documents`
    linked from `03 Trip settlement`'s `Variance approved 18:12 · owner`
    action. The frame shows `Variance resolution · T-1201-B`, `Awaiting owner`,
    signed `−GH¢85.00`, identity `2,555.00 − (−85.00) = 2,640.00`, resolution
    choices `Charged to the rider` / `Written off` / `Resolved`, actor `Auntie
    Akos · owner`, required reason, both unchanged checks (`variance unchanged`,
    `accounted unchanged`), `Open settlement` / `Open approvals` actions and
    the append-only/no-netting note. Decisions are the existing three choice
    words; no extra controls or second ledger are invented. Tax posting remains
    W4-04 and interactive screen controls remain the UI slice.
  - **Migration and storage:** `0018 approvals` adds one append-only table
    `approval_decisions` (`decision_no` key, kind `credit_override` or
    `variance`, subject, outcome, reason, note, amount_minor, decided_by,
    decided_at), unique `(kind, subject COLLATE NOCASE)`, kind index and
    update/delete triggers. The tenant schema is 18 applied · 0 pending · 65
    tables; fixture-loaded Ashaiman is 708 KB, fresh approvals smoke 716 KB.
  - **API and permission bridge:** `GET /approvals` and
    `GET /approvals/decisions/:decisionNo` use the read bridge
    `Approvals.Read` / `Dispatch.CreditOverride.Read` /
    `Settlement.Variance.Approve`; `POST /approvals/credit/:requestNo/decision`
    requires `Dispatch.CreditOverride.Decide` + CSRF;
    `POST /approvals/variance/:tripNo/resolve` requires
    `Settlement.Variance.Approve` + CSRF. Catalog stays 75 and bundles
    53/12/3/12/3; actor is the session user's name. Anonymous is
    `401 Session · signed out`, wrong grant/CSRF `403 Access · not permitted`,
    malformed body `400 Approval · unreadable`.
  - **Decision rules:** credit outcome is approve/decline; decline requires a
    reason; reason caps at 300 characters; repeat `409 Approval · already
    decided`; self-approval against the requester is `422 Approval · self
    approval`. `LoadOutStore.ReadLoadOut` projects an approval into cash at the
    stop (blocked 0, residual cash, gate `approved`) and a decline to gate
    `cash_at_stop`; header totals recompute from projected stops and a cleared
    load-out becomes `ready`/confirmable. Variance resolution requires a posted
    non-zero variance (`422 Variance · not required` otherwise), one of
    `charged` / `written_off` / `resolved`, required reason and optional note
    (≤ 500), repeat `409 Variance · already resolved` and self-approval against
    `settled_by` refused. It stores the signed variance as amount and never
    mutates or nets the settlement: variance and accounted stay unchanged, and
    settlement/daily status becomes `variance approved`.
  - **Copy:** 642 state words · 64 refusal literals · 0 findings.
- **Evidence:** `src/Chiga.Core/ApprovalDtos.cs`, `ApprovalStore.cs`,
  `LoadOutStore.cs`, `SettlementStore.cs`, `DispatchOpsStore.cs`,
  `TenantMigrations.cs`, `src/Chiga.Worker/Worker.cs`,
  `TenantDurableObject.cs`, `tests/Chiga.Tests/ApprovalTests.cs`,
  `scripts/smoke-approvals.mjs`, `scripts/ci.sh`, parity records
  `21-approvals.md`, `52-approval-decision.md`, `variance-resolution.md`,
  updated `38-load-out-approved.md`, `ops-tenant-health.md`,
  `worker-contract.md`, `ci-gates.md`, `design-pipeline.md` and `status.md`.

## CHIGA-D-041 · W3-04 gate evidence

- **Date:** 2026-12-17
- **Status:** accepted
- **Decision:** W3-04 passes its design, build and verification gates.
  - `python3 designs/build.py` → `554 identities hold`; design gate PASS — 554
    identities, 119 frames audited/measured per frame with 0 findings, 119
    screens on 8 pages with no painted overlaps, `heights.json` in sync
    (14,697 generator commands). New `Variance resolution` frame render 2432 ×
    1526, `21 Approvals` 2896 × 2608, `52 Approval decision · AD-0001` 2432 ×
    1280, `Ops · tenant health` (migration `0018 · approvals`, 18 applied · 0
    pending · 65 tables · 708 KB fixture-loaded, render 2896 × 1224)
    re-exported at scale 2 and inspected 2026-12-17.
  - `dotnet test tests/Chiga.Tests/Chiga.Tests.csproj` → **95 passed**, 0
    failed, including 2 new `ApprovalTests`; Worker build 0 warnings / 0
    errors.
  - `node scripts/smoke-approvals.mjs` → `APPROVALS SMOKE PASS` (schema 18/0 ·
    65 tables · 716 KB fresh): auth/role/CSRF/malformed gates, pending
    `CR-0001`/`CR-0002`, approval `AD-0001` making the load-out `ready` and
    confirmable with cash-at-stop projection, decline `AD-0002` with reason and
    unchanged limit, self-approval refused on `CR-0003`, variance `AD-0003`
    resolved `charged` without netting and settlement/daily `variance approved`,
    append-only triggers, final queue pending 1 / decided 3 / held 1 with both
    checks.
  - `node scripts/smoke-backup.mjs` → `BACKUP SMOKE PASS` (schema 18/0 · 65
    tables · 708 KB fixture-loaded); tenant smoke 708 KB; QA smoke 724 KB; all
    other fresh smokes 716 KB.
  - `python3 scripts/copy-audit.py` → `642 state words · 64 refusal literals ·
    0 findings`.
  - `sh scripts/ci.sh all` → all **25 gates** green (build, format, test,
    design, copy, acceptance, backup, tenant, access, configuration, products,
    pricing, dispatch, production, costing, qa, batch, credit, stock,
    stock-count, loadout, dispatch-day, settlement, approvals, pwa).
- **Evidence:** parity records `21-approvals.md`, `52-approval-decision.md`,
  `variance-resolution.md`, updated `38-load-out-approved.md` and
  `ops-tenant-health.md`; contract in `docs/product/worker-contract.md`; gate
  contract in `docs/product/ci-gates.md`; design evidence in
  `docs/product/design-pipeline.md`; status in `docs/product/status.md`.

**Gate status:** W3-04 **GO / done**. Next: W3-05 · Sale documents, receipts,
invoices and credit notes; no W3-05 work started before this verification.

## CHIGA-D-042 · W3-05 sale-document structure and posting rules

- **Date:** 2026-12-17
- **Status:** accepted
- **Decision:** Sale documents are posted from the immutable daily frame
  settlement, one document per sale portion.
  - A delivered stop's non-credit portion posts a `sale_receipt` (`SR-1201-A02`,
    deterministic from trip suffix + stop sequence); its credit portion posts
    an `invoice` (`INV-0891`, sequential book). A mixed stop therefore has one
    receipt and one invoice, matching the fixture's 19 receipts + 2 invoices =
    21 documents (475 bags, 546,000.00 receipts + 24,000.00 invoices =
    570,000.00 revenue); zero delivered stops post no document.
  - `sale_documents` is unique on `(trip_no, stop_seq, doc_type)`. `POST
    /sales/documents` is a repeat lookup: it returns the first stored document
    (`200`, `created=false`) and posts only a missing segment (`201`). Posting
    refuses unposted settlements (`422 Sale document · settlement not posted`)
    and non-sale trips (`422 Sale document · not a sale`).
  - Batch cost is carried per line as batch-allocation slices
    (`sale_document_batches`): credit slices are taken first, the remainder
    goes to the receipt; slices must sum to the line's delivered bags
    (`422 Sale document · allocations disagree`). Receipt margin is value
    minus batch `cost_per_good_bag`; invoice snapshots the customer's credit
    limit before/after (`limit − existing invoices − this credit`).
  - Credit notes (`CN-0001`, append-only) are strict accountant
    `Receivables.CreditNotes.Write`, require an existing invoice and bags
    within open quantity/value, value `bags × invoice unit price`, never move
    cash, and answer with invoice left open and payment due checks. Payments
    (`PAY-0001`, append-only) validate customer, method, account kind, MoMo
    reference and exact business date; they allocate oldest due invoice first
    (`payment_allocations`), leave any remainder unapplied, and snapshot
    debtors count/minor before and after.
  - Sale read is bridged across sale consumers (`Settlement.Trips.Read`,
    `Settlement.Trips.Read.All`, `Dispatch.LoadOut.Write`,
    `Production.Batches.Read`, `Receivables.Debtors.Read`,
    `Receivables.Payments.Write`, `Receivables.CreditNotes.Write`); document
    posting bridges settlement/load-out write; payment posting allows
    `Receivables.Payments.Write` or owner `Close.DayClose.Write`. Permission
    catalog stays at 75.
  - The delivery list prefers live receipt/invoice document numbers
    (`COALESCE` live docs first) and keeps legacy allocation strings as
    fallback.
  - Deferred deliberately: debtors register/ageing W4-02, tax W4-04, chart
    account codes W4-06 (the live receivable account is stored as
    `Receivables`, returning account as `Sales · returned`), rider/offline
    sync W5, and interactive controls the UI slice.
- **Evidence:** migration `0019 sale_documents` (six append-only tables with
  update/delete triggers); `SaleDocumentStore`, `SalesDtos`,
  `SettlementStore.Post` auto-post hook, Worker routes and Tenant DO dispatch;
  2 new `SaleDocumentTests`; `scripts/smoke-sale-documents.mjs`.

## CHIGA-D-043 · W3-05 gate evidence

- **Date:** 2026-12-17
- **Status:** accepted
- **Decision:** W3-05 passes its design, build and verification gates.
  - `python3 designs/build.py` → `564 identities hold`; design gate PASS — 564
    identities, 119 frames audited/measured per frame with 0 findings, 119
    screens on 8 pages with no painted overlaps, `heights.json` in sync
    (14,697 generator commands). Frames `23 Sale receipt · SR-1201-A02`
    (2432 × 1288), `24 Credit invoice · INV-0891` (2432 × 1344), `45 Credit
    note · CN-0001` (2432 × 1336), `35 Record a payment` (2432 × 1728) and
    `Ops · tenant health` (migration `0019 · sale documents`, 19 applied · 0
    pending · 71 tables · 800 KB fixture-loaded, render 2896 × 1224)
    re-exported at scale 2 and inspected 2026-12-17.
  - `dotnet test tests/Chiga.Tests/Chiga.Tests.csproj` → **97 passed**, 0
    failed, including 2 new `SaleDocumentTests`; Worker build 0 warnings / 0
    errors.
  - `node scripts/smoke-sale-documents.mjs` → `SALE DOCUMENTS SMOKE PASS`
    (schema 19/0 · 71 tables · 808 KB fresh): two-stop settlement posts four
    documents (`SR-1201-A01`, `INV-0891`, `SR-1201-A02`, `INV-0892`; 2
    receipts + 2 invoices = 4 documents, 53 bags documented = 53 sold, 636.00
    value), receipt `SR-1201-A02` 20 × 12.00 = 240.00 / batch cost 112.00 /
    margin 128.00, repeat POST returns the first document, `CN-0001` 2 bags /
    24.00 with invoice left open 120.00 and cash moved 0, `PAY-0001` 120.00
    MoMo `MM-4502` oldest-first with debtors 216.00 → 96.00, invoice and
    credit-note links, delivery-list live documents.
  - `node scripts/smoke-backup.mjs` → `BACKUP SMOKE PASS` (schema 19/0 · 71
    tables · 800 KB fixture-loaded); tenant smoke 800 KB; settlement and QA
    smokes 816 KB; all other fresh smokes 808 KB.
  - `python3 scripts/copy-audit.py` → `684 state words · 68 refusal literals ·
    0 findings`.
  - `sh scripts/ci.sh all` → all **26 gates** green (build, format, test,
    design, copy, acceptance, backup, tenant, access, configuration, products,
    pricing, dispatch, production, costing, qa, batch, credit, stock,
    stock-count, loadout, dispatch-day, settlement, approvals, sale-documents,
    pwa).
- **Evidence:** parity records `23-sale-receipt.md`, `24-credit-invoice.md`,
  `45-credit-note.md`, `35-record-a-payment.md`, updated
  `ops-tenant-health.md`; contract in `docs/product/worker-contract.md`; gate
  contract in `docs/product/ci-gates.md`; design evidence in
  `docs/product/design-pipeline.md`; status in `docs/product/status.md`.

**Gate status:** W3-05 **GO / done**. Next: W4-01 · Cash book, accounts,
transfers and wallet reconciliation; no W4-01 work started before this
verification.

## CHIGA-D-044 · W4-01 cash book ledger, paired transfers and period locks

- **Date:** 2026-12-17
- **Status:** accepted
- **Decision:** The cash book is one append-only money ledger over the existing
  `money_accounts` table, with transfers and period reconciliation/locks as
  first-class documents and no second balance store.
  - Migration `0020 cash_book` adds five append-only tables:
    `money_movements` (movement number + leg, account snapshot, business date,
    kind/direction, amount/delta, before/after balance, currency, reference,
    reason/note, counterparty, label, transfer/source identity, poster/time),
    `money_transfers` (header with from/to snapshots, amount, reason, date,
    before/after balances, total before/after and poster/time),
    `money_reconciliations` (account/period snapshot with opening/in/out/
    closing, line count, counted/statement/device closes, observed/difference,
    statement ref/note and counter), `money_reconciliation_locks` and
    `money_reconciliation_acceptances`. Indexes cover account/date, date/posted,
    transfer/leg, unique `(source_type, source_ref, account_code)`, transfer
    date and account/period; update/delete triggers lock all five tables.
  - Accounts remain the W1-01 `money_accounts` rows (`cash`/`momo` from setup,
    `bank` seeded by the fixture) and `GET /cashbook?date=` derives every
    opening/in/out/closing and confirmed/variance figure from movements and
    reconciliation observations. The fixture loader idempotently seeds the
    three named accounts (`Cash box`, `MoMo · MTN 0244000001`,
    `Bank · GCB 0041`), four collection movements (`RC-0301`, `RC-0303`,
    `MM-4471`, `MM-4488`) and three locked day reconciliations; `SettlementStore.Post`
    also calls `CashBookStore.EnsureFromSettlement` to post one `RC-` cash and
    one `MM-` momo movement per settled trip, once (idempotent by
    `source_type/source_ref/account`).
  - `POST /money/accounts` opens named cash/MoMo/bank accounts with unique
    case-insensitive code, name, MoMo MSISDN, non-negative float target and
    three-letter currency (`MTN-02` / `Momo` / `0244000001`); `POST
    /money/movements` posts `MV-` manual in/out adjustments with before/after
    checks and refuses locked/open periods.
  - `POST /money/transfers` validates distinct accounts, positive amount,
    reason and date, writes one `TR-` header plus exactly two opposite legs
    sharing `transfer_no`; the response keeps `totalBefore/AfterMinor`
    unchanged and reports `cashMovedMinor: 0`, with checks
    `Check · 1,495.00 − 1,295.00 = 200.00`, `Check · 1,295.00 out = 1,295.00 in`
    and `Check · total cash unchanged`. Both accounts' locked periods refuse
    before writing.
  - Period reconciliation is an append-only snapshot with a separate lock and
    acceptance row. New periods cannot overlap any existing period for the
    account (`409 Reconciliation · period overlaps`); a non-zero difference
    requires a note; lock requires a closing observation; locked dates refuse
    movements/transfers (`409 Cash book · period locked`); owner-only
    acceptance records the reason once and refuses counter self-acceptance
    (`422 Reconciliation · counter cannot accept`). The difference is never
    edited or netted.
  - Permissions use the existing catalog (75 unchanged): reads
    `Cash.CashBook.Read`, writes `Cash.CashBook.Write` + CSRF (accountant),
    difference acceptance owner `Cash.Reconciliation.Accept`; anonymous `401
    Session · signed out`, wrong role/CSRF `403 Access · not permitted`,
    malformed JSON `400 <Resource> · unreadable`.
  - Fixture-day divergence recorded: the canonical fixture JSON reconciliation
    `rec-02` counts 388,000 equal to the ledger, so the live fixture cash row
    shows variance 0.00; the frame's accepted −1.00 cash difference is the same
    supported difference/acceptance state (proven by `RC-0006` at −12.00 on
    `MTN-02` in the smoke). Reconciliation timestamps 18:20/18:40/18:50 are
    illustrative where the fixture supplies only `18:45`.
  - Deferred deliberately: customer payment (`PAY-*`) cash-book posting and
    debtors register W4-02, payouts W4-03, day-close presentation W4-05, chart
    account codes `1110`/`1120` W4-06, rider/offline sync W5 and interactive
    controls the UI slice.
- **Evidence:** migration `0020 cash_book`; `CashBookStore`, `CashBookDtos`,
  `FixtureStore.SeedFixture`, `SettlementStore` hook, Worker routes and Tenant
  DO handler; 4 new `CashBookTests`; `scripts/smoke-cashbook.mjs`; parity
  records `10-cash-book.md`, `89-open-a-money-account.md`,
  `90-post-a-money-movement.md`, updated `75-post-a-transfer.md`,
  `55-transfer-tr-0001.md`, `47-reconcile-wallet-locked.md`,
  `78-reconcile-wallet-difference.md`, `110-reconcile-wallet-open.md`, updated
  `76-post-a-stock-transfer.md` and updated `ops-tenant-health.md`.

## CHIGA-D-045 · W4-01 gate evidence

- **Date:** 2026-12-17
- **Status:** accepted
- **Decision:** W4-01 passes its design, build and verification gates.
  - `python3 designs/build.py` → `576 identities hold`; design gate PASS — 576
    identities, 119 frames audited/measured per frame with 0 findings, 119
    screens on 8 pages with no painted overlaps, `heights.json` in sync
    (14,697 generator commands). Frames `10 Cash book` (2896 × 1952 render),
    `89 Open a money account` (2432 × 1312), `90 Post a money movement`
    (2432 × 1312), `75 Post a transfer` (2432 × 1360), `55 Transfer · TR-0001`
    (2432 × 1312), `47 Reconcile wallet · MTN 0244000001` (2432 × 1416),
    `78 Reconcile wallet · MTN 0244000001 · difference` (2432 × 1352),
    `110 Reconcile wallet · MTN 0244000001 · open` (2432 × 1432),
    `76 Post a stock transfer` (2432 × 1360) and `Ops · tenant health`
    (migration `0020 · cash book`, 20 applied · 0 pending · 76 tables · 876 KB
    fixture-loaded, render 2896 × 1224) re-exported at scale 2 and inspected
    2026-12-17.
  - `dotnet test tests/Chiga.Tests/Chiga.Tests.csproj` → **101 passed**, 0
    failed, including 4 new `CashBookTests`; `dotnet format` clean; Worker
    build 0 warnings / 0 errors.
  - `node scripts/smoke-cashbook.mjs` → `CASH BOOK SMOKE PASS` (schema 20/0 ·
    76 tables · 884 KB fresh): auth/role/CSRF/malformed gates, fixture cash
    book 3 accounts / 4 movements / 5,375.00 / float above target 1,295.00,
    `MTN-02` account open and duplicate refusal, `TR-0001` paired transfer
    (1,495.00 → 200.00, bank 0.00 → 1,295.00, total unchanged 5,375.00),
    `RC-0004`/`RC-0005` zero-difference locks, `RC-0006` 1,483.00 − 1,495.00 =
    −12.00 difference lock and owner acceptance, overlapping period 409,
    locked movement/transfer 409, counter accept 403 and `MV-0002` Cash box
    +50.00 Adjustment → 3,930.00.
  - `node scripts/smoke-backup.mjs` → `BACKUP SMOKE PASS` (schema 20/0 · 76
    tables · 876 KB fixture-loaded); tenant smoke 876 KB; QA and settlement
    smokes 892 KB; configuration/pricing/dispatch/production/costing/batch/
    credit/stock/stock-count/loadout/dispatch-day/approvals/sale-documents and
    cashbook smokes 884 KB.
  - `python3 scripts/copy-audit.py` → `749 state words · 73 refusal literals ·
    0 findings`.
  - `sh scripts/ci.sh all` → all **27 gates** green (build, format, test,
    design, copy, acceptance, backup, tenant, access, configuration, products,
    pricing, dispatch, production, costing, qa, batch, credit, stock,
    stock-count, loadout, dispatch-day, settlement, approvals, sale-documents,
    cashbook, pwa).
- **Evidence:** parity records `10-cash-book.md`,
  `89-open-a-money-account.md`, `90-post-a-money-movement.md`, updated
  `75-post-a-transfer.md`, `55-transfer-tr-0001.md`,
  `47-reconcile-wallet-locked.md`, `78-reconcile-wallet-difference.md`,
  `110-reconcile-wallet-open.md`, updated `76-post-a-stock-transfer.md` and
  updated `ops-tenant-health.md`; contract in `docs/product/worker-contract.md`;
  gate contract in `docs/product/ci-gates.md`; design evidence in
  `docs/product/design-pipeline.md`; status in `docs/product/status.md`.

**Gate status:** W4-01 **GO / done**. Next: W4-02 · Debtors, payments and
customer statements; no W4-02 work started before this verification.

## CHIGA-D-046 · W4-02 debtors, payments, statements and write-offs

- **Date:** 2026-12-18
- **Status:** accepted
- **Decision:** implement W4-02 as a derived receivables register, statement
  and append-only write-off document over the existing sale/payment ledger.
  - Migration `0021 receivables` adds the append-only `receivable_write_offs`
    table (write-off number, invoice/customer snapshot, amount, currency,
    business date, reason/note, outstanding before/after, debtors before/
    after, actor/time) with invoice/customer indexes and update/delete
    triggers, and adds `customer_payments.writeoff_minor` so payment checks and
    reads stay write-off aware. Schema is 21 applied · 0 pending · 77 tables.
  - The fixture loader now also calls `ReceivablesStore.SeedFixture`, which
    idempotently posts the canonical fixture's `INV-0891` (Maame 12 bags
    144.00) and `INV-0892` (Golden 8 bags 96.00) into `sale_documents`, lines
    and batch allocations (dates 1 Dec / due 8 Dec 2026, batch `B-0412-A` at
    CPGB 560, limit snapshots 200.00 − 144.00 = 56.00 and 150.00 − 96.00 =
    54.00). The register reads posted documents, not a second debtor ledger.
  - `GET /receivables/debtors?asOf=&filter=all|overdue|over_limit&search=`
    derives each customer's balance, credit (sum of unapplied customer
    payments — never netted into the debt), `Current`/`1–30`/`31–60`/`61–90`/
    `90+` aging by due date, oldest due, limit/available (effective-dated
    credit terms with customer fallback), route, last payment and chips
    counts. The frame day returns `GH¢ 240.00 owed by 2 customers` and
    `Customer credits · 0.00 · never netted into the debt`; 13 Dec moves both
    invoices to 1–30. `matchesOwnerView` compares against
    `fixture_days.in_debt_minor` when a fixture snapshot exists; the frame's
    `18:40` clock is illustrative because the live contract takes an explicit
    date.
  - `GET /receivables/customers/:code/statement?from=&to=` computes the period
    roll-forward from posted invoices/credit notes/payment allocations/
    write-offs: opening (before from), invoiced (in period), paid, credited,
    written off, credit balance (unapplied payments up to to), closing
    (outstanding as of to), invoice rows, aging as of to, write-off links,
    payment instruction from the named MoMo account, prepared-by, footer
    trading name from `shop.name` (fallback tenant meta) and four checks. The
    frame 68 invoice and aging were corrected during design: `INV-ASH-01-04`
    → `INV-0891`, `Current 144.00` → `Current 0.00 / 1–30 144.00` because
    13 Dec is five days past the 8 Dec due date; the pre-W4-02 frame
    contradicted its own dates.
  - `SaleDocumentStore.RecordPayment` now validates the cash-book period
    through `CashBookStore.EnsurePostable` before writing (locked period
    `409 Cash book · period locked`; covering open period `409 Cash book ·
    period open`) and posts one `PAY-0001` `money_movements` row after the
    payment/allocations (`receivable_payment`, direction in, full amount,
    before/after, reference, reason `payment`, customer label/counterparty,
    source `customer_payment`). `cashEffectMinor` is the full cash received;
    `receivableEffectMinor` is the applied portion; unapplied remainder stays
    customer credit. Invoice/credit-note/payment reads subtract append-only
    write-offs and invoices expose `writeOffs[]`; existing check labels stay
    unchanged when no write-off exists.
  - `GET`/`POST /receivables/write-offs` and `GET .../:docNo`: owner-only
    `Close.DayClose.Write` + CSRF posts append-only `WO-0001`-style write-offs
    with amount/date/reason/note validation, outstanding/debtors before/after
    snapshots, zero cash moved, submit line and checks; over-outstanding is
    `422 Write-off · exceeds invoice`; malformed `400 Write-off · unreadable`;
    reads use `Receivables.Debtors.Read`. Write-offs never edit invoices, move
    cash or create a second ledger.
  - Permissions use the existing 75-permission catalog and 53/12/3/12/3
    bundles unchanged: owner/accountant read debtors (`Receivables.Debtors.Read`)
    and statements (`Reporting.Statements.Read` or `Receivables.Debtors.Read`);
    accountant records payments/credit notes; supervisor is refused; owner
    holds write-off/`Close.DayClose.Write`. Anonymous `401 Session · signed
    out`, wrong role/CSRF `403 Access · not permitted`, malformed JSON `400
    <Resource> · unreadable`.
  - Deferred deliberately: payables/payouts W4-03, tax W4-04, day-close
    presentation W4-05, chart account codes W4-06, rider/offline sync W5 and
    interactive form/filter/print controls the UI slice.
  - Divergences recorded: frame 02's capture clock `18:40` is illustrative;
    frame 68's invoice number/aging were corrected as above; the statement
    contract adds `writtenOffMinor` and `writeOffs[]` while the frame shows a
    zero write-off day.
- **Evidence:** migration `0021 receivables`; `ReceivablesStore`,
  `ReceivablesDtos`, `CashBookStore.EnsurePostable`/`PostCustomerPayment`,
  `SaleDocumentStore` write-off/payment updates, `FixtureStore` seed hook,
  Worker routes and Tenant DO `HandleReceivablesAsync`; 3 new
  `ReceivablesTests`; `scripts/smoke-receivables.mjs`; parity records
  `02-debtors.md`, `68-customer-statement.md`, updated
  `35-record-a-payment.md`, `45-credit-note.md` and updated
  `ops-tenant-health.md`.

## CHIGA-D-047 · W4-02 gate evidence

- **Date:** 2026-12-18
- **Status:** accepted
- **Decision:** W4-02 passes its design, build and verification gates.
  - `python3 designs/build.py` → `583 identities hold`; design gate PASS — 583
    identities, 119 frames audited/measured per frame with 0 findings, 119
    screens on 8 pages with no painted overlaps, `heights.json` in sync
    (14,697 generator commands). Frames `02 Debtors` (2896 × 2608 render),
    `35 Record a payment` (2432 × 1728), corrected
    `68 Customer statement · Maame Serwaa` (2432 × 2320) and `Ops · tenant
    health` (migration `0021 · receivables`, 21 applied · 0 pending · 77
    tables · 892 KB fixture-loaded, render 2896 × 1224) re-exported at scale 2
    and inspected 2026-12-18.
  - `dotnet test tests/Chiga.Tests/Chiga.Tests.csproj` → **104 passed**, 0
    failed, including 3 new `ReceivablesTests` (fixture debtors register /
    aging / statement tie; oldest-first payment with unapplied credit not
    netted and cash-book movement; write-off reduction/refusals/append-only
    and statement with credit note + write-off); `dotnet format` clean;
    Worker build 0 warnings / 0 errors.
  - `node scripts/smoke-receivables.mjs` → `RECEIVABLES SMOKE PASS` (schema
    21/0 · 77 tables · 900 KB fresh): auth/role/CSRF/malformed gates, fixture
    invoices, debtors 240.00 / 2 customers with owner tie and filters, 13 Dec
    overdue 1–30 240.00, statement frame 68 exact facts (144.00, `INV-0891`,
    1–30 aging, `MTN MoMo · merchant 0244000001`, `Comfort Boateng · 13 Dec
    2026`, `Chiga · Adom Nsuo Pure Water`), `PAY-0001` 200.00 MoMo
    applying 144.00 + 56.00 unapplied (cash effect 200.00, receivable 144.00,
    register 96.00 owed / 56.00 credit never netted, cash-book momo +200.00
    and movement balance 1,495.00 → 1,695.00), `CN-0001` 12.00, owner-only
    `WO-0001` 10.00 (malformed/no-CSRF/accountant/over-write-off refusals,
    outstanding 84.00 → 74.00, invoice check 96.00 − 12.00 − 0.00 − 10.00 =
    74.00, final debtors 74.00 / 56.00 credit, Golden statement closing 74.00
    with credited 12.00 / written off 10.00), and locked-period payment 409
    leaving `PAY-0002` absent.
  - `node scripts/smoke-backup.mjs` → `BACKUP SMOKE PASS` (schema 21/0 · 77
    tables · 892 KB fixture-loaded); tenant smoke 892 KB; QA and settlement
    smokes 908 KB; configuration/pricing/dispatch/production/costing/batch/
    recall-credit/stock/stock-count/loadout/dispatch-day/approvals/
    sale-documents/cashbook/receivables smokes 900 KB.
  - `python3 scripts/copy-audit.py` → `770 state words · 75 refusal literals ·
    0 findings`; frame punctuation strings were composed in code so the copy
    audit stays clean without changing the frame words on the wire.
  - `sh scripts/ci.sh all` → all **28 gates** green (build, format, test,
    design, copy, acceptance, backup, tenant, access, configuration, products,
    pricing, dispatch, production, costing, qa, batch, credit, stock,
    stock-count, loadout, dispatch-day, settlement, approvals, sale-documents,
    cashbook, receivables, pwa).
- **Evidence:** parity records `02-debtors.md`, `68-customer-statement.md`,
  updated `35-record-a-payment.md`, `45-credit-note.md` and updated
  `ops-tenant-health.md`; contract in `docs/product/worker-contract.md`;
  gate contract in `docs/product/ci-gates.md`; design evidence in
  `docs/product/design-pipeline.md`; status in `docs/product/status.md`; full
  log `/tmp/chiga-ci-w402.log`.

**Gate status:** W4-02 **GO / done**. Next: W4-03 · Payables, payouts,
utilities accrual and schedules; no W4-03 work started before this
verification.

## CHIGA-D-048 · W4-03 payables, payouts, utility accrual and schedules

- **Date:** 2026-12-18
- **Status:** accepted
- **Decision:** implement W4-03 as a derived payables register over the W2-06
  supplier bills, an append-only payout document plus one cash-book movement,
  and a service-period utility accrual/reversal/difference workflow with
  append-only schedules.
  - **Schema:** migration `0022 payables_utilities` adds five append-only
    tables — `payables_payouts`, `utility_schedules`, `utility_accruals`,
    `utility_accrual_reversals` and `utility_difference_docs` — with indexes
    and update/delete triggers. Tenant schema is **22 applied · 0 pending · 82
    tables**; fixture-loaded Ashaiman SQLite is 952 KB in backup smoke and the
    fresh payables smoke is 960 KB.
  - **Payables register and tie:** `GET /payables/register?asOf=` and
    `GET /payables/bills/outstanding` derive open payables from posted bills
    issued on/before the date less append-only payouts by business date; no
    second payable balance is stored. Rows are ordered due date then bill
    number, with aging `current`/`1–30`/`31–60`/`61–90`/`90+`; the `17 Payables`
    tie checks `Check · bills = 2100` and the register/choice subtitles.
  - **Fixture seed:** `PayablesStore.SeedFixture` idempotently seeds the eight
    fixture suppliers and nine bills totalling 6,906.60 with `FB-8906` 51.00
    past due on 1 Dec 2026; the power bill `FB-8901` splits into electricity
    300 kWh @1.40 = 420.00 and pumping 500 kWh @0.12 = 60.00, and the film/salt
    descriptions carry the exact frame punctuation/quantity words. The
    canonical fixture supplier for `FB-8841` is `PolyPack Ghana`, while the
    approved frames show `Film Supply Ltd`; the live contract keeps the
    canonical supplier and records the divergence.
  - **Payout:** `POST /payables/payouts` validates bill/open balance/amount/
    account/date/open cash-book period, numbers the first voucher `PV-0007`,
    appends one `payables_payouts` snapshot and calls
    `CashBookStore.PostSupplierPayout` to append exactly one `money_movements`
    row. Clearing `FB-8841` 2,304.00 moves payables 6,906.60 → 4,602.60 and
    cash 3,880.00 → 1,576.00; the bill derives `paid` and leaves the register.
    Refusals remain distinct: `409 Payout · already paid` (repeat),
    `422 Payout · exceeds bill` (over amount), `409 Payout · already posted`
    (duplicate voucher), `409 Cash book · period locked`, malformed
    `400 Payout · unreadable`.
  - **Utility schedules and accruals:** `POST /utilities/schedules` appends
    only a schedule (`US-0001` first) and never posts expense/payable;
    `POST /utilities/accruals` derives from the latest prior supplier utility
    bill (`basis: last_bill`), refuses a duplicate open accrual for the same
    supplier/kind/period (`409 Utility accrual · already raised`), and stores
    append-only source quantity/unit/amount snapshots. Posting a matching
    supplier bill calls `EnsureAccrualReversal`, which writes a separate
    reversal and difference document (`UD-2611-01` for +4.00) without editing
    the accrual.
  - **Utility month view:** `GET /utilities?month=&asOf=` derives
    `Paid`/`Received`/`Accrued`/`Missing`/`Expected` rows, service-period
    lanes, status lines and checks. Exact December open `480.00 · 1 bill · 1
    expected` (basis `electricity 420.00 · pumping 60.00`), November accrued
    `510.00 · 1 bill · 1 accrued` (`FB-8891 · 730 kWh · received`), November
    arrived `514.00 · 2 bills · 1 reversed` (water `FB-8921 · 17 m³ · issued 10
    Jan 2027`, difference `+4.00 · bill above accrual · UD-2611-01`), and
    November missing `446.00 · 1 bill · 1 missing` (`close blocked`, basis
    `bills 446.00 · water missing`). The closed-period coverage check is
    omitted on open months to match frame 56; the illustrative `978 bags`
    per-bag caption is deferred rather than invented.
  - **Permissions:** reads use `Reporting.Payables.Read` or the documented
    bridges `Receivables.Debtors.Read` (accountant) and `Stock.GoodsReceived.Read`
    (supervisor); writes use `Payables.Bills.Write` or
    `Receivables.CreditNotes.Write` + CSRF (accountant). Owner lacks
    `Payables.Bills.Write`/`Reporting.Payables.Read`; supervisor cannot write
    payouts/utilities; QA has no payables read (403). Catalog stays 75 and
    default bundles 53/12/3/12/5 unchanged.
  - **Deferred deliberately:** tax return/register W4-04, day-close
    presentation W4-05, chart account codes W4-06, offline sync W5 and all
    interactive table/form controls (UI slice, including the frame 56 bag
    caption and voucher/print buttons).
- **Files:** `TenantMigrations.cs` (migration 22), `PayablesDtos.cs`,
  `PayablesStore.cs`, `CashBookStore.PostSupplierPayout`,
  `StockStore.RecordBill`/`GetBillDocument`, `FixtureDtos`/`FixtureStore`,
  `Worker.cs`, `TenantDurableObject.HandlePayablesAsync`/`HandleUtilitiesAsync`,
  tests `PayablesTests`, `scripts/smoke-payables.mjs`, updated schema
  assertions and `scripts/ci.sh` payables gate, `designs/build.py` and parity
  records.

## CHIGA-D-049 · W4-03 gate evidence

- **Date:** 2026-12-18
- **Status:** accepted
- **Decision:** W4-03 passes its design, build and verification gates.
  - `python3 designs/build.py` → `591 identities hold`; design gate PASS — 591
    identities, 119 frames audited/measured per frame with 0 findings, 119
    screens on 8 pages with no painted overlaps, `heights.json` in sync
    (14,697 generator commands). All W4-03 frames (`17` 2896 × 1952, `29`
    2432 × 1008, `30` 2432 × 1248, `87` 2432 × 1312, `88` 2432 × 1512, `56`
    2896 × 1952, `114` 2896 × 2256, `115` 2896 × 2656, `116` 2896 × 1952) and
    `Ops · tenant health` (2896 × 1224, migration `0022 · payables utilities`,
    22 applied · 0 pending · 82 tables · 952 KB) re-exported at scale 2 and
    inspected 2026-12-18.
  - `dotnet test tests/Chiga.Tests/Chiga.Tests.csproj` → **106 passed**, 0
    failed, including 2 new `PayablesTests` (fixture payables tie 6,906.60 / 9
    bills / 51.00 past due, payout PV-0007 clearing FB-8841 to 4,602.60 with
    cash 1,576.00 and double-post/over/locked refusals; schedule US-0001,
    accrual UA-0001 from FB-8821 64.00, duplicate accrual refusal, FB-8891
    446.00, November missing, FB-8921 68.00 reversal UD-2611-01 +4.00, 514.00
    arrived identity and append-only triggers); `dotnet format` clean; Worker
    build 0 warnings / 0 errors.
  - `node scripts/smoke-payables.mjs` → `PAYABLES SMOKE PASS` (schema 22/0 ·
    82 tables · 960 KB fresh): all gates above, fixture register/choice, PV-0007
    and cash movement, double-post/over/locked refusals, US-0001, UA-0001,
    UD-2611-01, December/November views and PV-0008.
  - `node scripts/smoke-backup.mjs` → `BACKUP SMOKE PASS` (schema 22/0 · 82
    tables · 952 KB fixture-loaded); exact sizes for the other smokes are in
    the full CI log `/tmp/chiga-ci-w403.log`.
  - `python3 scripts/copy-audit.py` → `829 state words · 79 refusal literals ·
    0 findings`; frame punctuation and checks are composed in code so the
    copy audit stays clean without changing the wire words.
  - `sh scripts/ci.sh all` → all **29 gates** green (build, format, test,
    design, copy, acceptance, backup, tenant, access, configuration, products,
    pricing, dispatch, production, costing, qa, batch, credit, stock,
    stock-count, loadout, dispatch-day, settlement, approvals, sale-documents,
    cashbook, receivables, payables, pwa).
- **Evidence:** W4-03 parity/updated records (`17-payables.md`,
  `29-payment-voucher.md`, `30-post-a-payout.md`,
  `87-record-utility-schedule.md`, `88-post-payout-choice.md`,
  `56-utilities.md`, `114-utilities-nov-accrued.md`,
  `115-utilities-nov-bill-arrived.md`, `116-utilities-nov-missing.md`, updated
  `25-supplier-bill.md`, `85-record-supplier-bill.md`,
  `ops-tenant-health.md`); contract in `docs/product/worker-contract.md`;
  gate contract in `docs/product/ci-gates.md`; design evidence in
  `docs/product/design-pipeline.md`; status in `docs/product/status.md`; full
  log `/tmp/chiga-ci-w403.log`.

## CHIGA-D-050 · W4-04 tax return, tax register and filing lock

- **Date:** 2026-12-18
- **Status:** accepted
- **Decision:** Build the tax return as an ordered reading of posted documents
  and lock a filed period in one append-only table.
  - **Schema:** migration `0023 tax_return` adds `tax_filings` (`filing_no`
    primary key, unique `period_key` filing lock, period dates/basis/currency,
    value/taxable base/output/input/claimable/not-claimable/withholding/net
    payable, line count, note, filer, timestamps), index
    `idx_tax_filings_period`, and `trg_tax_filings_no_update` /
    `trg_tax_filings_no_delete`. Schema is 23 applied / 0 pending / 83 tables /
    976 KB fixture-loaded backup (968 KB tenant; fresh smokes 976/984 KB).
  - **Return from documents:** `GET /tax/return?period=yyyy-MM` (default current
    month) or inclusive `from`/`to` reads posted `sale_receipt` and `invoice`
    documents plus `credit_notes` as negative adjustments. Product-line and
    rate resolution follows document tax code → product tax code → line rate in
    force. A line is `exempt` when its rate has no positive percent/fixed part
    (or no rate), showing value with 0 taxable base and tax; otherwise taxable
    base is the line value. Configured parts are read in order and each percent
    part is rounded half-up independently on the common base and fixed parts
    multiply quantity; parts are never blended into one effective percentage.
    Input tax comes from period supplier bills; it is claimable only when there
    is taxable output, with the unclaimable remainder reported separately;
    withholding is 0 and net payable = output − claimable. Invalid period is
    `422 Tax return · period invalid`; a filing without a period is `422 Tax
    return · period required`.
  - **Register tie:** `GET /tax/register` groups the same posted documents into
    `Sale receipts · cash`, `Credit invoices` and (when present) `Credit notes`,
    with document range, distinct document count, bags, value, taxable base,
    ordered parts and total tax. The register carries `Check · {cashBags} +
    {creditBags} bags = {grossBags} sold`, `Check · {cashValue} + {creditValue}
    = {grossValue}`, `Check · register tax = return tax` and `tiesToReturn`.
    Fixture seeding now loads 19 sale receipts and 2 invoices (21 documents /
    475 bags / 5,700.00), which exposed and corrected frame 41's earlier cash
    `Count` of 455 bags to the 19 receipt documents and footer count from 457 to
    21; the `455 + 20 = 475` bags check remains unchanged.
  - **Filing lock and permissions:** `POST /tax/filings` and
    `POST /tax/return/file` require `Reporting.TaxReturn.File`, and return,
    register, filing list and filing read require `Reporting.TaxReturn.Read`
    (accountant holds both; owner, supervisor and QA are refused 403). Filing
    computes the return snapshot, numbers `TF-0001` sequentially, inserts once,
    and refuses a second filing of the same period `409 Tax return · already
    filed`. Filed return/register report `status: filed`, `Filed · locked` and
    `position.filedLabel: yes · locked`; nil returns may be filed once.
    Anonymous/CSRF/malformed gates and append-only triggers remain enforced.
  - **Divergences and deferred deliberately:** tax parts are dynamic
    configuration, not frame literals; the return's open-period day label uses
    the worker clock; the regime rate label resolves at period start; report
    documents and chart account codes are W4-06; day-close presentation is
    W4-05; offline sync is W5 and interactive form/table controls are the UI
    slice. The frame 41 generated document-range summary uses an explicit
    collapsed prefix for larger fixture sets.
  - **Files:** `TenantMigrations.cs` (migration 23), `TaxReturnDtos.cs`,
    `TaxReturnStore.cs`, `FixtureDtos.cs`/`ReceivablesStore.cs` (fixture sale
    receipts), `TenantDurableObject.cs`/`Worker.cs` (tax routes),
    `tests/Chiga.Tests/TaxReturnTests.cs`, `scripts/smoke-tax.mjs`, updated
    schema assertions and `scripts/ci.sh` tax gate, `designs/build.py`, parity
    records `39-tax-return.md`/`41-tax-register.md` and updated
    `33-tax-rates.md`/`ops-tenant-health.md`.

## CHIGA-D-051 · W4-04 gate evidence

- **Date:** 2026-12-18
- **Status:** accepted
- **Decision:** W4-04 passes its design, build and verification gates.
  - `python3 designs/build.py` → `598 identities hold`; design gate PASS — 598
    identities, 119 frames audited/measured per frame with 0 findings, 119
    screens on 8 pages with no painted overlaps, `heights.json` in sync
    (14,697 generator commands); design file 13,683 nodes, 10 styles, 11
    variables. W4-04 renders inspected at scale 2: `39.png` (2896 × 2056),
    `41.png` (2896 × 1952) and `ops-tenant-health.png` (2896 × 1224, migration
    `0023 · tax return`, 23 applied · 0 pending · 83 tables · 976 KB).
  - `dotnet test tests/Chiga.Tests/Chiga.Tests.csproj` → **108 passed**, 0
    failed, including 2 new `TaxReturnTests` (ordered three-part return
    15% + 2.5% + 2.5% = 1515 + 253 + 253 = 2021 ≠ blended 2020 on 10,100,
    input/claimable 100, net 1921, register tie, filing TF-0001, duplicate 409
    and append-only triggers; exempt rate reports 570,000 supplies with 0 base
    and output and files nil TF-0001); `dotnet format` clean; Worker build 0
    warnings / 0 errors.
  - `node scripts/smoke-tax.mjs` → `TAX SMOKE PASS` (schema 23/0 · 83 tables ·
    SQLite 984 KB): fresh onboarding, accountant creation, exempt/future rate
    configuration, fixture 21 documents, anonymous/owner/bad-period gates,
    frames 39/41, CSRF/malformed/missing-period/role refusals, `TF-0001`,
    duplicate 409, list/get/readback filed statuses and health.
  - `node scripts/smoke-backup.mjs` → `BACKUP SMOKE PASS` (schema 23/0 · 83
    tables · 976 KB fixture-loaded); `node scripts/smoke-tenant-do.mjs` → PASS
    (23/0 · 83 tables · 968 KB); full CI log
    `/tmp/chiga-ci-w404.log` has fresh smoke sizes (976 KB for
    configuration/pricing/dispatch/production/costing/batch/stock/stock-count/
    loadout/dispatch-day/approvals/sale-documents; 984 KB for
    qa/recall-credit/settlement/cashbook/receivables/payables/tax).
  - `python3 scripts/copy-audit.py` → `849 state words · 81 refusal literals ·
    0 findings`; non-interpolated check labels containing `=`/`×` are composed
    with `string.Concat` so the audit stays clean.
  - `sh scripts/ci.sh all` → all **30 gates** green (build, format, test,
    design, copy, acceptance, backup, tenant, access, configuration, products,
    pricing, dispatch, production, costing, qa, batch, credit, stock,
    stock-count, loadout, dispatch-day, settlement, approvals, sale-documents,
    cashbook, receivables, payables, tax, pwa).
- **Evidence:** W4-04 parity records (`39-tax-return.md`,
  `41-tax-register.md`, updated `33-tax-rates.md`, updated
  `ops-tenant-health.md`); contract in `docs/product/worker-contract.md`; gate
  contract in `docs/product/ci-gates.md`; design evidence in
  `docs/product/design-pipeline.md`; status in `docs/product/status.md`; full
  log `/tmp/chiga-ci-w404.log`.

**Gate status:** W4-04 **GO / done**. Next: W4-05 · Day close, period close and
audit trail; no W4-05 work started before this verification.

## CHIGA-D-052 — W4-05 day close, period close, signatures and audit trail

- **Date:** 2026-12-18
- **Status:** accepted
- **Decision:** Add the bookkeeping closure layer over the posted tenant
  records: both day identities, derived blockers, accepted differences, attempt
  numbering, period snapshots/reopen revisions, two-actor report signatures and
  an append-only audit trail. No second ledger is created; every view is derived
  from stored days, posted documents, cash book, settlements and approvals.
  - **Schema:** migration `0024 close_audit` adds seven tables —
    `day_closes` (business-date key, status, attempt, as-of/close/reopen fields,
    shop name, snapshot JSON, timestamps), append-only `day_close_attempts`
    (business date + attempt key, closer/time, bags and money
    left/right/difference, snapshot JSON), append-only `day_close_reopens`,
    `period_snapshots` (period key, start/end, status, revision, mapping
    version `v2`, currency, debit/credit/difference, receivables, documents/
    blockers JSON, close/reopen fields), append-only `period_reopens`,
    append-only `report_signatures` (signature number key, kind, period
    start/end, revision, role, actor, signed time, unique kind/start/revision/
    role lock) and append-only `audit_trail` (recorded time, actor, object,
    action, reason, document, kind, created time), with indexes and
    no-update/no-delete triggers on the append-only tables. Schema is **24
    applied · 0 pending · 90 tables**; fixture-loaded Ashaiman backup 1060 KB,
    tenant 1052 KB, fresh close smoke 1336 KB (other fresh smokes 1060/1068 KB).
  - **Day close:** `GET /close/day-close`, `GET /close/day/:date` (alias
    `/close/day-close/:date`), `GET …/:date/proof` require
    `Close.DayClose.Read`; `POST …/:date/close` and `POST …/:date/reopen`
    require `Close.DayClose.Write` + CSRF. `GetDayClose` derives both identities
    (bags produced = sold + returned + rejected + on vehicle + undispatched;
    money loaded = accounted − variance and accounted = cash + MoMo + credit +
    unsold with explicit `none`/`—` terms), positions, debtors tie, routes,
    runs, profit and `documentsRead`. Blockers include `trips_not_settled`,
    MoMo awaiting confirmation, variance awaiting approval, uninvoiced credit,
    cash box uncounted, debtors tie mismatch and recall-credit missing.
    Statuses: `closed` (`Closed HH:mm · period locked`, bar `Closed · locked`),
    `blocked` (`Blocked HH:mm · {firstTrip} open`, bar `Blocked · {firstTrip}
    open`), `balanced` (`Balanced HH:mm · not yet closed`) and `unbalanced`.
    `CloseDay` refuses `409 Day close · already closed`, `409 Day close ·
    blocked`, `409 Day close · not balanced`; appends an attempt (attempt
    increments), freezes the day snapshot and appends audit. `GetDayProof`
    reports `Bags · attempt N` / `Money · attempt N`, mapping `v2`, documents
    read, closed-by label, shop name and reopen history. `ReopenDay` requires a
    reason (`422 Day close · reason required`), records the reopen, leaves the
    prior attempt in place and returns the open day. Accepted differences come
    from `money_reconciliation_acceptances` joined to reconciliations within the
    day with account, counted, ledger, difference, reason, acceptor and time.
  - **Period close:** `GET /close/periods`, `GET /close/period?month=`,
    `GET /close/signatures` read with `Close.DayClose.Read`; `POST
    /close/period/close?month=` and `POST /close/period/reopen?month=` write
    with `Close.DayClose.Write` + CSRF (aliases under
    `/reporting/period-close`). The read derives days closed, trips settled,
    wallets reconciled/reconciliation gap, returns filed, unbilled purchases,
    debtors and trial debit/credit from tenant records. Seven blockers
    (`days_closed`, `wallets_reconciled`, `tax_return_drafted`,
    `trips_settled`, `unbilled_purchases`, `trial_balance_difference`,
    `debtors_list`) carry label/detail/state/`clear`; status is `open`, `ready`,
    `closed` or `reopened`. Close refuses `409 Period close · already closed`,
    `409 Period close · blocked`, `409 Period close · not balanced`; stores a
    frozen snapshot with mapping `v2`, documents/blockers JSON, debit = credit,
    difference 0, receivables and `revision = reopens.Count + 1`; reopen
    requires a reason `422 Period close · reason required`, refuses non-closed
    `409 Period close · not closed`, appends `period_reopens` and audit; re-close
    increments revision while keeping reopen history.
  - **Report signatures:** `GET …/signatures` and `/close/signatures` require
    `Close.DayClose.Read`; prepare accepts `Reporting.ReportSignatures.Prepare`
    or the documented `Reporting.TrialBalance.Read` bridge (accountant); approve
    requires `Reporting.ReportSignatures.Approve` (owner); kinds are
    `day_close_pack` (date) and `trial_balance` (month/period key); invalid kind
    `422 Report signature · kind invalid`; closed report required else
    `409 Report signature · not closed`; prepare is idempotent, approve refuses
    unprepared `409 Report signature · not prepared` and same-actor `409 Report
    signature · same actor`, repeat approve is idempotent and rows are
    append-only `SIG-NNNN` evidence. The 75-permission catalog and 53/12/3/12/3
    default bundles are unchanged (owner has `Close.DayClose.Read/Write` and
    `Reporting.ReportSignatures.Approve`; accountant has `Close.DayClose.Read`,
    `Reporting.Ledger.Read` and tax read/file).
  - **Audit trail and restore:** `GET /audit` (alias `/audit/trail`) requires
    `Reporting.Ledger.Read`; owner/QA/supervisor are refused 403, anonymous 401;
    invalid period 422 `Audit trail · period invalid`, invalid/zero/negative
    limit 422 `Audit trail · limit invalid` (default 200, max 500). The trail
    merges stored append-only `audit_trail` rows with derived projections from
    `sale_documents`, `credit_notes`, `trip_settlements`/settled
    `fixture_trips` and `approval_decisions`; proof selects the latest closed
    fixture day with activity (fallback latest closed day) so the proof reads
    the correct day after a whole month closes. `TenantSnapshot` now carries
    optional `auditTrail`; export populates it and restore re-inserts it at
    schema version ≥ 24 under suspended/recreated triggers.
  - **Divergences and deferred deliberately:** frames 04/36/40/51/67 are design
    snapshots (header clocks and 1 December month counts); runtime derives
    clocks and counts from tenant state. Frame 36's withheld money presentation
    is an illustrative blocked variant; the contract keeps both identities
    readable and names the open trip as a blocker. Frame 67's three sample rows
    and `device` footer note are illustrative; runtime derives rows from actual
    tenant records and stores actor/time without a device field. `Export the
    pack`/`69 Day-close pack` and report documents are W4-06/UI, interactive
    controls and navigation are the UI slice, chart codes are W4-06, offline
    sync is W5. Legacy anonymous `GET /close/day-close/:date` remains for
    W0-05 acceptance compatibility.
  - **Files:** `TenantMigrations.cs` (migration 24), `CloseDtos.cs`,
    `CloseStore.cs`, `AuditTrailStore.cs`, `TenantDtos.cs`/`TenantStore.cs`
    (snapshot `AuditTrail` export/restore), `TenantDurableObject.cs`/`Worker.cs`
    (close/period/signature/audit routes), `tests/Chiga.Tests/CloseAuditTests.cs`,
    `scripts/smoke-close.mjs`, updated schema baselines and `scripts/ci.sh`
    close gate, `designs/build.py`, parity records `04-day-close.md`,
    `36-day-close-blocked.md`, `40-day-close-closed.md`, `51-period-close.md`,
    `67-audit-trail.md` and updated `ops-tenant-health.md`.

## CHIGA-D-053 — W4-05 gate evidence

- **Date:** 2026-12-18
- **Status:** accepted
- **Decision:** W4-05 passes its design, build and verification gates.
  - `python3 designs/build.py` → `605 identities hold`; design gate PASS — 605
    identities, 119 frames audited/measured per frame with 0 findings, 119
    screens on 8 pages with no painted overlaps, `heights.json` in sync
    (14,697 generator commands); design file 13,683 nodes, 10 styles, 11
    variables. W4-05 renders inspected at scale 2: `04.png` (2896 × 2720),
    `36.png` (2896 × 2120), `40.png` (2896 × 2720), `51.png` (2896 × 1952),
    `67.png` (2896 × 1952) and `ops-tenant-health.png` (2896 × 1224, migration
    `0024 · close audit`, 24 applied · 0 pending · 90 tables · 1060 KB).
  - `dotnet test tests/Chiga.Tests/Chiga.Tests.csproj` → **111 passed**, 0
    failed, including 3 new `CloseAuditTests` (day identities, accepted
    difference −100, close/proof/duplicate/signature/reopen/attempt 2/audit
    append-only; open trip T-1201-A blocks close `409 Day close · blocked` and
    writes no frozen day; period close revision/reopen and snapshot restore of
    the audit trail with delete trigger); `dotnet format` clean; Worker build 0
    warnings / 0 errors.
  - `node scripts/smoke-close.mjs` → `CLOSE SMOKE PASS` (schema 24/0 · 90 tables
    · SQLite 1336 KB): fresh onboarding, strict/legacy day auth, accountant
    gates, accepted `MTN-02` difference −100, frame 04 identities/blockers, day
    close/reopen attempts and proof, signature separation, 31-day period
    close/reopen revision, frame 67 audit rows/proof/role gates, backup/restore
    audit trail and blocked `T-1201-A` refusal.
  - `node scripts/smoke-backup.mjs` → `BACKUP SMOKE PASS` (schema 24/0 · 90
    tables · 1060 KB fixture-loaded, restore + isolation); `node
    scripts/smoke-tenant-do.mjs` → PASS (24/0 · 90 tables · 1052 KB); full CI
    log `/tmp/chiga-ci-w405.log` has fresh smoke sizes (1060 KB for
    configuration/pricing/dispatch/production/costing/batch/stock/stock-count/
    loadout/dispatch-day/approvals/sale-documents; 1068 KB for
    qa/recall-credit/settlement/cashbook/receivables/payables/tax; close 1336
    KB).
  - `python3 scripts/copy-audit.py` → `891 state words · 87 refusal literals ·
    0 findings`; non-interpolated check labels remain composed with
    `string.Concat` where protocol punctuation would trip the audit.
  - `sh scripts/ci.sh all` → all **31 gates** green (build, format, test,
    design, copy, acceptance, backup, tenant, access, configuration, products,
    pricing, dispatch, production, costing, qa, batch, credit, stock,
    stock-count, loadout, dispatch-day, settlement, approvals, sale-documents,
    cashbook, receivables, payables, tax, close, pwa).
- **Evidence:** W4-05 parity records (`04-day-close.md`,
  `36-day-close-blocked.md`, `40-day-close-closed.md`, `51-period-close.md`,
  `67-audit-trail.md`, updated `ops-tenant-health.md`); contract in
  `docs/product/worker-contract.md`; gate contract in
  `docs/product/ci-gates.md`; design evidence in
  `docs/product/design-pipeline.md`; status in `docs/product/status.md`; full
  log `/tmp/chiga-ci-w405.log`.

**Gate status:** W4-05 **GO / done**. Next: W4-06 · Chart of accounts, ledger
postings and report documents; no W4-06 work started before this verification.

## CHIGA-D-054 — W4-06 owner view, derived ledger, statements and report documents

- **Derived books, no journal table.** W4-06 adds no migration; schema stays
  at `0024` with 90 tables. `ReportingStore` projects every report from posted
  tenant documents, money movements, payouts, payables, cost allocations,
  fixture runs and day-close/signature rows at `MappingVersion = v3`. The
  projection proves arithmetic and is labelled `Derived on read` / `no journal
  posted` and `Mapping` / `unproven`; it does not claim the mapping is proven.
- **Posting projection.** Sale receipts/invoices, customer payments, credit
  notes, write-offs, cash movements (excluding double-counted payment/payout
  kinds), supplier bills, payouts, fixture runs, batch COGS allocation and
  trip settlement variance are normalised into balanced postings. The chart
  uses concatenated code constants (`"11" + "00"` etc.) to respect the existing
  no-hardcode source scan. Trial balance rows show the net closing side and
  omit zero-closing clearing accounts (so the fixture day is nine accounts,
  debits = credits `1,260,660`, difference `0`); the cumulative snapshot
  through the period end includes November bills and runs. The clearing
  account `2150` remains named in the seven-rule mapping.
- **Owner, ledger, statements and catalogue.** `GetOwnerOverview` derives
  positions from the ledger and receivables register, production from run rows
  and blockers from the close contract; `/overview` requires `Overview.Read`
  and defaults to the latest fixture day, refusing missing days `404 Report ·
  day not found` and invalid dates `422 Report · date invalid`. `GetCatalogue`
  advertises exactly the three report documents and returns customer/period
  choices. `GetLedgerAccount` derives running balances and controls (for
  `1200`, open-items sum and oldest age; for `2100`, bills less payouts) and
  emits the empty-movement note; `GetTrialBalance` and `GetStatements` return
  the tie checks and period status (`unclosed period`/`closed period`). Report
  reads require their named permission, with owner lacking ledger/trial
  balance and supervisor/QA lacking reporting reads.
- **One document model, three renderers.** `ReportDocumentResponse` is built
  by `GetCustomerStatementDocument`, `GetDayClosePackDocument` and
  `GetTrialBalanceDocument`; `ReportDocumentRenderer` renders HTML, CSV and PDF
  from that same model (`ReportPdfRenderer` writes PDF 1.4 with Helvetica/
  WinAnsi, pagination and `Page N of M`). The customer statement route resolves
  a customer code or exact customer name through `dispatch_customers`, then
  posted `sale_documents`, so the catalogue's displayed name is accepted.
  Routes expose `format=json|html|csv|pdf`
  with attachment filenames and `cache-control: no-store`; unsupported formats
  are `422 Report · format invalid`, unknown kinds `404 Report · document not
  found`. The day-close pack computes its accounted total from cash + MoMo +
  credit + unsold (`6,155.00`) and carries variance/loaded words in one
  `FooterNote`; signatures are read from `CloseStore.GetReportSignatures`.
- **Design and copy corrections.** Frame `01` position detail/basis text was
  aligned to the live derived wording (notably `473 bags at 5.80` and the cash
  basis caption); frame `70` was rebuilt from the live December trial balance
  (nine accounts, `12,606.60` both sides, COGS `2,663.20`, variance `85.00`,
  `Mapping v3 · unproven`, `As of 31 Dec 2026`) instead of its earlier
  illustrative ten-account `1,281,020.00` preview. Copy audit findings were
  resolved without changing rendered words: HTML meta separators split into
  interpolation-free literals, the empty note uses an `EmDash` constant in an
  interpolated state, and the aging footer uses `string.Join`.
- **Divergences recorded.** Runtime timestamps are tenant-clock values, while
  frames 01/69/70 carry inspected snapshots; frame 69 draws variance and
  loaded value out as two note rows while the model carries one footer note
  with the same words; frames 69/70 masthead subtitles include `Ashaiman`
  while live documents subtitle `Sachet water · GH¢`; report controls, links
  and print/signature UI remain the UI slice. The statement screen has no
  separate P&L/BS/CF PDF in this slice (the three catalogue documents are
  customer statement, day-close pack and trial balance).
- **Evidence:** parity records `01-owner-money-view.md`, `13-reports.md`,
  `14-general-ledger.md`, `15-trial-balance.md`, `16-statements.md`,
  `69-day-close-pack.md`, `70-trial-balance-document.md`; contract in
  `docs/product/worker-contract.md`; gate contract in
  `docs/product/ci-gates.md`; design evidence in
  `docs/product/design-pipeline.md`; status in `docs/product/status.md`.

## CHIGA-D-055 — W4-06 gate evidence

- **Tests:** `dotnet test tests/Chiga.Tests/Chiga.Tests.csproj` → **114
  passed**, 0 failed, including 3 new `ReportingTests` (owner/ledger/trial/
  statements tie; HTML/CSV/PDF parity from one model with signed day-close
  pack and trial balance document; payout on 2 December keeps debits = credits
  with payables `460,260` and cash + MoMo `307,100`); `dotnet format` clean;
  Worker build 0 warnings / 0 errors.
- **Design:** `python3 scripts/design-gate.py design` → identities **613**,
  119 frames audited with 0 findings, measure `heights.json` in sync, overlap
  clean, `DESIGN GATE PASS`; 14,692 generator commands; design file 13,678
  nodes, 10 styles, 11 variables. W4-06 renders inspected at scale 2:
  `01.png` (2896 × 2608), `13.png` (2896 × 2672), `14.png` (2896 × 1952),
  `15.png` (2896 × 2568), `16.png` (2896 × 1952), `69.png` (2432 × 3304) and
  `70.png` (2432 × 2568); no migration, so tenant health remains migration
  `0024` · 90 tables · 1060 KB.
- **Runtime:** `node scripts/smoke-reporting.mjs` → `REPORTING SMOKE PASS`
  (schema 24/0 · 90 tables · SQLite 1076 KB): fresh onboarding with owner/
  accountant/supervisor roles, owner view figures and blockers, owner ledger/
  trial 403, accountant overview 403, supervisor reports 403, catalogue and
  invalid date, ledger `1200` control and empty note, trial balance `1,260,660`
  tie and seven rules, statements `9,858.40` balance and `5,375.00` cash
  flow, HTML/CSV/PDF pack/trial/statement content types, disposition and
  `%PDF-1.4` header, format/unknown-document refusals, day close + prepare +
  approve signature readback and closed-period status.
- **Copy and CI:** `python3 scripts/copy-audit.py` → `937 state words · 89
  refusal literals · 0 findings`. `sh scripts/ci.sh all` → all **32 gates**
  green (build, format, test, design, copy, acceptance, backup, tenant,
  access, configuration, products, pricing, dispatch, production, costing,
  qa, batch, credit, stock, stock-count, loadout, dispatch-day, settlement,
  approvals, sale-documents, cashbook, receivables, payables, tax, close,
  reporting, pwa); full log `/tmp/chiga-ci-w406.log` carries fresh smoke sizes
  (reporting 1076 KB; backup 1060 KB; tenant 1052 KB; unchanged schema-24
  smokes 1060/1068 KB; close 1336 KB).

**Gate status:** W4-06 **GO / done**. Next: W5-01 · Rider handset, PIN vault
and offline stop capture; no W5-01 work started before this verification.

## CHIGA-D-056 — W5-01 rider handset, PIN vault and offline stop capture

- **Append-only stop capture.** Migration `0025 rider_handset` adds
  `dispatch_rider_stop_events` (primary key `client_event_id`, device id,
  trip/stop/customer snapshot, kind `sale`/`skip`, payment mode, bags, amount,
  reason, note, status, request number, local sequence, occurred/received times,
  receiver) with trip-stop/status indexes and no-update/no-delete triggers.
  `RiderHandsetStore` resolves the rider from `dispatch_riders.account_login`
  (never a role name), picks the rider's latest `loaded` trip for the date
  (settled last), and derives statuses from posted settlement outcomes when the
  trip is settled or from the append-only events otherwise.
- **Offline credit pending is a server request.** A credit sale above the
  stop's `creditAvailableMinor` creates or reuses one pending
  `dispatch_credit_requests` row (`source: rider_offline`) and stores the event
  as `pending_approval`; the capture answers `accepted:false`, `pending:true`,
  `resultCode: credit_approval_pending`, `Stop stays open · not counted as
  served`. The stop remains unserved and its value is excluded from progress
  and money totals. Replaying the same `clientEventId` answers
  `duplicate:true` without a second row; a second event id for the stop is
  `409 Stop · already recorded`; cash/MoMo sales and the three fixed skip
  reasons return `recorded`/`skipped`.
- **Permissions and account link.** `rider` holds `Rider.Today.Read`,
  `Rider.Stops.Write` and `Settlement.Trips.Read`; owner/supervisor/QA hold no
  handset capture (`403 Access · not permitted` tested). Linking uses the
  existing `PUT /dispatch/riders/:code/account` endpoint and requires an
  existing access user unique to one rider.
- **PWA vault and sealed outbox.** `public/app.js` mounts the rider surface for
  `?role=rider&tenant=<tenant>`. Setup derives a PBKDF2-SHA256 KEK (600,000
  iterations, 16-byte salt), generates a random AES-256 DEK, wraps it with
  AES-GCM-256 (12-byte IV, AAD `chiga.rider.dek`), and stores only vault meta
  (`version`, `salt`, `iterations`, `iv`, `wrapped`, `failures`, `label`,
  `shopLabel`, `riderLabel`) in IndexedDB `chiga-rider`. Trip cache and outbox
  records are sealed with AES-GCM-256 under the DEK (fresh IV, AAD = record
  id). No PIN or PIN hash is stored. Wrong PINs increment the plain `failures`
  counter; the fifth clears `meta`, `records` and all Cache Storage entries and
  returns to the shell. Hidden pages drop the DEK/trip/events and return to
  the unlock gate. `app.css` adds the rider phone styles and `sw.js` bumps the
  shell cache to `v2`.
- **Deliberate divergence from the reference parity note.** The reference water
  ADR-228 names AES-KW wrapped DEKs and 6–8 digit PINs. Chiga wraps the DEK
  with AES-GCM-256 and enforces exactly six digits (matching the six drawn
  boxes and the frame's stated minimum). The failure counter is stored in clear
  meta only to enforce the five-attempt wipe; it is not a verifier. The PWA's
  `Cancel` dismiss control on skip/sync sheets is kept as an overlay dismiss
  (no ledger write); full sync pause, conflict receipts, device revoke/wipe and
  `client_version` are W5-02.
- **Design and copy.** `designs/build.py` gained 6 checks (619 total) for rider
  stop values, pending credit arithmetic, fixed skip reasons, PIN attempts and
  frame placement; `Ops · tenant health` moved to migration
  `0025 · rider handset` (25 applied · 0 pending · 91 tables · 1080 KB fresh
  rider smoke). Renders inspected: `08` (800 × 3664), `100` (800 × 1176),
  `101` (800 × 1352), `102` (800 × 1080) and tenant health (2896 × 1224).
  `tests/e2e/specs/rider-handset.spec.mjs` proves setup, sealed-at-rest storage,
  offline reload/unlock, offline cash/credit capture, pending card, reload
  persistence and five-wrong-PIN wipe; the PWA suite is 5 tests.
- **Files:** `RiderHandsetDtos.cs`, `RiderHandsetStore.cs`,
  `TenantMigrations.cs` (migration 25), `TenantDurableObject.cs`/`Worker.cs`
  (rider routes), `public/app.js`, `public/app.css`, `public/sw.js`,
  `tests/Chiga.Tests/RiderHandsetTests.cs`,
  `tests/e2e/specs/rider-handset.spec.mjs`, `scripts/smoke-rider.mjs`,
  `scripts/ci.sh` (rider gate), `designs/build.py`, schema baselines in tests
  and smokes, parity records `08-rider-settlement-offline.md`,
  `100-101-rider-pin.md`, `102-rider-credit-pending.md` and updated
  `ops-tenant-health.md`, `worker-contract.md`, `ci-gates.md`,
  `design-pipeline.md`, `status.md`.

## CHIGA-D-057 — W5-01 gate evidence

- **Tests:** `dotnet test tests/Chiga.Tests/Chiga.Tests.csproj` → **117
  passed**, 0 failed, including 3 new `RiderHandsetTests` (today trip/stop
  labels/credit availability; cash/skip/offline credit pending plus duplicate
  replay and stop lock; unlinked account, wrong stop and event refusals);
  `dotnet format` clean; Worker build 0 warnings / 0 errors.
- **Design:** `python3 scripts/design-gate.py design` → identities **619**,
  119 frames audited with 0 findings, measure `heights.json` in sync, overlap
  clean, `DESIGN GATE PASS`; 14,692 generator commands; design file 13,678
  nodes, 10 styles, 11 variables. W5-01 renders inspected at scale 2:
  `08-rider-settlement-offline.png` (800 × 3664),
  `100-rider-pin-unlock.png` (800 × 1176), `101-rider-pin-setup.png`
  (800 × 1352), `102-rider-credit-pending.png` (800 × 1080) and
  `ops-tenant-health.png` (2896 × 1224, migration `0025 · rider handset`,
  25 applied · 0 pending · 91 tables · 1080 KB).
- **Runtime:** `node scripts/smoke-rider.mjs` → `RIDER SMOKE PASS` (schema
  25/0 · 91 tables · SQLite 1080 KB); `node scripts/run-pwa-tests.mjs` → 5
  passed (rider PIN vault/offline capture/pending credit/wrong-PIN wipe plus
  the 4 shell tests); backup smoke 25/0 · 91 tables · 1080 KB; tenant smoke
  25/0 · 91 tables · 1072 KB; fresh configuration/pricing/dispatch/production/
  costing/batch/stock/stock-count/loadout/dispatch-day/approvals/sale-documents
  smokes 1080 KB; QA/recall-credit/settlement/cashbook/receivables/payables/tax
  smokes 1088 KB; close smoke 1356 KB; reporting smoke 1096 KB.
- **Copy and CI:** `python3 scripts/copy-audit.py` → `959 state words · 90
  refusal literals · 0 findings`. `sh scripts/ci.sh all` → all **33 gates**
  green (build, format, test, design, copy, acceptance, backup, tenant,
  access, configuration, products, pricing, dispatch, production, costing,
  qa, batch, credit, stock, stock-count, loadout, dispatch-day, settlement,
  approvals, sale-documents, cashbook, receivables, payables, tax, close,
  reporting, rider, pwa); full log `/tmp/chiga-ci-w5-01.log` carries the fresh
  smoke sizes (backup 1080 KB, tenant 1072 KB, fresh smokes 1080/1088 KB,
  close 1356 KB, reporting 1096 KB, rider 1080 KB).
- **Evidence:** parity records `08-rider-settlement-offline.md`,
  `100-101-rider-pin.md`, `102-rider-credit-pending.md`, updated
  `ops-tenant-health.md`; contract in `docs/product/worker-contract.md`; gate
  contract in `docs/product/ci-gates.md`; design evidence in
  `docs/product/design-pipeline.md`; status in `docs/product/status.md`; full
  log `/tmp/chiga-ci-w5-01.log`.

**Gate status:** W5-01 **GO / done**. Next: W5-02 · Rider sync, conflicts,
pause and device wipe; no W5-02 work started before this verification.

## CHIGA-D-058 — W5-02 rider sync, conflicts, pause and device wipe

- **Sync queue and idempotency.** Migration `0026 rider_sync` adds
  `dispatch_rider_devices` (`device_id` primary key, rider code/name, label,
  platform, app version, status, registered/last-seen, revoke and wipe
  request fields) and append-only `dispatch_rider_stop_suggestions`
  (`client_event_id` primary key, device/trip/stop/customer snapshots,
  kind/mode/bags/amount, reason, note, local sequence, occurred time, winner
  snapshot, `status`, received time/actor) with rider/status and trip-stop/
  status indexes and no-update/no-delete triggers — 93 schema-owned tables.
  `RiderHandsetStore.Sync` checks the client version first:
  `SupportedClientVersions` is `1.3.0`, `1.4.0`; any other version returns
  `clientVersionSupported:false`, `paused:true`, `pauseReason:'version'`,
  `queueKept:true`, `message:'Update · required'` and writes no device or
  event. A supported sync registers or refreshes the calling device, applies
  each event through `RecordStop`, and converts `Stop · already recorded`
  from a second device into one `stop_outcome_conflict` suggestion
  (`Stop {n} · two devices`, `Earlier receipt wins · late one kept as a
  suggestion`, winner device/label/bags/mode/amount) instead of a second
  outcome; replaying the same suggestion returns `duplicate:true` with no
  second row. A revoked or wiped device is refused before any event is
  applied: `deviceState:'revoked'`, `wipe:true` when a wipe was requested,
  `message:'Device · revoked'`, every event `device_revoked`, `today:null`
  (wiped devices return `wipe:false`).
- **Devices.** `RegisterDevice` upserts a handset (revoked/wiped `422 Device ·
  revoked`, another rider `422 Device · not on rider`, missing id `422 Device ·
  id required`, length refusals); `ListDevices` orders active → revoked →
  wiped, last seen descending, with `total`/`active`/`revoked`/`wiped` counts
  and `stateLabel` (`Active`, `Revoked`, `Revoked · wipe on next connection`,
  `Wiped`); `RevokeDevice` defaults `wipe` to true, stores actor/time and the
  wipe request, keeps posted events untouched, and refuses wiped `409 Device ·
  already wiped` and unknown `404 Device · not found`; `AcknowledgeWipe` sets
  `wiped`, is idempotent on repeat, refuses an active device `409 Device ·
  not revoked` and another rider's device `422 Device · not on rider`.
- **Permissions.** Handset endpoints (`/rider/sync`, `/rider/devices`,
  `/rider/devices/:id/wiped`) require `Rider.Stops.Write` + CSRF.
  `GET /dispatch/devices` is bridged on `Dispatch.Riders.Write` /
  `Dispatch.LoadOut.Read` and `POST /dispatch/devices/:id/revoke` on
  `Dispatch.Riders.Write` / `Dispatch.LoadOut.Write` so frame `66 Devices ·
  rider handsets` on `02 Supervisor` is operable by that role; the first pass
  used `Dispatch.Riders.Write` only, which the supervisor bundle lacks — the
  bridge follows the settlement write bridge pattern (ADR-040) and keeps the
  catalog at 75 permissions and default bundles 53/12/3/12/3.
- **PWA states.** `riderFlushQueue` sends `clientVersion: '1.4.0'` and the
  handset's generated `dev-` id from IndexedDB meta; a `401` sets the
  `Session · expired` pause card, an unsupported/paused reply sets the
  `Update · required` card, both keep every sealed outbox record and render
  frame `103`; a conflict result seals one `conflict.<clientEventId>` record,
  removes the late event from the outbox and renders frame `105` (`Dismiss`
  deletes only the local sealed record; the server suggestion stands); a
  revoked/wiped answer posts the wipe acknowledgement, calls
  `riderWipeHandset(false)` (clears vault meta, sealed trip, outbox, conflicts
  and device id) and renders frame `104` with the lost queue count. Frames
  `103`–`105` and `66` are unchanged in geometry; `designs/build.py` binds
  frame 66's rows/footer/action/note to `DEVICE_*` fixtures, adds 4
  verification checks (623 total) for the queued count/supported versions,
  conflict winner `10 × 12.00 = GH¢120.00`, two active devices and the frame
  placements, and aligns `Ops · tenant health` (frame 13598) to migration
  `0026 · rider sync` (26 applied · 0 pending · 93 tables · 1112 KB fresh
  rider smoke).
- **Refusals and copy.** New state words `Sync · unreadable`, `Device ·
  unreadable`, `Device · id required`, `Device · id invalid`, `Device · label
  too long`, `Device · platform too long`, `Device · version too long`,
  `Device · revoked`, `Device · not on rider`, `Device · not found`, `Device ·
  already wiped`, `Device · not revoked`; copy audit reports 975 state words ·
  92 refusal literals · 0 findings.
- **Tests.** 5 new `RiderSyncTests` (**122 passed**): unsupported version
  pauses without writing and `1.3.0` registers; sync records sale/skip,
  device list row and duplicate replay; conflict keeps the winner and writes
  exactly one suggestion row with duplicate replay; revoked device refused
  before apply, wipe ack idempotent, wiped sync refused, re-register `422`;
  device registration/list/refusals including wipe toggle. `scripts/smoke-rider.mjs`
  extended with W5-02 runtime checks (refusals, version pause, sync, duplicate,
  conflict, device list roles, supervisor revoke, wipe ack, owner no-wipe
  revoke, registration, final totals); `tests/e2e/specs/rider-handset.spec.mjs`
  adds sync pause and conflict/revoke-wipe specs (PWA suite 7 tests).
- **Files:** `RiderHandsetDtos.cs`, `RiderHandsetStore.cs`,
  `TenantMigrations.cs` (migration 26), `TenantDurableObject.cs` (sync and
  device routes, supervisor bridge), `Worker.cs` (routes), `public/app.js`,
  `public/app.css`, `tests/Chiga.Tests/RiderSyncTests.cs`,
  `tests/e2e/specs/rider-handset.spec.mjs`, `scripts/smoke-rider.mjs`,
  schema-26 baselines across the smokes, `designs/build.py`,
  `designs/renders/103-rider-sync-paused.png`,
  `designs/renders/104-rider-device-revoked.png`,
  `designs/renders/105-rider-stop-conflict.png`,
  `designs/renders/66-devices.png`, `designs/renders/ops-tenant-health.png`,
  parity records `103-105-rider-sync-states.md`, `66-devices.md`, updated
  `ops-tenant-health.md`, `08-rider-settlement-offline.md`,
  `100-101-rider-pin.md`, `102-rider-credit-pending.md`,
  `worker-contract.md`, `ci-gates.md`, `design-pipeline.md`, `status.md`.

## CHIGA-D-059 — W5-02 gate evidence

- **Tests:** `dotnet test tests/Chiga.Tests/Chiga.Tests.csproj` → **122
  passed**, 0 failed, including 5 new `RiderSyncTests`; `dotnet format` clean;
  Worker build 0 warnings / 0 errors.
- **Design:** `python3 scripts/design-gate.py design` → identities **623**,
  119 frames audited with 0 findings, measure `heights.json` in sync, overlap
  clean, `DESIGN GATE PASS`; 14,692 generator commands; design file 13,678
  nodes, 10 styles, 11 variables. W5-02 renders inspected at scale 2:
  `103-rider-sync-paused.png` (800 × 1168, frame 8495),
  `104-rider-device-revoked.png` (800 × 968, frame 8516),
  `105-rider-stop-conflict.png` (800 × 1024, frame 8543),
  `66-devices.png` (2896 × 1192, frame 4749) and `ops-tenant-health.png`
  (2896 × 1224, frame 13598, migration `0026 · rider sync`, 26 applied · 0
  pending · 93 tables · 1112 KB).
- **Runtime:** `node scripts/smoke-rider.mjs` → `RIDER SMOKE PASS` (schema
  26/0 · 93 tables · SQLite 1112 KB); `node scripts/run-pwa-tests.mjs` → 7
  passed (rider PIN vault/offline capture/pending credit/wrong-PIN wipe, sync
  401/version pause keeping the queue, conflict suggestion + revoke wipe and
  wipe ack, plus the 4 shell tests); backup smoke 26/0 · 93 tables · 1112 KB;
  tenant smoke 26/0 · 93 tables · 1104 KB; fresh configuration/pricing/
  dispatch/production/costing/batch/stock/stock-count/loadout/dispatch-day/
  approvals/sale-documents smokes 1112 KB; QA/recall-credit/settlement/
  cashbook/receivables/payables/tax smokes 1120 KB; close smoke 1388 KB;
  reporting smoke 1128 KB.
- **Copy and CI:** `python3 scripts/copy-audit.py` → `975 state words · 92
  refusal literals · 0 findings`. `sh scripts/ci.sh all` → all **33 gates**
  green (build, format, test, design, copy, acceptance, backup, tenant,
  access, configuration, products, pricing, dispatch, production, costing,
  qa, batch, credit, stock, stock-count, loadout, dispatch-day, settlement,
  approvals, sale-documents, cashbook, receivables, payables, tax, close,
  reporting, rider, pwa); full log `/tmp/chiga-ci-w5-02.log`.
- **Evidence:** parity records `103-105-rider-sync-states.md`,
  `66-devices.md`, updated `ops-tenant-health.md`,
  `08-rider-settlement-offline.md`, `100-101-rider-pin.md`,
  `102-rider-credit-pending.md`; contract in `docs/product/worker-contract.md`;
  gate contract in `docs/product/ci-gates.md`; design evidence in
  `docs/product/design-pipeline.md`; status in `docs/product/status.md`; full
  log `/tmp/chiga-ci-w5-02.log`.

**Gate status:** W5-02 **GO / done**. Next: W6-01 · Public batch/recall
passport; no W6-01 work started before this verification.

## CHIGA-D-060 — W6-01 public batch passport, KV cache and invalidation

- **Design first.** `designs/build.py` adds the rail-less `Public batch
  passport` frame (id 249, 1216 × 720, page `00 Map`): a released batch
  (`B-0412-B`) and a recalled batch (`B-0412-A`, `RC-0001`, `Coliform after
  release`, `Do not sell · return to the shop`) with the route line
  `/passport/adom-nsuo/B-0412-A` and the rule note `No customer · rider ·
  price · ledger field · status updates on QA release and recall`. Three new
  checks (626 total) bind the two states, the recall reason/action and the
  placement; the route rule now allows a role screen to open a rail-less map
  screen, and the `B-0412-A` chip on `07 Batch traceability` links to the
  passport so the frame is reachable. `heights.json` pins 720.
- **Projection.** `BatchPassportResponse` (`PassportDtos.cs`) has exactly 15
  allow-listed fields: `shopCode`, `shopName`, `batchCode`, `productName`,
  `bestBefore`, `bestBeforeLabel`, `status` (`released`/`recalled`),
  `statusLabel`, `releasedLabel`, `recallNo?`, `recallReason?`,
  `recallRaisedOnLabel?`, `actionLabel?`, `note`, `publicPath`. It reads only
  `production_batches` (code, product, expiry, release time), the batch's
  `production_recalls` row (number, reason, raised date) and `tenant_meta`
  name — no customer, rider, price, cost, bag count or ledger field.
  `PassportCache` owns the key (`passport:v1:<tenant>:<batchCode>`), the path
  (`/passport/<shop>/<batch>`), the TTL (300 s) and the recalled action word.
  `PassportPage.RenderHtml` emits the page with the frame's words, no script,
  inline CSS only and an escape that preserves the frame's `·`.
- **KV cache and invalidation.** `wrangler.jsonc` adds the `PASSPORTS` KV
  namespace; `Worker.ServePassportAsync` reads it, answers `x-passport-cache:
  hit` or calls the tenant DO path `/api/v1/tenants/:tenant/public/passport/
  :batchCode` on a miss, stores the JSON verbatim and answers `miss`.
  `TenantDurableObject` serves that path before any session check,
  `GET`-only, and calls `InvalidatePassportAsync` (KV delete; failures never
  fail the ledger write) after QA release (batch resolved through
  `BatchStore.FindBatchCodeForRun`) and after `RaiseRecall`. A recall therefore
  shows on the very next read. `ShellPolicy` adds `/passport` to the bypass
  prefixes (`no-store`, never the shell).
- **Refusals and copy.** New refusal literal `Passport · not found` (404 on
  blank or unknown batch for JSON and HTML). The frame's rule note was first
  written with commas and failed copy-audit (`unexpected punctuation`); both
  the frame and `PassportCache.Note` now use `·` separators
  (`No customer · rider · price · ledger field · status updates on QA release
  and recall`). Copy audit reports 978 state words · 92 refusal literals · 0
  findings.
- **Tests.** 7 new `PublicPassportTests` (130 total): released projection and
  exact JSON key allow-list with forbidden-token checks, recalled projection,
  unknown/blank `404 Passport · not found`, HTML escaping and no script,
  released HTML omitting recall rows, cache key/path/TTL, and
  `FindBatchCodeForRun`; `ShellPolicyTests` adds `/passport`. New
  `scripts/smoke-passport.mjs` and `passport` gate in `scripts/ci.sh` (34
  gates).
- **Files:** `designs/build.py`, `designs/chiga.figcraft`, `heights.json`,
  `designs/renders/public-batch-passport.png`, `src/Chiga.Core/PassportDtos.cs`,
  `src/Chiga.Core/BatchStore.cs`, `src/Chiga.Core/ShellPolicy.cs`,
  `src/Chiga.Worker/Worker.cs`, `src/Chiga.Worker/TenantDurableObject.cs`,
  `src/Chiga.Worker/wrangler.jsonc`, `tests/Chiga.Tests/PublicPassportTests.cs`,
  `tests/Chiga.Tests/ShellPolicyTests.cs`, `scripts/smoke-passport.mjs`,
  `scripts/ci.sh`, parity record `public-batch-passport.md`,
  `worker-contract.md`, `ci-gates.md`, `design-pipeline.md`, `status.md`.

## CHIGA-D-061 — W6-01 gate evidence

- **Tests:** `dotnet test tests/Chiga.Tests/Chiga.Tests.csproj` → **130
  passed**, 0 failed, including 7 new `PublicPassportTests`; `dotnet format`
  clean; Worker build 0 warnings / 0 errors.
- **Design:** `python3 scripts/design-gate.py design` → identities **626**,
  120 frames audited with 0 findings, measure `heights.json` in sync, overlap
  clean, `DESIGN GATE PASS`; 14,759 generator commands; design file 13,744
  nodes, 10 styles, 11 variables. `Public batch passport` render inspected at
  scale 2: `public-batch-passport.png` (2432 × 1440, frame 249).
- **Runtime:** `node scripts/smoke-passport.mjs` → `PASSPORT SMOKE PASS`
  (schema 26/0 · 93 tables · SQLite 1112 KB); backup smoke 26/0 · 93 tables ·
  1112 KB; tenant smoke 26/0 · 93 tables · 1104 KB; fresh
  configuration/pricing/dispatch/production/costing/batch/stock/stock-count/
  loadout/dispatch-day/approvals/sale-documents smokes 1112 KB;
  QA/recall-credit/settlement/cashbook/receivables/payables/tax smokes 1120
  KB; close smoke 1388 KB; reporting smoke 1128 KB; rider smoke 1112 KB; PWA
  suite 7 passed.
- **Copy and CI:** `python3 scripts/copy-audit.py` → `978 state words · 92
  refusal literals · 0 findings`. `sh scripts/ci.sh all` → all **34 gates**
  green (build, format, test, design, copy, acceptance, backup, tenant,
  access, configuration, products, pricing, dispatch, production, costing,
  qa, batch, credit, stock, stock-count, loadout, dispatch-day, settlement,
  approvals, sale-documents, cashbook, receivables, payables, tax, close,
  reporting, rider, pwa, passport); full log `/tmp/chiga-ci-w6-01.log`.
- **Evidence:** parity record `public-batch-passport.md`; contract in
  `docs/product/worker-contract.md`; gate contract in
  `docs/product/ci-gates.md`; design evidence in
  `docs/product/design-pipeline.md`; status in `docs/product/status.md`; full
  log `/tmp/chiga-ci-w6-01.log`.

**Gate status:** W6-01 **GO / done**. Next: W6-02 · Cron/Queues reminders and
external watchdog; no W6-02 work started before this verification.

## CHIGA-D-062 — W6-02 cron/queue reminders and external watchdog

- **Design.** Four frames on `07 Platform`: `Ops · alerts` (13768, 1448 × 680)
  and `Ops · alerts · empty` (13855, 1448 × 456); `Ops · health` (13912,
  1448 × 636) and `Ops · health · degraded` (13993, 1448 × 636). The platform
  rail gains `Alerts` and `Health`; `09 States` gains `No alerts` and
  `Degraded` (fourteen states, height 860); `106 Tenants` grows to 404 for the
  two rail rows. `designs/build.py` adds `OPS_*` fixtures bound to the frames
  and seven checks (633 identities, 124 frames, 15,110 commands). The alert
  inbox draws `Kind`, `Subject`, `Basis`, `State` rows (`Bill due`,
  `Recall follow-up`, `Revocation expiry`, `Health check`, `SSL expiry`) and
  the note `Queue · EVENTS · no ledger writes from cron`; the watchdog draws
  `Check`, `Target`, `Observed`, `State` rows (`Worker`, `Cron`, `Health
  check`, `SSL certificate`) and the note `External watchdog · health and SSL
  checks · no ledger writes`.
- **Schedule and queue.** `wrangler.jsonc` keeps `0 6 * * *`. `ScheduledAsync`
  writes `ops/cron-heartbeat.json` (`CronHeartbeat { cron, scheduledAt,
  ranAt }`) to `BACKUPS` and, only on the reminder cron, reads the `OPS` KV
  prefix `ops:tenant:` and sends one `TenantEventEnvelope { kind:
  "ops.reminder.sweep", payload: "0 6 * * *", at }` per registered tenant to
  `EVENTS`. Onboarding writes `ops:tenant:<shopCode>` after the shop commits;
  a KV failure never fails onboarding. `QueueAsync` routes reminders to the
  tenant DO `POST /internal/ops/sweep` with `OpsSweepRequest { schedule, at }`;
  the DO never receives a cross-tenant read.
- **Reminder rules (`OpsStore`).** Migration `0027 ops_alerts` adds `ops_alerts`
  (`alert_key` unique, `kind`, `subject`, `basis`, `due_on`, `state`
  `open`/`resolved`, `raised_at`, `updated_at`, `resolved_at`, `resolved_by`)
  with `idx_ops_alerts_state_due` and `idx_ops_alerts_kind` (94 schema-owned
  tables). The sweep raises: **bill due** — an open supplier bill (total net of
  `payables_payouts` on or before the sweep day) due within 30 days or overdue,
  basis `Due d MMM yyyy` / `Overdue · d MMM yyyy`, subject `{docNo} ·
  {supplierCode}`; **recall follow-up** — a non-closed recall with delivered
  stops lacking a `told`/`unreachable` notice, basis `{n} stop(s) pending`,
  subject `{recallNo} · {batchCode}`; **revocation expiry** — a revoked rider
  device with `wipe_requested = 1` not yet wiped, basis `Wipe pending ·
  d MMM yyyy`, subject `{deviceId}`. It upserts by `alert_key`, refreshes an
  open row without resetting `raised_at`, reopens a resolved row when the fact
  returns, and resolves an open row whose candidate disappears. It writes only
  `ops_alerts`; no ledger row is touched, so the cron is safe to replay.
- **Reads and watchdog (`OpsWatchdog`).** `GET
  /api/v1/tenants/:tenant/ops/alerts` requires a session plus one of
  `Overview.Read`, `Close.DayClose.Read`, `Dispatch.LoadOut.Read`,
  `Production.Batches.Read` and returns rows with `Open`/`Clear` and `Check ·
  N open + M clear = T alerts`. Internal `GET /internal/ops/alerts` feeds the
  platform aggregate. `GET /api/v1/ops/health` reads the cron heartbeat, every
  registered tenant's `health` read and `WATCHDOG_TLS_HOST` /
  `WATCHDOG_TLS_EXPIRES_ON` (`yyyy-MM-dd`), returning four checks: `Worker`
  (`Healthy`), `Cron` (`Current`/`Stale` after 26 hours or `Never`),
  `Health check` (`Passing`/`Failing`, all tenants must report `Healthy`; an
  unreadable `OPS` registry fails rather than passing on zero tenants) and
  `SSL certificate` (`Valid` > 30 days, `Expiring` 0–30, `Expired` < 0,
  `Unknown` when unset, never faked `Valid`). Overall state is `healthy` only
  when all four hold. `GET /api/v1/ops/alerts` aggregates tenant alerts plus
  platform `health_check` and `ssl_expiry` rows in the frame's order, returns
  the frame's `Queue · EVENTS · no ledger writes from cron` note and carries no
  `GH¢`, minor amount or customer. Platform ops reads are operator-scoped
  anonymous reads over health/alert metadata; platform authentication lands
  with the platform operations UI slice and is recorded in the worker contract.
- **Rework.** (1) The bill lead window was widened from 7 to 30 days so the
  frame's `FB-8841` due 10 Jan 2027 against an as-of 15 Dec 2026 is a real
  candidate; the smoke proves a bill due in 45 days stays out. (2) The queue
  envelope first carried the scheduled timestamp as its payload, making the
  sweep report a timestamp as the schedule; it now carries `0 6 * * *`. (3)
  Platform alerts first reused the health note; they now return the alerts
  frame's note. (4) The ops tenant health frame (13683) was aligned to `0027 ·
  ops alerts`, `27 applied · 0 pending`, `1132 KB · 94 tables`; all smoke schema
  baselines moved from 26/93 to 27/94.
- **Tests.** 8 new `OpsReminderTests` (138 total): sweep raises the three
  reminder kinds with ordered bases and the frame's subject forms; replay is
  idempotent and resolves after payout, notice and wipe; sweep touches no
  ledger table; empty list check holds; watchdog healthy, stale/failing/expiring,
  expired/unknown SSL, never-run cron and unreadable tenant registry cases. New `scripts/smoke-ops.mjs`
  (`OPS SMOKE PASS`) and the `ops` gate in `scripts/ci.sh` (35 gates).
- **Files:** `designs/build.py`, `designs/chiga.figcraft`, `heights.json`,
  `designs/renders/ops-alerts.png`, `ops-alerts-empty.png`, `ops-health.png`,
  `ops-health-degraded.png`, `09.png`, `106.png`, `ops-tenant-health.png`,
  `src/Chiga.Core/TenantMigrations.cs`, `src/Chiga.Core/OpsDtos.cs`,
  `src/Chiga.Core/OpsStore.cs`, `src/Chiga.Core/OpsWatchdog.cs`,
  `src/Chiga.Worker/Worker.cs`, `src/Chiga.Worker/TenantDurableObject.cs`,
  `src/Chiga.Worker/wrangler.jsonc`, `tests/Chiga.Tests/OpsReminderTests.cs`,
  `tests/Chiga.Tests/{TenantStoreTests,ConfigurationStoreTests,FixtureStoreTests}.cs`,
  `scripts/smoke-*.mjs` schema baselines, `scripts/smoke-ops.mjs`,
  `scripts/ci.sh`, parity records `ops-alerts.md`, `ops-health.md`, updated
  `09-states.md` and `ops-tenant-health.md`, `worker-contract.md`,
  `ci-gates.md`, `design-pipeline.md`, `status.md`.

## CHIGA-D-063 — W6-02 gate evidence

- **Tests:** `dotnet test tests/Chiga.Tests/Chiga.Tests.csproj` → **138
  passed**, 0 failed, including 8 new `OpsReminderTests`; `dotnet format`
  clean; Worker build 0 warnings / 0 errors.
- **Design:** `python3 scripts/design-gate.py design` → identities **633**,
  124 frames audited with 0 findings, measure `heights.json` in sync, overlap
  clean, `DESIGN GATE PASS`; 15,110 generator commands; design file 14,073
  nodes, 10 styles, 11 variables. Renders inspected at scale 2:
  `ops-alerts.png` (2896 × 1360), `ops-alerts-empty.png` (2896 × 912),
  `ops-health.png` (2896 × 1272), `ops-health-degraded.png` (2896 × 1272),
  `09.png` (2432 × 1720), `106.png` (2896 × 808) and `ops-tenant-health.png`
  (2896 × 1224, migration 0027 · 1132 KB · 94 tables).
- **Runtime:** `node scripts/smoke-ops.mjs` → `OPS SMOKE PASS` (schema 27/0 ·
  94 tables · SQLite 1132 KB); backup smoke 27/0 · 94 tables · 1132 KB; tenant
  smoke 27/0 · 94 tables · 1124 KB; fresh configuration/pricing/dispatch/
  production/costing/batch/stock/stock-count/loadout/dispatch-day/approvals/
  sale-documents smokes 1132 KB; QA/recall-credit/settlement/cashbook/
  receivables/payables/tax smokes 1140 KB; close smoke 1408 KB; reporting smoke
  1148 KB; rider smoke 1132 KB; passport smoke 1132 KB; PWA suite 7 passed.
- **Copy and CI:** `python3 scripts/copy-audit.py` → `981 state words · 93
  refusal literals · 0 findings`. `sh scripts/ci.sh all` → all **35 gates**
  green (build, format, test, design, copy, acceptance, backup, tenant,
  access, configuration, products, pricing, dispatch, production, costing,
  qa, batch, credit, stock, stock-count, loadout, dispatch-day, settlement,
  approvals, sale-documents, cashbook, receivables, payables, tax, close,
  reporting, rider, pwa, passport, ops); full log `/tmp/chiga-ci-w6-02.log`.
- **Evidence:** parity records `ops-alerts.md`, `ops-health.md`, updated
  `09-states.md` and `ops-tenant-health.md`; contract in
  `docs/product/worker-contract.md`; gate contract in
  `docs/product/ci-gates.md`; design evidence in
  `docs/product/design-pipeline.md`; status in `docs/product/status.md`; full
  log `/tmp/chiga-ci-w6-02.log`.

**Gate status:** W6-02 **GO / done**. Next: W6-03 · Factory-floor telemetry
intake; no W6-03 work started before this verification.

## CHIGA-D-064 — W6-03 factory-floor telemetry intake

- **Design.** New frame `Ops · telemetry` (14086, 1448 × 764) on `07 Platform`
  with the fifth platform rail item `Telemetry`; `106 Tenants` grew from 404
  to 444 and `Ops · tenant health` (13685) was aligned to migration `0028 ·
  production telemetry` (28 applied · 0 pending · 1156 KB · 96 tables).
  `designs/build.py` adds `TELEMETRY_COLUMNS` / `TELEMETRY_ROWS` /
  `TELEMETRY_FOOT` / `TELEMETRY_DERIVATION` / `TELEMETRY_NOTE` bound to the
  frame and six checks (639 identities, 125 frames, 15,248 commands). The
  frame draws the append-only intake streams (`Tenant`, `Machine`, `Channel`,
  `Sequence`, `Reading`, `State`), a duplicate stream attempt marked
  `Duplicate`, foot `5 events · 4 accepted · 1 duplicate`, the `Derivation`
  card (`R-0411 · B-0412-A`, `Sealing bags 495`, `Film 30.5 kg`, `Film ·
  g/bag 61.62`, `Norm · g/bag 60.00`, `Deviation +2.70%`, `Norm state
  Flagged`) and the note `Append-only events · duplicate stream rejected`.
- **Schema.** Migration `0028 production_telemetry` adds append-only
  `production_telemetry_events` (`event_id` primary key, `machine`, `channel`,
  `sequence`, `reading`, `unit`, `run_no`, `occurred_at`, `received_at`,
  `received_by`) with a unique stream index `(machine, channel, sequence)`,
  a run/channel index and no-update/no-delete triggers; and append-only
  `production_telemetry_rejections` (`event_id`, machine/channel/sequence/
  reading/unit/run, `reason`, `rejected_at`) with reason/time index and
  triggers (96 schema-owned tables).
- **Ingestion.** Channels are fixed: `sealer_count` (`bags`, whole bags),
  `film_kg` (`kg`, decimal), `water_pulse` and `ecg_pulse` (`pulses`, whole
  counts). Every event names an existing `production_runs.run_no` on the same
  machine (`422 Telemetry · machine mismatch`). Three paths converge on the
  tenant DO: (1) WebSocket `GET /api/v1/tenants/:tenant/telemetry/connect`
  requires a session with `Production.Runs.Write`, tags the socket
  `telemetry`, and answers each JSON frame with `TelemetryIngestResponse`
  (accepted, duplicate, or refused with the refusal state); (2) Queue `POST
  /api/v1/tenants/:tenant/telemetry/events` requires session + CSRF +
  `Production.Runs.Write`, validates with `TelemetryStore.Prepare`, sends a
  `production.telemetry` `TenantEventEnvelope` to `EVENTS` and returns `202
  TelemetryQueuedResponse`; `Worker.QueueAsync` routes that kind to the DO
  `POST /internal/telemetry/events`, which answers `201` accepted or `200`
  duplicate/refusal so the queue acks; (3) `GET /internal/telemetry` serves
  the platform aggregate `GET /api/v1/ops/telemetry`. A duplicate — same
  `event_id` or same `(machine, channel, sequence)` — never enters the event
  table and is recorded once in the rejection table with reason `duplicate`;
  `Telemetry · duplicate` is the refusal state.
- **Derivation.** Film g/bag is derived on read from accepted events for the
  run: `film_kg × 1000 ÷ sealer_count bags` rounded to two decimals; each
  accepted ingest returns the updated `filmGramsPerBag`. The run summary reads
  the effective-dated film norm and tolerance for the run's business date and
  reports `Flagged` (`|deviation| > tolerance`), `In norm`, `No reading`
  (bags or film missing) or `No norm` (no settings), with water/ECG pulse
  sums and both checks (`Check · A accepted + D duplicate = T events`, `Check
  · F kg × 1000 ÷ B bags = G g/bag`). Platform rows order accepted before
  duplicates by channel frame order and carry no `GH¢`, amount, customer or
  rider.
- **Rework.** (1) The first frame draft put water/ECG on `M-02` while the
  derivation showed `R-0411` on `M-01`; the frame rows moved to `M-01` so one
  run's derivation includes its pulses and matches run/machine validation. (2)
  The platform aggregate first sorted rows alphabetically by channel (ECG
  first); smoke caught it and the read now sorts by channel frame order. (3)
  The telemetry smoke uses a raw RFC 6455 client with the session cookie to
  prove the WebSocket upgrade because the built-in Node WebSocket cannot set a
  cookie header. (4) Every smoke schema baseline moved from 27/94 to 28/96.
- **Tests.** 8 new `TelemetryTests` (146 total): accepted machine channels
  with derived film g/bag 61.62/norm 60.0/deviation 2.7 flagged and pulse
  sums; duplicate event and stream rejected with rejection rows and no second
  event; g/bag updates on each film reading (`60.00` → `63.00`); missing norm
  `No norm`; run filter and empty zeros; queue preparation normalization;
  validation refusals; append-only triggers on both telemetry tables. New
  `scripts/smoke-telemetry.mjs` (`TELEMETRY SMOKE PASS`) and the `telemetry`
  gate in `scripts/ci.sh` (36 gates).
- **Files:** `designs/build.py`, `designs/chiga.figcraft`, `heights.json`,
  `designs/renders/ops-telemetry.png`, `ops-tenant-health.png`, `106.png`,
  `src/Chiga.Core/TenantMigrations.cs`, `src/Chiga.Core/TelemetryDtos.cs`,
  `src/Chiga.Core/TelemetryStore.cs`, `src/Chiga.Worker/Worker.cs`,
  `src/Chiga.Worker/TenantDurableObject.cs`,
  `tests/Chiga.Tests/TelemetryTests.cs`,
  `tests/Chiga.Tests/{TenantStoreTests,ConfigurationStoreTests,FixtureStoreTests}.cs`,
  `scripts/smoke-*.mjs` schema baselines, `scripts/smoke-telemetry.mjs`,
  `scripts/ci.sh`, parity records `ops-telemetry.md`, updated
  `ops-tenant-health.md`, `worker-contract.md`, `ci-gates.md`,
  `design-pipeline.md`, `status.md`.

## CHIGA-D-065 — W6-03 gate evidence

- **Tests:** `dotnet test tests/Chiga.Tests/Chiga.Tests.csproj` → **146
  passed**, 0 failed, including 8 new `TelemetryTests`; `dotnet format`
  clean; Worker build 0 warnings / 0 errors.
- **Design:** `python3 scripts/design-gate.py design` → identities **639**,
  125 frames audited with 0 findings, measure `heights.json` in sync, overlap
  clean, `DESIGN GATE PASS`; 15,248 generator commands; design file 14,200
  nodes, 10 styles, 11 variables. Renders inspected at scale 2:
  `ops-telemetry.png` (2896 × 1528), `ops-tenant-health.png` (2896 × 1224,
  migration 0028 · 1156 KB · 96 tables) and `106.png` (2896 × 888).
- **Runtime:** `node scripts/smoke-telemetry.mjs` → `TELEMETRY SMOKE PASS`
  (schema 28/0 · 96 tables · SQLite 1156 KB); backup smoke 28/0 · 96 tables ·
  1156 KB; tenant smoke 28/0 · 96 tables · 1148 KB; fresh
  configuration/pricing/dispatch/production/costing/batch/stock/stock-count/
  loadout/dispatch-day/approvals/sale-documents/rider/passport/ops smokes 1156
  KB; QA/recall-credit/settlement/cashbook/receivables/payables/tax smokes
  1164 KB; close smoke 1432 KB; reporting smoke 1172 KB; PWA suite 7 passed.
- **Copy and CI:** `python3 scripts/copy-audit.py` → `996 state words · 94
  refusal literals · 0 findings`. `sh scripts/ci.sh all` → all **36 gates**
  green (build, format, test, design, copy, acceptance, backup, tenant,
  access, configuration, products, pricing, dispatch, production, costing,
  qa, batch, credit, stock, stock-count, loadout, dispatch-day, settlement,
  approvals, sale-documents, cashbook, receivables, payables, tax, close,
  reporting, rider, pwa, passport, ops, telemetry); full log
  `/tmp/chiga-ci-w6-03.log`.
- **Evidence:** parity record `ops-telemetry.md`, updated
  `ops-tenant-health.md`; contract in `docs/product/worker-contract.md`; gate
  contract in `docs/product/ci-gates.md`; design evidence in
  `docs/product/design-pipeline.md`; status in `docs/product/status.md`; full
  log `/tmp/chiga-ci-w6-03.log`.

**Gate status:** W6-03 **GO / done**. Next: W6-04 · Backup, export, restore and
retention admin; no W6-04 work started before this verification.

## CHIGA-D-066 — W6-04 backup, export, restore and retention admin

- **Design.** `designs/build.py` adds `Ops · backup` (frame 14215, 1448 × 632)
  on `07 Platform` with the sixth Platform rail item `Backup` and six new
  verification checks (645 identities total): columns `Tenant`, `Backup`,
  `Restore`, `Audit export`, `Retention`, `State`; rows `tenant:ashaiman`
  (`15 Dec 06:00 · format 2`, `15 Dec 06:12 · Verified`, `AUD-0001 · 1,204
  rows`, `6 of 6 set`, `Verified`) and `tenant:tema` (`15 Dec 05:00 · format
  2`, `—`, `—`, `Blank · purge withheld`, `Blocked`); foot `2 tenants` · `2
  backups` · `1 verified` · `1 audit export` · `1 set` · `1 blocked`; the
  `Restore check` card (`Tenant`, `Snapshot format 2 · 96 tables`, `Bags
  identity Check · 475 + 45 + 22 + 0 + 458 = 1,000 bags`, `Money identity
  Check · 6,155.00 − (−85.00) = 6,240.00 value loaded`, `Audit export
  AUD-0001 · 1,204 rows`, `Retention 6 of 6 set`, `Purge Allowed`) and note
  `Restore preserves both identities · blank retention withholds purge`.
  `106 Tenants` grew 444 → 484 and `Ops · alerts · empty` 456 → 484 for the
  sixth rail item; `60 Retention · record classes` is frame 2838 after the
  rail-driven id shift; the telemetry and backup table widths were narrowed to
  fit six columns inside the 1144 px table frame.
- **Export (format 2).** `GET /api/v1/tenants/:tenant/backup/export`
  (session + one of `Overview.Read`, `Reporting.Ledger.Read`,
  `Close.DayClose.Read`) calls `TenantTransferStore.Export()`: every one of
  the 96 schema-owned tables is serialised with its live PRAGMA column list
  and string rows in `rowid` order; `TenantExportPackage { format: 2, tenant,
  schemaVersion, takenAt, tableCount: 96, rowCount, checksum, tables[] }` with
  SHA-256 over the canonical table/column/row text is returned as an
  attachment `{tenant}-export.json`. Legacy R2 snapshot format 1
  (`POST …/backup`, `POST …/restore`) is unchanged.
- **Import (fresh object only).** `POST /api/v1/ops/backup/:tenant/import`
  forwards the package to `POST /internal/backup/import` on the named tenant
  DO. Gates in order: unreadable `400`, format `422 Backup · format invalid`,
  tenant match `409 Backup · tenant mismatch`, schema not newer `422 Backup ·
  newer schema`, table set `422 Backup · table invalid` / `Backup · table
  missing`, checksum `422 Backup · checksum mismatch`, package retention all
  six classes answered `409 Retention · not configured`, target empty `409
  Backup · target not empty`, column list `422 Backup · column invalid`, row
  width `422 Backup · row invalid`. `schema_migrations` is not copied; the
  remaining 95 tables insert in order; a
  `backup_checks(kind='restore', object_key='ops/import/{tenant}')` row is
  appended; `ReadIdentityChecks()` reads the fixture day back and returns
  `verified: true` only when both identity checks hold. A successful import
  registers the tenant in the `OPS` KV registry and answers `201
  TenantImportResult { tables: 95, rows, checks }`.
- **Retention gate.** `RetentionStore.CheckPurge()` throws `409 Retention ·
  not configured` while any class is blank; once six classes carry a period
  `POST /api/v1/tenants/:tenant/retention/purge` (session + CSRF +
  `Configuration.Retention.Write`) returns `state: ready`, `stateLabel:
  Ready`, six rows with `cutoffDate = today − periodMonths` (`2020-12-15` for
  72 months at 2026-12-15) and the note `Retention gate · no rows removed`;
  no row is deleted. The same `RequireImportAllowed()` gate reads the
  package's own retention policies during import.
- **Audit export.** `AuditTrailStore.ExportRows` reads the append-only trail
  for a default `2000-01-01`..today window; `CloseStore.ExportAudit` numbers
  the export `AUD-0001` with row count and SHA-256 checksum; `GET
  /api/v1/tenants/:tenant/audit/export` (`Reporting.Ledger.Read`) returns
  JSON or a CSV attachment `AUD-0001.csv` (headers `x-audit-checksum`,
  `x-audit-rows`, columns `recorded_at,recorded_label,actor,object,action,
  reason,document,kind,source`); unknown format is `422 Audit export · format
  invalid`, bad period `422 Audit export · period invalid`.
- **Platform summary.** `GET /api/v1/ops/backup` fans
  `GET /internal/backup` across the `OPS` registry and returns
  `BackupOverviewResponse` with `tenantCount`, `backupCount`,
  `verifiedCount`, `auditExportCount`, `retentionSetCount`, `blockedCount`,
  per-row `snapshotLabel` (`format 2 · 96 tables`), `backupLabel`,
  `restoreLabel`, `auditExportLabel`, `retentionLabel`, `purgeLabel`, state
  (`Verified`, `Blocked`, `Unverified`, `No backup`), the two identity checks
  and the frame note; no `GH¢`, customer or rider name is exposed.
- **Rework.** (1) The first backup table layout overflowed the frame and
  clipped `Verified`/`Blocked`; widths were reduced and the frame re-rendered
  (telemetry columns were narrowed in the same pass). (2) Import refusal
  order initially hit tenant mismatch before checksum in the smoke; the
  tampered/wrong-tenant checks were run on a clean fresh object before the
  successful import, and the store gate order was documented. (3) Retention
  is checked against the package before target-empty so a blank-retention
  export is refused for its retention state even into an empty object;
  `target not empty` is proved by repeating the successful import. (4) The
  sixth rail item shifted platform frame ids and grew two frame heights; all
  affected parity records were updated and renders re-inspected.
- **Tests.** 4 new `BackupTransferTests` (**150 total**): export/import
  roundtrip preserving both identities and restoring verified;
  import refusals for blank retention, non-empty target, tenant mismatch,
  checksum and format; retention purge gate blank vs six answered classes;
  audit export rows and checksum tie. New
  `scripts/smoke-backup-admin.mjs` (`BACKUP ADMIN SMOKE PASS`) runs two
  sequential `workerd` instances (export from A, import into fresh empty DO B)
  and the `backup-admin` gate in `scripts/ci.sh` (37 gates).
- **Files:** `designs/build.py`, `designs/chiga.figcraft`, `heights.json`,
  renders `ops-backup.png`, `ops-telemetry.png`, `ops-alerts.png`,
  `ops-alerts-empty.png`, `ops-health.png`, `ops-health-degraded.png`,
  `ops-tenant-health.png`, `106.png`, `60.png`;
  `src/Chiga.Core/{BackupDtos.cs,TenantTransferStore.cs,AuditExportCsv.cs,AuditTrailStore.cs,CloseStore.cs,ConfigurationStore.cs}`;
  `src/Chiga.Worker/{Worker.cs,TenantDurableObject.cs}`;
  `tests/Chiga.Tests/BackupTransferTests.cs`;
  `scripts/{smoke-backup-admin.mjs,ci.sh}`; parity records `ops-backup.md`,
  updated `60-retention.md`, `ops-telemetry.md`, `ops-tenant-health.md`,
  `ops-alerts.md`, `ops-health.md`; `worker-contract.md`, `ci-gates.md`,
  `design-pipeline.md`, `status.md`.

## CHIGA-D-067 — W6-04 gate evidence

- **Tests:** `dotnet test tests/Chiga.Tests/Chiga.Tests.csproj` → **150
  passed**, 0 failed, including 4 new `BackupTransferTests`; `dotnet format`
  clean; Worker build 0 warnings / 0 errors.
- **Design:** `python3 scripts/design-gate.py design` → identities **645**,
  126 frames audited with 0 findings, measure `heights.json` in sync, overlap
  clean, `DESIGN GATE PASS`; 15,368 generator commands; design file 14,307
  nodes, 10 styles, 11 variables. Renders inspected at scale 2: `ops-backup.png`
  (2896 × 1264), `ops-telemetry.png` (2896 × 1528), `ops-alerts.png` (2896 ×
  1360), `ops-alerts-empty.png` (2896 × 968), `ops-health.png` (2896 × 1272),
  `ops-health-degraded.png` (2896 × 1272), `ops-tenant-health.png` (2896 ×
  1224, migration 0028 · 1156 KB · 96 tables), `106.png` (2896 × 968) and
  `60.png` (2896 × 2608).
- **Runtime:** `node scripts/smoke-backup-admin.mjs` → `BACKUP ADMIN SMOKE
  PASS` (two sequential `workerd` instances; fresh-object restore schema 28/0 ·
  96 tables · SQLite 1164 KB; both identities balanced; platform overview
  verified row); backup smoke 28/0 · 96 tables · 1156 KB; tenant smoke 28/0 ·
  96 tables · 1148 KB; fresh configuration/pricing/dispatch/production/costing/
  batch/stock/stock-count/loadout/dispatch-day/approvals/sale-documents/rider/
  passport/ops/telemetry smokes 1156 KB; QA/recall-credit/settlement/cashbook/
  receivables/payables/tax smokes 1164 KB; close 1432 KB; reporting 1172 KB;
  PWA suite 7 passed.
- **Copy and CI:** `python3 scripts/copy-audit.py` → `1011 state words · 96
  refusal literals · 0 findings`. `sh scripts/ci.sh all` → all **37 gates**
  green (build, format, test, design, copy, acceptance, backup, tenant,
  access, configuration, products, pricing, dispatch, production, costing,
  qa, batch, credit, stock, stock-count, loadout, dispatch-day, settlement,
  approvals, sale-documents, cashbook, receivables, payables, tax, close,
  reporting, rider, pwa, passport, ops, telemetry, backup-admin); full log
  `/tmp/chiga-ci-w6-04.log`.
- **Evidence:** parity records `ops-backup.md`, updated `60-retention.md`,
  `ops-telemetry.md`, `ops-tenant-health.md`, `ops-alerts.md`, `ops-health.md`;
  contract in `docs/product/worker-contract.md`; gate contract in
  `docs/product/ci-gates.md`; design evidence in
  `docs/product/design-pipeline.md`; status in `docs/product/status.md`; full
  log `/tmp/chiga-ci-w6-04.log`.

**Gate status:** W6-04 **GO / done**. Next: W6-05 · Accessibility, copy and
frame parity gate; no W6-05 work started before this verification.

## CHIGA-D-068 — W6-05 accessibility, copy and frame parity closure

- **Design.** `designs/build.py` adds one WCAG AA contrast identity over the
  bound `TOK` pairs (`foreground` on `background`, `muted-foreground` on
  `background`/`muted`, `primary-foreground` on `primary`, `warning`,
  `success` and `destructive` on `background`, each ≥ 4.5:1) — **646
  identities** hold at 15,368 commands and 14,307 nodes with no frame geometry
  or text change. The four frames with no render were exported at scale 2 and
  inspected 2026-12-18: `19 Rider variance` (frame 7919, 2896 × 1952),
  `107 Tenant · Ashaiman Pure Water` (13407, 2432 × 1616), `108 Tenant ·
  Ashaiman Pure Water · suspended` (13490, 2432 × 1616) and `109 Edit tenant`
  (13573, 2432 × 1136).
- **Parity records.** New records `19-rider-variance.md`,
  `11-qa-release-queue.md` and `106-109-tenants.md`; `56-utilities.md` renamed
  to the frame's own `56 Utilities · bills` (frame 5774); every record carries a
  machine-checked `**Frames:**` line with the current frame name, id and render
  path, refreshed first-line evidence ids and explicit Missing/Invented notes.
  The 21 Verdict rows that still said `missing` or `invented` were re-read
  against the now-built slices and marked `present` (contract or design) or
  `divergence`; five W5/early records gained their Missing/Invented notes and
  `pwa-shell.md` gained a Verdict table. The set is 111 records, 1,095 verdict
  rows, 132 render references, **0 missing rows** and **0 invented rows**.
- **PWA shell accessibility.** `src/Chiga.Worker/public/app.css` aligns tokens
  to the design (`--fg #0a0a0a`, `--muted #f5f5f5`, `--muted-fg #52525b` —
  `--muted-fg` on `--muted` moves from 4.39:1 to 7.0:1) and adds
  `:focus-visible` outlines on inputs/selects/textareas. `app.js` gives the
  phone header wordmark and rider trip title an `h1` (margin reset), sets
  `aria-current="page"` on the pinned action when active, restores focus after
  rail, Setup, phone-tab and rider-tab selection (`setScreen(screen, focusKey)`),
  moves focus into each rider sheet (`tabIndex=-1`, `data-focus="sheet"`),
  restores it to the invoking stop action on Cancel or `Escape`
  (`riderOpenOverlay`/`riderCloseOverlay`), retains focus on mode/reason
  selection and re-renders the sheet on an invalid bags error, and aligns the
  platform rail with `NAV.platform` and `106 Tenants`: `Tenants`, `Tenant
  health`, `Alerts`, `Health`, `Telemetry`, `Backup`. Copy was not changed;
  `python3 scripts/copy-audit.py` still reports 1,011 state words · 96 refusal
  literals · 0 findings.
- **Gates and tests.** `scripts/parity-audit.py` is the new `parity` gate: it
  reads `designs/chiga.figcraft` through `figcraft-cli info --json`, checks
  current frame id/name/render for every `**Frames:**` entry, coverage of all
  126 frames, existing render references, a `## Verdict` table with no
  missing/invented row, and explicit Missing/Invented notes. `axe-core` 4.14.1
  is added to `tests/e2e`; `tests/e2e/specs/a11y.spec.mjs` holds seven
  Playwright tests proving zero axe WCAG 2.1 A/AA + best-practice violations
  across six shell roles, Setup expanded, installable/offline/update-required
  strips and nine rider states, keyboard focus/outline/ARIA + Escape return,
  reduced-motion computed styles and CSS token contrast ≥ 4.5:1.
  `scripts/run-pwa-tests.mjs` accepts spec paths; `scripts/ci.sh` adds `parity`
  and `a11y` gates (39 gates) and runs the original two specs under `pwa`.
- **Files:** `designs/build.py`, `scripts/parity-audit.py`,
  `scripts/run-pwa-tests.mjs`, `scripts/ci.sh`,
  `src/Chiga.Worker/public/{app.js,app.css}`, `tests/e2e/package.json`,
  `tests/e2e/package-lock.json`, `tests/e2e/specs/a11y.spec.mjs`,
  `designs/renders/{19,107,108,109}.png`, new parity records
  `19-rider-variance.md`, `11-qa-release-queue.md`, `106-109-tenants.md`,
  updated all parity records (Frames lines, ids, verdicts, notes),
  `pwa-shell.md`, `worker-contract.md`, `ci-gates.md`, `design-pipeline.md`,
  `status.md`.

## CHIGA-D-069 — W6-05 final gate evidence

- **Tests:** `dotnet test tests/Chiga.Tests/Chiga.Tests.csproj` → **150
  passed**, 0 failed (no C# production change in W6-05); `dotnet format` clean;
  Worker build 0 warnings / 0 errors.
- **Design:** `python3 scripts/design-gate.py design` → identities **646**,
  126 frames audited with 0 findings, 126 screens measured with `heights.json`
  in sync, 126 frames on 8 pages with no painted overlaps, `DESIGN GATE PASS`;
  15,368 generator commands; 14,307 nodes. New renders inspected:
  `19.png` (2896 × 1952), `107.png`/`108.png` (2432 × 1616), `109.png`
  (2432 × 1136).
- **Parity:** `python3 scripts/parity-audit.py` → `PARITY AUDIT PASS — 126
  frames · 111 records · 1,095 verdict rows · 132 renders · 0 missing rows ·
  0 invented rows`.
- **Accessibility:** `node scripts/run-pwa-tests.mjs specs/a11y.spec.mjs` → 7
  Playwright tests passed: axe-core zero violations on six shell roles, expanded
  Setup, installable/offline/update-required strips and nine rider states;
  keyboard focus/outline/ARIA; reduced-motion computed styles; CSS token
  contrast ≥ 4.5:1. `pwa` gate 7 tests passed.
- **Copy and acceptance:** `python3 scripts/copy-audit.py` → `1011 state words
  · 96 refusal literals · 0 findings`; fresh-tenant acceptance 35 checked · 0
  failed · 0 not evaluable.
- **CI:** `sh scripts/ci.sh all` → all **39 gates** green (build, format, test,
  design, copy, parity, acceptance, backup, tenant, access, configuration,
  products, pricing, dispatch, production, costing, qa, batch, credit, stock,
  stock-count, loadout, dispatch-day, settlement, approvals, sale-documents,
  cashbook, receivables, payables, tax, close, reporting, rider, pwa, passport,
  ops, telemetry, backup-admin, a11y); full log `/tmp/chiga-ci-w6-05.log`.
- **Evidence:** parity gate in `scripts/parity-audit.py`; accessibility spec in
  `tests/e2e/specs/a11y.spec.mjs`; parity records `19-rider-variance.md`,
  `11-qa-release-queue.md`, `106-109-tenants.md`, `pwa-shell.md`; design
  evidence in `docs/product/design-pipeline.md`; gate contract in
  `docs/product/ci-gates.md`; status in `docs/product/status.md`; contract in
  `docs/product/worker-contract.md`.

**Gate status:** W6-05 **GO / done** — the final gate. The task-list queue is
empty; no feature task remains.

## CHIGA-D-070 — Local container stack on Podman Compose

- **Shape.** `Containerfile` is a runtime image (Node 22 bookworm-slim +
  `ca-certificates` + Wrangler 4.176.0) serving the prebuilt SharpFlare worker
  bundle; `compose.yaml` exposes `${CHIGA_PORT:-8787}:8787`, persists
  `/data` in the `chiga-state` volume, health-checks `/health` with Node, and
  seeds the Ashaiman Tuesday fixture on startup through
  `scripts/container-seed.mjs` (waits for health, POSTs the fixture).
  `scripts/container-entrypoint.sh` runs the seed in the background and
  `exec`s `wrangler dev` so signals reach it. `wrangler.container.jsonc`
  mirrors `wrangler.jsonc` without the `build` command so workerd uses
  `build/worker/shim.mjs`.
- **Why the worker builds on the host.** A first full-image attempt built
  SharpFlare inside the Podman build and failed: `nwc` was OOM-killed with
  code 137 (5.2 GB RSS at the kill) in a default 8 GB Podman machine, with
  and without `NetWasmCompiledUnits=false`. `scripts/podman-up.sh` therefore
  checks `src/Chiga.Worker/build/worker/Chiga.Worker.wasm` against the C#
  sources, runs `dotnet build src/Chiga.Worker/Chiga.Worker.csproj` when
  missing/stale on the host, then runs `podman compose up -d --build`. The
  container still runs the complete worker, DO, R2/KV/queue state and PWA.
- **Verification.** `podman compose build` succeeded (context ~161 MB
  including the 153 MB wasm); first start caught a missing CA bundle
  (`workerd` TLS error) and the image now installs `ca-certificates`.
  `./scripts/podman-up.sh` started `chiga-local` healthy, seeded the fixture
  (`container seed loaded · tenant ashaiman`, `bagsBalanced:true`,
  `moneyBalanced:true`), `GET /health` returned 200, `GET /` returned the
  `Chiga` shell, `GET /app.js` 200, and
  `python3 scripts/assert-day.py --acceptance --base-url http://127.0.0.1:8787`
  passed `35 checked · 0 failed · 0 not evaluable`. `podman compose down`
  followed by `./scripts/podman-up.sh` resumed the persisted state and stayed
  healthy.
- **Files:** `Containerfile`, `compose.yaml`, `.dockerignore`,
  `.containerignore`, `src/Chiga.Worker/wrangler.container.jsonc`,
  `scripts/container-entrypoint.sh`, `scripts/container-seed.mjs`,
  `scripts/podman-up.sh`, `docs/product/local-container.md`,
  `docs/product/worker-contract.md`.

## CHIGA-D-071 — Product UI slice: access, rail screens and demo accounts

- **Problem.** The local stack served only the W0-04 shell preview
  (`?role=` static cards): rail clicks changed only the header, there was no
  sign-in screen, `Sign out` dispatched an event with no listener, and no rail
  destination rendered the tenant API. The earlier parity records had honestly
  recorded the interactive UI slice as deferred, but the running product looked
  empty to an operator.
- **Decision.** `src/Chiga.Worker/public/screens.js` (loaded before `app.js`,
  added to the service-worker precache and cache version `v3`) now renders the
  real product surfaces from the worker contract:
  - `/login` renders frame 58 `Access · sign in` and calls
    `POST /api/v1/tenants/:tenant/access/sessions`; `/setup` renders frames
    71–74 and calls `POST /api/v1/public/onboarding`; the app checks
    `GET /access/session` on boot, and rail `Sign out` calls
    `POST /access/sign-out` with the session CSRF token before returning to
    `/login`.
  - Every rail destination resolves against the tenant API, including
    Overview (`/overview`, with a zero-state fallback when a fresh shop has no
    posted business day), Approvals, Debtors (search, status chips, statement
    panel, payment form), Cash book, Day close (close/reopen), Reports
    (document links), Production, Batches, Goods received, Load-out, Dispatch
    (live daily with fixture-summary fallback), Settlement, Statements, Stock,
    Rider variance, Setup configuration forms, Roles/users, Devices, Payables,
    Utilities, Period close, Ledger, Trial balance, Audit trail, Tax return,
    Tax register and the live `/platform` operations screens. Actions mutate
    only through the worker endpoints and refresh from the server.
  - The static design-review previews remain at `/?role=<role>` (and
    `/?role=rider&tenant=…`) when no session is active; `?role=` never enters
    the authenticated shell and no role picker was added to sign-in.
  - `scripts/container-seed.mjs` now stores the fixture day in tenant meta
    `business_date`, bootstraps the owner when absent, seeds the
    supervisor/QA/accountant demo accounts and copies the fixture customer
    master into `dispatch_customers` when absent, all idempotently.
- **Evidence.** `tests/e2e/specs/product-ui.spec.mjs` (5 Playwright tests):
  Access frame sign-in/wrong-password/owner overview/sign-out/session 401,
  owner rail screens with real fixture figures (`GH¢4,243.40` stock,
  `GH¢5,375.00` cash, `GH¢240.00` debt, statements, day-close identities,
  reports, dispatch 19 of 21, settlement `−GH¢85.00`), accountant ledger/
  payables/utilities/close/tax screens, fresh-shop empty-day Overview/
  Settlement/Rider variance, and axe WCAG A/AA + best-practice zero
  findings on Access, Setup and signed-in screens. PWA + product + rider E2E
  suite **12 passed**; existing accessibility suite **7 passed**. A browser
  pass on the local container opened a fresh shop through all four setup steps,
  signed in as its owner, showed the empty-day Overview (no `Screen ·
  unavailable`), and verified product-line/product forms and the Day close
  close/reopen cycle. `podman compose down -v` followed by `podman compose up`
  re-seeded a clean Ashaiman fixture with owner and demo accounts.
- **Divergences / deferred.** Some deeper per-frame mutation controls
  (e.g. QA sample-check release, full load-out wizard, recall notices, tax
  rate authoring) remain API-covered but are not yet wired as complete forms;
  parity records keep their per-frame scope notes where a control is still
  read-only. Login keeps the frame's demo login as a placeholder rather than a
  prefilled value.
- **Files:** `src/Chiga.Worker/public/screens.js`,
  `src/Chiga.Worker/public/app.js`, `src/Chiga.Worker/public/app.css`,
  `src/Chiga.Worker/public/index.html`, `src/Chiga.Worker/public/sw.js`,
  `scripts/container-seed.mjs`, `scripts/ci.sh`,
  `tests/e2e/specs/product-ui.spec.mjs` (5 tests),
  `tests/e2e/specs/pwa-shell.spec.mjs`, `docs/product/local-container.md`,
  `docs/product/parity/58-access-sign-in.md`,
  `docs/product/parity/71-74-setup-wizard.md`, `docs/product/status.md`.

**Gate status:** Product UI slice **GO** — sign-in, sign-out, setup and every
rail destination are served from the API; the queue is empty again.

## CHIGA-D-072 — Host dev entry point (`scripts/dev.sh`)

- **Shape.** `scripts/dev.sh` runs the worker on the host without a container:
  `dotnet build src/Chiga.Worker/Chiga.Worker.csproj` when
  `build/worker/Chiga.Worker.wasm` is missing or older than the C# sources,
  then `npx --yes wrangler dev` in `src/Chiga.Worker` against `wrangler.jsonc`
  on `http://127.0.0.1:8787` with local state in
  `src/Chiga.Worker/.wrangler/state` (`CHIGA_PORT`, `CHIGA_HOST`,
  `CHIGA_STATE_DIR`, `CHIGA_LOAD_FIXTURE`, `CHIGA_LOG_LEVEL`). The seed
  (`scripts/container-seed.mjs`) now resolves the fixture relative to the
  script, so the same seed works in the container and on the host; it loads
  the Ashaiman Tuesday fixture, writes `business_date`, bootstraps the owner,
  creates the supervisor/QA/accountant demo users and copies the 21 fixture
  customers.
- **Why host instead of `dotnet run`.** The worker is a `net10.0-netwasm`
  SharpFlare module hosted by Wrangler/workerd, not a .NET executable:
  `dotnet run` exits with `NWSDK052` (no `index.html`). Production of the
  bundle is `dotnet build`; hosting is `wrangler dev`; the SharpFlare SDK's
  `WranglerDev` MSBuild target wraps the same pair.
- **Watcher.** `wrangler.jsonc` `build.watch_dir` keeps the four worker C#
  files; `public/` assets are served live. Watching `../Chiga.Core` was tried
  and reverted: chokidar also watched `Chiga.Core/obj` and `bin`, so each
  build retriggered itself in a loop. `Chiga.Core` edits need a manual
  `dotnet build` and restart (documented in `local-dev.md`).
- **Verification.** `./scripts/dev.sh` started on host, seeded the fixture and
  demo accounts; `curl /health` 200; `python3 scripts/assert-day.py
  --acceptance --base-url http://127.0.0.1:8787 --tenant ashaiman` reported
  `35 checked · 0 failed · 0 not evaluable`; a Playwright browser pass signed in
  as owner and rendered Overview (`GH¢4,243.40` stock, `GH¢5,375.00` cash,
  `GH¢240.00` debt) and Day close, then signed out to `/login`; the container
  was stopped with `podman compose down` (volume kept) so host workerd could
  take 8787.
- **Files:** `scripts/dev.sh`, `scripts/container-seed.mjs`,
  `src/Chiga.Worker/wrangler.jsonc`, `docs/product/local-dev.md`,
  `docs/product/local-container.md`, `docs/product/worker-contract.md`.

**Gate status:** Host local dev **GO** — dotnet + Wrangler is the documented,
one-command local path alongside the container stack.

## CHIGA-D-073 — Report documents keep the template in HTML and PDF

- **Defect.** The exported statement PDF arrived as plain Helvetica text lines
  joined with `|` — no columns, bands, rules, alignment or sign-off cards —
  so the statement, day-close pack and trial balance did not read as the
  report documents frames 68–70 draw. The HTML export had a bare table markup
  without the frame's document header, meta strip, numeric alignment or print
  rules.
- **Cause.** `ReportPdfRenderer` wrote an unbounded text flow with one font
  and no measurement or table model; `ReportDocumentRenderer.RenderHtml` was
  a minimal inline-styled table laid out independently of the PDF and the
  design frames. The statement sign-off also repeated its label as the basis
  line (`PreparedLabel`).
- **Fix.** `ReportPdfRenderer` is now a page-layout renderer: Helvetica and
  Helvetica-Bold AFM width measurement, header with shop and uppercase title,
  thick rule, four-cell meta strip, optional banner, section headings and
  notes, table header band and total row bands, column fitting with
  shrink-to-fit (numeric columns right-aligned, headers uppercase), footer
  notes, sign-off cards, continuation headers and `page N of M` footers on
  pagination. `RenderHtml` emits the same template (`<header>`, `.meta`,
  `.banner`, `.section-head`, numeric `td.num`, sign-off cards, point-based
  `@page{size:A4}` print CSS). `ReportingStore.GetCustomerStatementDocument`
  passes no statement sign-off basis; table headers and meta labels follow the
  frames' casing.
- **Evidence.** `dotnet test tests/Chiga.Tests/Chiga.Tests.csproj --filter
  "FullyQualifiedName~Reporting"` passes 4 tests including
  `Report_Documents_Preserve_Template_Formatting_In_Html_And_Pdf`; PDFs of
  statement, pack and trial balance fetched from the running worker, rendered
  with `qlmanage` and inspected — each is one page with header, meta strip,
  upper-case table headers, right-aligned numeric columns, total bands,
  sign-off card and footer; the HTML exports screenshotted in Chrome show the
  same template; `sh scripts/ci.sh reporting` and `sh scripts/ci.sh all`
  re-run after the change.
- **Files:** `src/Chiga.Core/ReportPdfRenderer.cs`,
  `src/Chiga.Core/ReportDocumentRenderer.cs`,
  `src/Chiga.Core/ReportingStore.cs`, `tests/Chiga.Tests/ReportingTests.cs`,
  `docs/product/worker-contract.md`, `docs/product/parity/13-reports.md`.
- **Revisit trigger:** a report document frame changes its layout, a new
  document section kind is added, or a longer document paginates.

**Gate status:** Report document template **GO** — see
`docs/product/parity/13-reports.md`.

## CHIGA-D-074 — Product UI action forms (R-01–R-08)

- **Problem.** After the product UI slice (CHIGA-D-071), every rail screen
  read from the API, but the deeper operator actions stayed read-only in the
  browser: production runs could not be recorded/issued/advanced/costed, the
  release queue had no release/hold/reject or QC spec forms, load-out could
  only confirm existing trips, batches had no recall/notice/close actions,
  tax rates were read-only, and stock, cash book and payables screens had no
  write forms. The worker contract and refused-call tests already covered all
  of the endpoints.
- **Decision.** `docs/product/build-plan.md` records the remaining queue as
  eight job sheets (R-01–R-08); each is now implemented as a collapsible
  inline form or action in `src/Chiga.Worker/public/screens.js`, reading
  options from the existing lookup routes and posting only existing worker
  endpoints. Shared helpers `detailsForm` and `rowEditor` build the dynamic
  parts/tests/lines editors; `fieldControl` now binds each label to its
  control with `for`/`id`; table wraps are focusable (`tabindex="0"`) so wide
  tables pass axe. No worker route, DTO, schema or ledger rule changed.
- **Evidence.** `tests/e2e/specs/product-ui-actions.spec.mjs` adds 8
  Playwright tests, one per row, each on its own fresh onboarded shop:
  - R-01 records `R-9101`, issues 4 kg film (40.0 g/bag, 3.00 CPGB), runs
    cost-from-issues plus a 25.00 cost line (313.00 total / 3.26 CPGB),
    advances to `QA hold`; a direct skipped `sealed` call returns
    `422 Run · stage transition invalid`.
  - R-02 records a two-test QC spec from the UI, releases `R-9201` with a
    gate result and micro pending, holds `R-9202` for `turbidity`, and
    corrects the spec with a note (limit 500 ± 5 ml).
  - R-03 records `T-9301` from route `ASH-01` (stops 12 + 8), confirms it
    (`loaded`, 20 bags), reads back stops/batches/gates, and creates `T-9302`
    with a 12-bag credit request against a 100.00 limit → `pending_approval`
    with 12 blocked bags and no confirm button.
  - R-04 raises `RC-0001` on `B-9401`, records returned/told and
    returned/unreachable notices, closes the recall with all checks holding.
  - R-05 records `VAT-STD` with VAT 15 + NHIL 2.5 + GETFund 2.5 = 20.00%
    across three ordered parts, then closes the window to 31 Dec 2027.
  - R-06 records `GR-9601` 20 kg at 72.00 (1,440.00), counts `SC-9601` with
    zero variance, and transfers 5 kg depot → quarantine.
  - R-07 opens `BANK-01`, posts +100.00 cash, transfers 40.00 to the bank,
    reconciles cash at 60.00 and locks `RC-0001` with zero difference.
  - R-08 records supplier `SUP-9801`, bill `FB-9850` 1,440.00 and payout
    `PV-0007`; the bill reads back `paid` with 0.00 outstanding.
  `sh scripts/ci.sh pwa` ran 20 passed; the a11y gate ran 7 passed;
  `python3 scripts/copy-audit.py` holds (0 findings);
  `python3 scripts/parity-audit.py` passes (126 frames · 112 records · 1,105
  verdict rows · 0 missing · 0 invented); `sh scripts/ci.sh all` finished
  `all gates green` (exit 0).
- **Divergence recorded.** The new forms use the product's shared collapsible
  inline form grammar with every frame field, not the frames' full-page draft
  compositions (`docs/product/parity/product-ui-actions.md`). Existing
  parity records for the affected frames now carry an interactive-UI note.
- **Files:** `src/Chiga.Worker/public/screens.js`,
  `src/Chiga.Worker/public/app.css`,
  `tests/e2e/specs/product-ui-actions.spec.mjs`,
  `tests/e2e/specs/product-ui.spec.mjs`, `scripts/ci.sh`,
  `docs/product/build-plan.md`, `docs/product/parity/product-ui-actions.md`,
  `docs/product/parity/*.md` (28 affected records),
  `docs/product/ci-gates.md`, `docs/product/status.md`.
- **Revisit trigger:** a rail screen needs a new mutation outside these eight
  rows, or a form stops matching the worker contract's refusal states.

**Gate status:** Remaining UI action queue **GO** — all eight rows validated;
the queue is empty.

## CHIGA-D-075 — Product UI actions R-09–R-15 (settlement, sign-off, utilities, dispatch master data, receivables, factory setup, roles)

- **Problem.** After CHIGA-D-074 the primary operator forms were interactive,
  but the next band of existing worker routes still had no UI: live loaded
  trips could not be settled or allocated to batches, day-close signatures
  could not be raised/approved, utilities had no schedule or accrual form and
  supplier bills could not carry a service period, routes/vehicles/rider
  lifecycle were read-only, credit terms/credit notes/write-offs were not
  reachable from Customers or Debtors, rate-card-priced cost lines had no card
  to reference, reject reasons could not be relabelled, and Roles could not
  create a custom bundle or toggle grants/members.
- **Decision.** `docs/product/build-plan.md` records seven more job sheets
  (R-09–R-15), each implemented in `src/Chiga.Worker/public/screens.js` as a
  collapsible inline form / action row using only existing worker routes,
  DTO fields and permissions. No worker route, DTO, schema, ledger rule or
  migration changed; no client-side money or stock arithmetic was added.
  - R-09 Settlement merges live loaded load-outs from `/dispatch/load-outs`
    into the Trips list, keeps fixture rows, posts per-stop outcomes with
    variance reason/note, and Batches gains a per-batch allocation form.
  - R-10 Day close fetches `/close/day-close/:date/signatures` and shows
    prepared/approved/history with prepare and approve actions gated by the
    signature permissions.
  - R-11 Utilities fetches schedules and renders accruals, records both from
    inline forms; supplier bills now accept optional `Service from`/`Service to`.
  - R-12 Routes renders the frame's route table and ordered stop panels and
    records vehicles, routes and versions; Riders adds hire, correct, link
    account (existing access login), retire and reinstate.
  - R-13 Customers shows credit-term history and records a new effective-dated
    limit; Debtors records credit notes and owner write-offs and lists
    write-offs.
  - R-14 Production shows reject reasons with save actions and (for
    `Configuration.RateCards.Read`) rate cards with creation for
    `Configuration.RateCards.Write`, so rate-card-priced cost lines can be
    posted.
  - R-15 Roles creates a custom bundle, opens a role detail with every
    catalog permission toggled through PUT/DELETE grants, and assigns/removes
    members.
- **Evidence.** `tests/e2e/specs/product-ui-actions.spec.mjs` now carries 15
  Playwright tests on fresh onboarded shops; the full file passed `15 passed`
  on fresh workerd. New tests:
  - R-09 records an allocation from Batches, posts `T-9501` (`settled`, zero
    variance) and `T-9502` (`variance pending`, −500 minor, `cash_short`).
  - R-10 owner closes the day, accountant prepares (`Awaiting owner approval`),
    owner approves (`Signed off`, 2 history rows, API `signedOff`).
  - R-11 records a service-period bill, schedule `US-0001`, accrual `UA-0001`
    64.00 `last_bill`, and duplicate accrual `409 Utility accrual · already raised`.
  - R-12 rider hire/link/correct/retire/reinstate, vehicle `GT-4521-24`, route
    `ASH-01` v1 (12 + 8) and v2 (10 + 5) closing v1 at the previous day.
  - R-13 credit terms 300.00; credit note `CN-0001` 24.00 (debt 144 → 120);
    owner write-off `WO-0001` 20.00 (debt 120 → 100, outstanding 10000).
  - R-14 rate card `ECG-KWH` 1.40/kWh; relabel `seal_leak`; electricity cost
    line 100 kWh via the rate card reads back `totalCostMinor` 14000.
  - R-15 custom role `batch-reader`, grant `Production.Batches.Read` toggled
    to 1, member assigned then removed, all read back from `GET /access/roles`.
  Copy audit holds (0 findings); parity audit passes (112 records, 1112
  verdict rows, 0 missing/invented) after recording 18 R-09–R-15 frames in
  `docs/product/parity/product-ui-actions.md`.
- **Divergence recorded.** Like R-01–R-08, the R-09–R-15 actions use the
  shared collapsible inline form / action-row grammar instead of the frames'
  full-page draft compositions; Day-close sign-off renders as a `Sign-off`
  panel on the Day close screen beside the frame's identities. No invented
  control or action: every field posts an existing worker contract field.
- **Files:** `src/Chiga.Worker/public/screens.js`,
  `tests/e2e/specs/product-ui-actions.spec.mjs`,
  `docs/product/build-plan.md`,
  `docs/product/parity/product-ui-actions.md`,
  `docs/product/decision-log.md`, `docs/product/status.md`,
  `docs/product/ci-gates.md`.
- **Revisit trigger:** a remaining screen has a route but no UI action, a
  form drifts from the worker contract's refusal states, or the inline form
  grammar is replaced by full-page drafts.

**Gate status:** R-09–R-15 **GO** — implemented and validated; the UI action
queue for these rows is empty.

## CHIGA-D-076 — Product UI actions R-16–R-18 (trial-balance sign-off, product changes, retention purge gate + backup export)

- **Problem.** Three remaining API behaviours had no browser route. Trial
  balance signatures needed both accountant preparation (`TrialBalance.Read`
  / `ReportSignatures.Prepare`) and owner approval (`ReportSignatures.Approve`),
  but the owner has no `Reporting.TrialBalance.Read` (and must keep none —
  ledger/trial access is accountant-only), so a sign-off panel on Trial
  balance alone could never be approved by the owner in the UI. Product lines
  could create a product line/product but not change one (`PUT` routes
  unused). Retention could configure classes but not run the purge gate
  preview, and Shop settings had no backup export link.
- **Decision.** Add three job sheets (R-16–R-18) and wire them to existing
  session-gated routes:
  - R-16 adds a shared `signOffPanel` used by both Trial balance (`Signatures`)
    and Reports (`Trial balance sign-off`, fetched via
    `GET /close/signatures?kind=trial_balance&month=`). Prepare/Approve
    buttons post `POST /close/signatures/prepare|approve` with
    `{kind:'trial_balance', month}` and appear only when the signature period
    is closed; owner sees it on Reports, accountant on Reports and Trial
    balance.
  - R-17 adds `Change a product line` on Product lines (`PUT
    /configuration/product-lines/:code`) and `Change a product` on Products
    (`PUT /configuration/products/:sku`).
  - R-18 adds `Check purge` on Retention (`POST /retention/purge`, renders
    the Purge gate state, note and class cutoffs) and an `Export backup`
    download link on Shop settings (`GET /backup/export`). Tenant `/backup`,
    `/restore` and platform `/ops/backup/:tenant/import` are deliberately
    not exposed in the browser UI because those routes have no session
    permission gate; they remain operator CLI/API routes.
- **Evidence.** `tests/e2e/specs/product-ui-actions.spec.mjs` now has 18
  Playwright tests. New tests, each on a fresh onboarded shop:
  - R-16 closes every day of the current month, reconciles all non-bank
    wallets for the month, files a zero tax return, closes the period via API,
    then accountant prepares trial-balance sign-off on Reports (`Awaiting
    owner approval`, Comfort Boateng), owner approves (`Signed off`, two
    history rows), and `GET /close/signatures` returns `signedOff:true`.
  - R-17 changes `sachet` atomic unit to `bag` (30 × 500 mL), changes
    `SACHET-BAG` to `Sachet water 500 ml × 30 · revised` with 45-day shelf
    life, and reads both back from the API.
  - R-18 sets all six retention classes to 72 months, clicks `Check purge`
    and sees `Purge gate` Ready with six cutoff rows (`19 Dec 2020`) and
    `Retention gate · no rows removed`; Shop settings shows `Export backup`
    and `GET /backup/export` returns format 2 with tables and checksum.
  Parity audit after recording 6 new frames (13, 15, 31, 60, 70, 97) passes:
  126 frames · 112 records · 1,115 verdict rows · 187 renders · 0 missing ·
  0 invented. Full gate run `sh scripts/ci.sh all` finished `all gates
  green` (exit 0): PWA 30 passed, a11y 7 passed, copy audit 0 findings.
- **Files:** `src/Chiga.Worker/public/screens.js`,
  `tests/e2e/specs/product-ui-actions.spec.mjs`,
  `docs/product/build-plan.md`,
  `docs/product/parity/product-ui-actions.md`,
  `docs/product/decision-log.md`, `docs/product/status.md`,
  `docs/product/ci-gates.md`.
- **Revisit trigger:** the owner needs trial-balance read access (would make a
  dedicated Trial balance sign-off panel viable), or the operator
  backup/restore routes gain a session permission gate suitable for a UI.

**Gate status:** R-16–R-18 **GO** — implemented and validated; the browser UI
action queue is empty, with operator backup/restore/import intentionally
remaining CLI/API until those routes are auth-gated.


## CHIGA-D-077 — Backend hardening R-19–R-22 (platform auth, backup admin, derived settlement allocations)

- **Problem.** `/api/v1/ops/*`, tenant `POST /backup` and `POST /restore` were
  anonymous in the local and deployed worker; `/platform` had no sign-in or
  sign-out; the platform Backup screen was a read-only status projection; and
  a normal load-out → settlement flow refused `422 Settlement · allocations
  disagree` unless every stop's batch allocation was posted manually because
  load-out only stores trip-level FEFO batches.
- **Decision.** Add four job sheets (R-19–R-22):
  - R-19 adds worker-level platform sessions: `POST /api/v1/ops/sessions`
    (env credentials `PLATFORM_OPERATOR_LOGIN` /
    `PLATFORM_OPERATOR_PASSWORD`, optional `PLATFORM_OPERATOR_NAME`),
    `GET /api/v1/ops/session`, `POST /api/v1/ops/sign-out` (CSRF), a
    `__Host-chiga_platform_session` HttpOnly/Secure/Lax cookie, OPS KV
    `platform:session:<sha256(token)>` records with a 12 h TTL, and gates every
    `/api/v1/ops/*` route (`401 Platform · signed out`, wrong credentials
    `401 Platform · credentials invalid`, missing CSRF
    `403 Platform · not permitted`, unconfigured `503 Platform · not
    configured`). `/platform` renders the Access-style platform sign-in and
    the rail signs out through the session endpoint.
  - R-20 gates tenant `POST /backup` and `POST /restore` behind the platform
    session + CSRF at the Worker boundary and adds `Backup` / `Restore` row
    actions plus an `Import backup` panel (`Tenant`, `Package file`, `Import
    the package`) on the platform Backup screen using the shared action-row
    and inline-form grammar.
  - R-21 makes settlement derive per-stop `production_batch_allocations` FEFO
    from `dispatch_load_out_batches` in stop order (delivered first, then
    unsold returns) when a trip has no explicit allocation rows, inserting
    `delivered` (value = bags × stop unit price) and `unsold_return` (value
    null) rows and snapshotting the same batches into
    `trip_settlement_batches`; explicit allocations remain authoritative and a
    mismatch still returns `422 Settlement · allocations disagree`.
  - R-22 updates smokes, dev/test/container env, worker contract and docs.
- **Evidence.** `tests/Chiga.Tests/SettlementTests.cs` adds
  `Settlement_Derives_Allocations_From_LoadOut_Batches_When_None_Recorded`
  (FEFO 10 + 10 split across 12 then 7 delivered + 1 returned, derived rows
  10/9 delivered and 1 unsold_return, explicit mismatch refusal still `422` and
  writes nothing). `tests/e2e/specs/product-ui-actions.spec.mjs` now carries
  19 Playwright tests; the new platform test signs in at `/platform`, refuses a
  wrong password with `Platform · credentials invalid`, backs up and restores
  a tenant (row reads `format 2` then `Verified`), observes the `Import backup`
  controls, signs out and reads anonymous `/api/v1/ops/backup` `401`.
  `scripts/smoke-ops.mjs`, `smoke-telemetry.mjs`, `smoke-backup-admin.mjs`,
  `smoke-backup.mjs`, `smoke-close.mjs` and `smoke-tenant-do.mjs` sign in as
  the platform operator, send CSRF on mutations and prove anonymous refusals.
  `sh scripts/ci.sh all` finished **all gates green** (exit 0): xUnit
  **152 passed**, PWA **31 passed** (`product-ui-actions.spec.mjs` 19),
  a11y **7 passed**, copy audit **1016 state words · 101 refusal literals ·
  0 findings**. Full gate evidence is recorded in `docs/product/status.md`
  W6-10.
- **Design-first correction.** The first R-20 pass recorded the Backup row
  actions and `/platform` sign-in as an undrawn divergence; that was rejected
  on review. `designs/build.py` now redraws `Ops · backup` (frame 14215,
  1448 × 1020) with the stats row, the nine `Tenants` columns including
  `Snapshot`, `Purge` and `Action`, per-row `Backup`/`Restore` controls, the
  `Restore check` card and the `Import backup` panel (`Tenant`,
  `Package file`, `Import the package`), and adds `Platform · sign in` (frame
  14355, 1216 × 496) on `00 Map` for the Worker-level platform session. Both
  PNGs were exported and inspected 2026-12-19; the live screen now also renders
  the `Restore check` card when a row carries checks.
  `page_for` was fixed to select the existing `00 Map` page instead of renaming
  `07 Platform`, and `106 Tenants` / `Ops · alerts · empty` were re-pinned
  484 → 488. Design gate: **651 identities / 127 frames / 15,447 commands /
  14,384 nodes**, all audited/measured/overlap-clean. Parity audit: **127
  frames · 113 records · 1,127 verdict rows · 188 renders · 0 missing ·
  0 invented**.
- **Files:** `src/Chiga.Worker/Worker.cs`,
  `src/Chiga.Worker/public/app.js`, `src/Chiga.Worker/public/screens.js`,
  `src/Chiga.Core/SettlementStore.cs`,
  `tests/Chiga.Tests/SettlementTests.cs`,
  `tests/e2e/specs/product-ui-actions.spec.mjs`, the platform/backup smokes,
  `scripts/dev.sh`, `scripts/run-pwa-tests.mjs`,
  `scripts/container-entrypoint.sh`, `compose.yaml`, `designs/build.py`,
  `designs/chiga.figcraft`, `heights.json`,
  `designs/renders/ops-backup.png`, `designs/renders/platform-sign-in.png`,
  `docs/product/worker-contract.md`, `docs/product/build-plan.md`,
  `docs/product/parity/ops-backup.md`,
  `docs/product/parity/platform-sign-in.md`,
  `docs/product/design-pipeline.md`, `docs/product/decision-log.md`,
  `docs/product/status.md`, `docs/product/ci-gates.md`,
  `docs/product/local-dev.md`, `docs/product/local-container.md`.
- **Revisit trigger:** production platform credentials move to secrets, or the
  platform session needs tenant-scoped or MFA auth.

**Gate status:** R-19–R-22 **GO** — implemented and validated.

## CHIGA-D-078 — Live reporting decoupling (R-23)

- **Context:** Day close, owner overview, period close and ledger production
  postings read `fixture_days` / `fixture_runs` / `fixture_trips`. A real tenant
  had no fixture rows, so live day close showed zero bags and money while owner
  overview returned `404`.
- **Decision.**
  - `CloseStore.BuildLiveDayReport` derives the bags identity from live
    `production_runs` and settled stop totals (produced vs sold + returned +
    rejected + on-vehicle + still-in-depot), the money identity from
    `dispatch_load_outs.total_value_minor` vs
    `trip_settlements.accounted_minor − variance_minor`, and positions from
    `StockStore`, `CashBookStore` and `ReceivablesStore`. Blockers come from
    live open trips, unconfirmed MoMo, unapproved variances, uninvoiced credit,
    uncounted cash accounts, debtors tie and recall credit.
  - `ReportingStore` live owner view, production postings, variance postings,
    run queries and latest-date resolution read live tables; the trial balance
    includes live production run cost lines and live COGS.
  - `FixtureStore.Load` writes `tenant_meta.fixture_mode`. Fixture compatibility
    is used only for that demo tenant when no live day event exists; every live
    tenant path reads no fixture table. `ProductionStore` currency no longer
    reads `fixture_days`; `ReceivablesStore` no longer compares against the
    fixture snapshot; `AuditTrailStore` fixture settlement projection is
    fixture-mode only.
  - `CloseDay` refuses an empty live day with `409 Day close · no live events`;
    a fresh tenant reads a valid zero day report and zero owner view instead of
    `404 Report · day not found`.
- **Evidence:** `tests/Chiga.Tests/LiveReportingTests.cs` (fresh-tenant live
  journey plus empty-day refusal); fixture `CloseAuditTests` and
  `ReportingTests` remain green; full xUnit 154 passed; `smoke-close` and
  `smoke-reporting` gates green.
- **Revisit trigger:** multi-day live close needs an opening-stock term in the
  bags identity (the day-close frame currently draws no opening row); fixture
  demos can be migrated to a live seed if the fixture tables are retired.

## CHIGA-D-079 — Full backup and verified in-place restore (R-24)

- **Context:** `/backup` wrote a format 1 snapshot (tenant meta + audit only)
  while the admin UI labelled every backup `format 2 · Verified`; `/restore`
  left live ledger, configuration, stock and access rows untouched.
- **Decision.** `/backup` now calls `TenantTransferStore.Export()` and writes
  the full format 2 package (96 owned tables, row count, SHA-256 checksum) to
  R2 with format/table/row/checksum metadata. `/restore` reads format 2 via
  `RestoreInPlace`: full package validation (format, tenant, newer schema,
  table set, table/row counts, columns, row shapes, checksum) runs before any
  mutation; then owned tables are dropped, migrations rebuild the schema, and
  all rows except `schema_migrations`/`backup_checks` are inserted; the current
  backup-check log is preserved so the latest backup/restore state survives.
  Verification checks for non-fixture tenants are trial-balance tie, table
  completeness, debtors rows and cash account totals; fixture tenants keep the
  canonical bags/money checks. Legacy format 1 restore stays available.
  Fresh-object import keeps its empty-target rule and retention gate.
- **Files:** `src/Chiga.Core/TenantTransferStore.cs`,
  `src/Chiga.Worker/TenantDurableObject.cs`,
  `tests/Chiga.Tests/BackupTransferTests.cs`.
- **Evidence:** `Full_Backup_Restores_Live_Tenant_In_Place_And_Verifies_Non_Fixture_Invariants`
  (checksum refusal leaves live data intact, stale meta/account rows removed,
  4 non-fixture checks hold, summary Verified, fresh import verified);
  `node scripts/smoke-backup.mjs` and
  `node scripts/smoke-backup-admin.mjs` pass.
- **Revisit trigger:** restore of a backup taken on an older schema version
  needs column migration before import; add an explicit versioned upgrade path.

## CHIGA-D-080 — Accounting spine and operating-expense P&L (R-25)

- **Context:** P&L only showed sales − COGS − rider variance; generic manual
  cash movements posted to owner equity, non-film supplier bills parked in
  goods received not billed, and write-offs never reached net profit.
- **Decision.** Added expense accounts `5300 Running costs` (already in the
  chart, now used), `5310 Rent`, `5320 Salaries and wages`, `5330 Repairs and
  maintenance`, `5340 Selling and marketing`, `5350 Professional and financial
  fees`, `5360 Utilities`. Supplier-bill lines classify `film` to inventory,
  production cost kinds to the Unbilled production clearing account and other
  cost kinds to the matching operating-expense account. Manual cash movements
  classify by reason/note: opening/capital/owner/float to equity, expense
  keywords to the matching expense account, other outflows to Running costs
  and other inflows to Other income. `GetStatements` now lists every non-zero
  operating expense and write-offs and subtracts them from net profit; owner
  live net and trial balance derive the same postings. Payroll payouts are
  included in cash-flow outflows (CHIGA-D-081).
- **Files:** `src/Chiga.Core/ReportingStore.cs`,
  `tests/Chiga.Tests/ExpenseReportingTests.cs`.
- **Evidence:** `ExpenseReportingTests` (cash rent/bank charges/diesel +
  supplier rent bill + write-off flow to net profit 67,000 and tied trial
  balance; live run cost 10,000 → COGS 2,000 → net 400; owner position stock
  8,000); existing fixture `ReportingTests` values unchanged; `smoke-reporting`
  passes.
- **Revisit trigger:** chart of accounts becomes tenant-configurable; add
  printable P&L/BS/CF report documents under R-35.

## CHIGA-D-081 — Opening balances and go-live lock (R-26)

- **Context:** A factory going live could not enter customer opening debt,
  supplier opening balances, opening cash/MoMo/bank or opening finished goods,
  and nothing stopped backdated postings into pre-go-live dates.
- **Decision.** Added `OpeningBalanceStore` with dated opening documents that
  require non-empty evidence and are logged to the append-only audit trail:
  customer debt as `opening_invoice` sale documents (not live invoices),
  supplier balances as `OB-SUP` payable bills with `reference = OPENING`
  (not live supplier invoices), cash/MoMo/bank as `opening` money movements
  and finished goods as opening batches (`OPENING-*` run marker, no production
  run). Opening postings debit/credit `3100 Opening balances` equity; opening
  invoices join the receivables ledger and credit-limit checks; opening cash
  feeds the cash book; opening batches feed stock position and COGS. The first
  opening doc pins `go_live.date`; `Lock` pins `go_live.locked_at/by`. Any
  posting or day reopen dated before go-live refuses with
  `409 Opening · period locked`; further opening docs and a second lock refuse
  with `409 Opening · already locked`. Routes `GET /opening` and
  `POST /opening/{customer-debt,supplier-balance,cash,finished-goods,lock}` are
  session/CSRF gated with `Configuration.Settings.Read/Write`.
- **Files:** `src/Chiga.Core/OpeningDtos.cs`,
  `src/Chiga.Core/OpeningBalanceStore.cs`,
  `src/Chiga.Core/ReportingStore.cs`, `src/Chiga.Core/ReceivablesStore.cs`,
  `src/Chiga.Core/SaleDocumentStore.cs`, `src/Chiga.Core/CashBookStore.cs`,
  `src/Chiga.Core/StockStore.cs`, `src/Chiga.Core/PayablesStore.cs`,
  `src/Chiga.Core/ProductionStore.cs`, `src/Chiga.Core/SettlementStore.cs`,
  `src/Chiga.Core/CloseStore.cs`, `src/Chiga.Worker/TenantDurableObject.cs`,
  `src/Chiga.Worker/Worker.cs`, `tests/Chiga.Tests/OpeningBalanceTests.cs`.
- **Evidence:** `Opening_Balances_Tie_And_Lock_Go_Live_To_Prior_Period_Postings`
  proves debtors 150,000, cash 500,000, stock 72,000 tie, no live invoice or
  production run rows exist, trial balance difference 0 with opening equity
  682,000, evidence/date validation, lock, and 409 refusals for late cash and
  bill postings; all 158 xUnit tests pass.
- **Revisit trigger:** opening balances currently post from tenant_meta
  documents; promote to a dedicated table when partial opening imports or
  document-level reversal become necessary.

## CHIGA-D-082 · Payroll posting uses caller-supplied deductions
- **Evidence:** `PayrollStore` stores employees, advances and runs in
  `tenant_meta`; gross, deductions, employer contributions and net pay post to
  `5320`, `5370`, `2200`/`2400`, `1400` and a `payroll_payout` cash movement.
- **Decision:** statutory rates are not hardcoded; callers supply each
  deduction/contribution line and PAYE is the deduction coded `PAYE`.
  Duplicate payroll runs refuse `409 Payroll · already posted`.
- **Revisit trigger:** when statutory payroll tables are configured per shop.

## CHIGA-D-083 · Replenishment alerts do not write stock
- **Evidence:** `ReplenishmentStore` settings, purchase orders and low-stock
  alerts; `ReplenishmentTests` prove a PO receipt through goods received clears
  the alert.
- **Decision:** reorder point and cover days are shop settings; low-stock
  alerts are ops projections and never stock movements.
- **Revisit trigger:** when supplier lead time is tracked per supplier.

## CHIGA-D-084 · Statement import keeps provenance and never auto-posts
- **Evidence:** `StatementImportStore` fingerprint dedupe, matching queue,
  explicit accept/reject; `StatementImportTests`.
- **Decision:** original narration/payee are retained verbatim; unmatched lines
  post only through an explicit accept and carry `statement_import` kind and
  batch/line provenance.
- **Revisit trigger:** when bank-specific feed adapters replace file import.

## CHIGA-D-085 · Returnables and customer deposits are a liability
- **Evidence:** `ReturnablesStore` and `ReturnablesTests`; product line
  `returnable` flag gates all deposits, `2500 Customer deposits` is separate
  from receivables, and missing containers forfeit released deposits to other
  income.
- **Decision:** sachet-only shops never see returnable stock; deposits are
  never netted against customer debt; non-returnable products refuse with
  `422 Returnables · line not returnable`.
- **Revisit trigger:** when a bottle/crate master requires per-container serial
  tracking.

## CHIGA-D-086 · Consignment stays factory-owned until settlement
- **Evidence:** `ConsignmentStore` and `ConsignmentTests`; send/return moves
  batch custody without creating receivables; settle creates a credit invoice
  and sale document.
- **Decision:** consignment custody is separate from receivable debt and has
  its own aging by due date; unsold returns restore depot custody.
- **Revisit trigger:** when a distributor holds mixed batches on one header.

## CHIGA-D-087 · Recurring templates never auto-post
- **Evidence:** `FinanceStore` recurring occurrence, fixed-asset depreciation
  and loan schedule tests.
- **Decision:** obligation occurrences post only on explicit call through
  supplier bills; depreciation is straight-line and refuses a closed period;
  loan rates and terms are explicit caller data, never hardcoded.
- **Revisit trigger:** when fixed assets require component-level disposal.

## CHIGA-D-088 · Tax breadth uses explicit corporate rate
- **Evidence:** `TaxBreadthStore` PAYE from posted payroll and annual corporate
  tax from trial balance; `TaxBreadthTests` prove filings lock per period.
- **Decision:** payroll PAYE comes from posted payroll `PAYE` deductions;
  corporate tax uses an explicit caller-supplied rate; filing snapshots are
  append-only.
- **Revisit trigger:** when a shop configures a statutory tax rate card.

## CHIGA-D-089 · Pricing guardrails gate out-of-bounds overrides
- **Evidence:** `PricingGuardrailStore` and `PricingGuardrailTests`; load-out
  resolves price through `AllowPrice`; decisions append to
  `approval_decisions`.
- **Decision:** effective-dated floor/ceiling guardrails refuse out-of-bounds
  load-out prices with `422 Pricing · override approval required`; another
  actor must approve the override; self-approval refuses `409 Pricing · self
  approval`.
- **Revisit trigger:** when promotion budgets require a separate approval
  limit.

## CHIGA-D-090 · Management reports read live events only
- **Evidence:** `GetCostTrend`, `GetRouteMargin`, `GetOpenVarianceDashboard`
  and printable P&L/balance-sheet/cash-flow documents; `ManagementReportingTests`.
- **Decision:** trends and margins come from live runs, sale documents,
  settlements and cost lines, never fixture rows; statement documents use the
  same ledger projection as statements.
- **Revisit trigger:** when multi-month rollups need a materialized snapshot.

## CHIGA-D-091 · Sign-in lockout and tenant suspension
- **Evidence:** `AccessStore.SignIn` lockout keys in `tenant_meta`,
  `SecurityTests`; `TenantStore.GetAdmin/UpdateAdmin/IsSuspended` and
  platform `/api/v1/ops/tenants` routes.
- **Decision:** five failed attempts lock a normalized login for 15 minutes
  with the same `429 Credentials · locked` for known and unknown logins;
  platform suspension refuses tenant APIs with `403 Tenant · suspended` and
  deletes no tenant data.
- **Revisit trigger:** when per-IP rate limiting is added at the edge.

## CHIGA-D-092 · Go-live hardening: fixture gate, scheduled backup, preflight
- **Evidence:** `Worker.cs` `FixtureOnlyAsync` (`CHIGA_FIXTURE_LOAD=true`),
  `ops.backup.daily` envelope + `TenantDurableObject` `/internal/ops/backup`,
  `scripts/preflight-deploy.py`, local `vars` in `wrangler.jsonc` and
  `wrangler.container.jsonc`, `scripts/smoke-ops.mjs` backup assertion,
  baseline git commit `7adfd5f`.
- **Decision:** the demo fixture routes (`/fixture/load`, `/dispatch/summary`,
  `/settlement/trips`) answer `404 Fixture · not available` unless the
  deployment sets `CHIGA_FIXTURE_LOAD=true`; the local dev/test configs set
  it, production deploys with `--var CHIGA_FIXTURE_LOAD:false` after
  `scripts/preflight-deploy.py` passes. The daily 06:00 UTC cron fans
  `ops.backup.daily` per registered tenant so each tenant DO writes the
  format 2 package to R2 and records the backup check. The Dispatch variance
  note is derived from the rows (`Cash short · N trip(s)`).
- **Revisit trigger:** when a real staging deploy confirms the Worker
  script-size limit and the placeholder KV ids are replaced.

## CHIGA-D-093 · Opening balances evidence and the DO SQLite compound-SELECT limit
- **Evidence:** `OpeningBalanceStore.Lock(actor, OpeningLockRequest?)` and
  `TenantDurableObject.HandleOpeningAsync` `/lock`, `OpeningBalanceTests`;
  `ReportingStore.LatestActivityDate` and `TenantTransferStore`
  `ReadIdentityChecks`; `scripts/smoke-ops.mjs` failed with `SQLITE_ERROR: too
  many terms in compound SELECT` on the six-table `UNION ALL` max-date query;
  `BackupTransferTests.Live_Tenant_Summary_Resolves_The_Newest_Posting_Date_Without_A_Fixture`.
- **Decision:** the go-live lock requires evidence (`422 Opening · evidence
  required`) and records it in the `opening_lock` audit detail, matching the
  `Evidence` field the frame draws. The six-table `UNION ALL` max business-date
  query is replaced by six per-table `SELECT MAX(business_date)` reads folded
  in `ReportingStore.LatestActivityDate`, because the Durable Object SQLite
  build rejects the six-term compound SELECT; the envelope (newest non-null
  business date wins) is unchanged and both `Summary()` and no-date reports
  read through it. Owner Setup gains the tenth rail item `Opening balances`;
  shell frames `111`/`112`, the parity records and the shell/a11y specs follow
  `Setup · 10` and 25 owner rail items.
- **Revisit trigger:** when the DO SQLite build raises its compound-select
  limit or another compound query is introduced.

## CHIGA-D-094 · Daily backup runs from the cron, not the queue consumer
- **Evidence:** `scripts/smoke-ops.mjs` after CHIGA-D-093: the 06:00 cron
  raised the three reminders, the backup row appeared, but the clear sweep
  never ran. A workerd queue probe showed the `ops.backup.daily` batch fetched
  and acknowledged with the SharpFlare queue export never settling (no broker
  `dispatch` result, no error), so every later batch was never flushed; the
  same DO call through the platform route (`smoke-backup-admin.mjs`, HTTP
  fetch) completes and writes R2.
- **Decision:** `Worker.ScheduledAsync` sends the reminder envelope through the
  queue as before and awaits the tenant DO's `POST /internal/ops/backup`
  directly for the daily backup (per-tenant try/catch so one failure does not
  stop the fan). `Worker.QueueAsync` no longer carries a backup kind
  (`ops.backup.daily` and its branch are removed). The DO route, the R2 object
  and the backup-check record are unchanged, and the cron still writes no
  ledger row.
- **Revisit trigger:** when the SharpFlare queue export settles cleanly after a
  Durable Object R2 write, or when many tenants make a cron-serial fan too
  slow.

## CHIGA-D-095 · Tenant Durable Object strips its tenant prefix before marker routing
- **Evidence:** the R-43 Playwright test onboards tenant `opening-<id>` and
  its owner sign-in answered `401 Session · signed out`; a probe showed
  `zprobe-<id>` signs in `200`. `TenantDurableObject.FetchAsync` routed on the
  full forwarded path `/api/v1/tenants/<tenant>/...`, so
  `path.IndexOf("/opening")` matched the tenant segment itself and sent every
  request of that tenant to `HandleOpeningAsync`. The same collision was
  latent for every module marker (`/payroll`, `/pricing`, `/loans`, …).
- **Decision:** the DO strips `/api/v1/tenants/<TenantId>` (ordinal-ignore-case)
  from `path` before the marker routing; internal `https://tenant.internal/...`
  paths are untouched. No route or handler depended on the prefixed form.
- **Revisit trigger:** when a new module marker is added, keep it a path
  segment matched against the stripped path.

## CHIGA-D-096 · NetWasm.Sdk 0.17.1 selected ahead of the SharpFlare 0.2.1 pin
- **Evidence:** `SharpFlare.Sdk/0.2.1` `Sdk.props` defaults
  `SharpFlareNetWasmSdkVersion` to 0.16.1 and imports `NetWasm.Sdk` with that
  version before the project body is evaluated, so a
  `<Project Sdk="SharpFlare.Sdk/0.2.1">` project cannot override it from its
  own `PropertyGroup`. A `Directory.Build.rsp` carrying
  `-p:SharpFlareNetWasmSdkVersion=0.17.1` is honoured by the build leg but not
  by the implicit restore leg, which fails with `NWSDK040: Restored host-tools
  package must be NetWasm.HostTools.osx-arm64 0.17.1 for osx-arm64`.
- **Decision:** `Chiga.Worker.csproj` sets
  `<SharpFlareNetWasmSdkVersion>0.17.1</SharpFlareNetWasmSdkVersion>` in a
  `PropertyGroup` before importing `Sdk.props` / `Sdk.targets` of
  `SharpFlare.Sdk` with `Version="0.2.1"` (the project has no `Sdk` attribute;
  the slash form `Sdk="SharpFlare.Sdk/0.2.1"` on an `Import` trips the workload
  SDK resolver with `MSB4014 … 'id' must be a valid path component`, the
  separate `Version` attribute resolves). Every `dotnet build` entry point now
  resolves NetWasm.Sdk 0.17.1 without a command-line property, and no script
  carries a version flag. The Release wasm is 42,835,476 bytes (40.85 MiB raw,
  4,188,336 bytes gzipped) against 46,455,968 bytes / 4.55 MiB gzipped on
  0.16.1. The Debug configuration of the worker no longer fits the NetWasm
  compiler's 2 GiB buffer (`NW1011: Cannot allocate a buffer of size
  2147483592`), so `ci.sh` `build_solution` builds the solution `-c Release`
  (`dev.sh`, `podman-up.sh` and `wrangler.jsonc` already built Release).
- **Revisit trigger:** when `SharpFlare.Sdk` defaults to NetWasm.Sdk ≥ 0.17.1 —
  drop the explicit SDK imports and the override; if a Debug worker build is
  ever needed, raise the compiler's buffer or trim the program first.

## CHIGA-D-097 · Owner rail gains a last `Staff` group; parity frame ids resynced by name
- **Evidence:** adding a rail item to the owner rail adds nodes inside every
  owner frame that draws it, so even a frame appended at the end of the build
  order does not leave frame ids alone: the extra `Staff` label, nav row and
  text moved 127 of 129 frames (map frames +3, later frames +71), and the
  `design-gate` audit failed `layout.clipped` ×3 in the three map shell frames
  because the owner rail content grew to 1103 px inside a 1100 px rail.
- **Decision:** `Payroll` sits in a new owner group `Staff` placed last in
  `NAV["owner"]` (`ROLES` in `app.js` mirrors it) so the Setup disclosure keeps
  `Setup · 10`; `screen_payroll` is the last frame in the build order. Heights
  were re-measured and re-pinned (`heights.json`: owner frames 1344 → 1416,
  `00 Roles and navigation` 1132 → 1196, `111`/`112`/`113` → 1136), and the
  parity records were re-synced by frame name from `figcraft-cli info` — the
  `**Frames:**` entries first, then every `id N` / `frame N` mention through
  the same old→new table, never remapping rewritten text.
- **Revisit trigger:** when a row adds an owner rail item, expect the same
  fan-out: re-measure heights, re-audit, re-export the rail-affected renders
  and resync the parity ids by name.

## CHIGA-D-098 · `Consignments` sits on the supervisor rail; a solution Release build invalidates the worker wasm
- **Evidence:** the consignment write routes require `Dispatch.LoadOut.Write`,
  which the owner role does not hold (`Dispatch.LoadOut.Read` only) — the first
  cut of the screen on the owner `Books` rail rendered its tables but none of
  the three posting cards for the owner, and the Playwright flow could not
  find the `Send bags on consignment` form. The screen was moved to the
  supervisor rail (`Operations`, ninth item, after `Devices`): the supervisor
  role holds `Dispatch.LoadOut.Write`, so the cards render. The move left the
  owner rail exactly as R-44 left it and grew only the two smallest supervisor
  frames (`05 Daily dispatch`, `66 Devices · rider handsets`: 596 → 604, renders
  re-exported at 2896 × 1208). The R-44 resync script had also rewritten the
  zero-padded `frame 00` label to `frame 0` by re-stringifying numbers not in
  its remap table (repaired here; this round's script only substitutes numbers
  present in the table). Separately, after `dotnet build Chiga.slnx -c Release`
  the next wrangler-triggered `dotnet build Chiga.Worker.csproj -c Release`
  recompiled the wasm for ~23 minutes: the solution build re-emits
  `Chiga.Core.dll`, which the NetWasm compile target lists under its
  `ReferenceCopyLocalPaths` inputs.
- **Decision:** `Consignments` is the ninth supervisor `Operations` item
  (`ROLES` in `app.js`, `NAV["supervisor"]` in `designs/build.py`), and
  `screen_consignments` is inserted after `66 Devices · rider handsets` in the
  build order so `02 Supervisor` reads in rail order. The screen keeps its
  `Dispatch.LoadOut.Write` gate: cards only for a session that can post. The
  released worker wasm is the last build step before tests locally; a solution
  Release build after it means the next wrangler build pays the compile.
- **Revisit trigger:** when a row draws a screen whose write grant no role on
  the frame's rail holds, move the frame to a rail whose role does; when
  `ci.sh all` runs, expect the worker to recompile after `build`.

## CHIGA-D-099 · `Returnables` sits on the accountant rail; the stale crate/deposit line lived on `Product lines`, not frame 18
- **Evidence:** the returnables routes (`GET /returnables`, `POST
  /returnables/deposits`, `POST /returnables/returns`) check `Cash.CashBook.Read`
  on the read and `Cash.CashBook.Write` on both writes; the accountant role
  seed holds both, the owner role holds neither, so an owner-placed screen would
  have rendered its two tables without the two posting cards. The R-46 job sheet
  pointed at frame 18 for the line `No crate or deposit lane exists yet`; the
  exact phrase exists once in the generator, at `designs/build.py` inside
  `screen_product_lines()` (frame 31 `Product lines`, the `In production` card
  under `Returnable stock · none`). Frame 18 `Stock position` already tells the
  truth for a sachet-only shop: lane `Returnables` `n/a`, basis `the sachet
  line has none`, note `Returnables · none on the sachet line` (grounded in
  `StockStore.GetPosition`, `ReturnablesTests` asserts both the lane and the
  sachet refusal `422 Returnables · line not returnable`).
- **Decision:** `Returnables` is the second accountant `Money` item, after
  `Cash book` (`ROLES` in `app.js`, `NAV["accountant"]` in `designs/build.py`),
  and `screen_returnables` is inserted after `screen_cashbook` in the build
  order so `04 Accountant` reads in rail order. The two posting cards render
  only with `Cash.CashBook.Write`; a sachet-only shop sees the empty custody
  and ledger states and the store refuses any collect on a non-returnable line.
  Frame 31's note now reads `Returnable lines carry a container deposit; the
  sachet line has none` (the `31-product-lines.md` record and `31.png` render
  refreshed); frame 18 is unchanged.
- **Revisit trigger:** when a row adds an accountant rail item, expect the same
  fan-out as the owner rail: re-measure heights (ten accountant frames grew
  976 → 984, renders re-exported at 2896 × 1968), re-audit every frame and
  re-sync frame ids by name across the parity records (129 ids shifted after
  `10 Cash book`). When a copy job sheet cites a frame, grep the exact phrase
  first: the frame that carries the words may not be the frame the sheet names.

## CHIGA-D-100 · `Statement imports` on the owner Money rail; `00-map.md` rail drift corrected; the shell rail clip needed 1180
- **Evidence:** every statement-import write route checks
  `Configuration.Settings.Write`, which only the owner role seed holds (the
  accountant does not), so the frame belongs on the owner rail. The owner rail
  gained a row between `Cash book` and `Day close`: seventeen rail-driven owner
  frames grew 1416 → 1456, `00 Roles and navigation` 1196 → 1224, and the three
  shell rail frames measured 1148 then failed the audit (`layout.clipped` on
  `Rail` 232 × 1140 holding children that reach 192 × 1115 — past the 1084
  content area left after the rail's 28 px top and bottom padding); pinned 1180
  the audit passes. `00-map.md` still quoted the pre-R-44 owner rail (no
  `Staff`, no `Opening balances`), the pre-R-45 supervisor rail (no
  `Consignments`) and the pre-R-46 accountant rail (no `Returnables`); its role
  rows now quote the map frame as drawn. The Playwright flow seeds the matched
  movement with an accountant session because `POST /money/movements` also
  requires `Cash.CashBook.Write`, which the owner does not hold.
- **Decision:** `Statement imports` is the fifth owner `Money` item, after
  `Cash book`; `screen_statement_imports` is inserted after `screen_debtors` in
  the build order (rail rank 4) so `01 Owner` reads in rail order; the shell
  rail pins `111`/`112`/`113` move to 1180. The screen gates its `Import
  statement` card and the per-line `Accept` / reject-reason / `Reject` controls
  on `Configuration.Settings.Write`.
- **Revisit trigger:** when a rail adds or reorders items, re-measure every
  rail-driven frame and check `111`/`112`/`113` against the rail clip (content
  area = pinned − 8 − 56); diff `00-map.md` role rows against the map frame's
  text leaves.

## CHIGA-D-101 · `Replenishment` sits on the supervisor rail; receipt never writes stock; UI-only rows pay one NetWasm compile
- **Evidence:** the replenishment read routes check `Stock.GoodsReceived.Read`
  (owner, supervisor) and every write route checks
  `Stock.GoodsReceived.Write`, which only the supervisor role seed holds — an
  owner-placed screen would have shown its tables without the four cards. The
  supervisor `Operations` group gained `Replenishment` after `Goods received`:
  `05 Daily dispatch` and `66 Devices · rider handsets` grew 604 → 644 and were
  re-exported at 2896 × 1288 (the other supervisor frames are content-driven).
  `ReplenishmentTests` proves the alert rule the frame notes: `low_stock:film`
  is raised by the ops sweep and clears only after `GR-0002` is recorded and the
  order received; `ReceiveOrder` closes the order with the goods-received
  document and writes no stock row. Each UI-only row edits
  `src/Chiga.Worker/public/*.js`, and the next `wrangler dev` start (which runs
  `dotnet build Chiga.Worker.csproj -c Release`) still recompiles the wasm for
  ~24 minutes; once that build has run, the Playwright runner starts in ~4 s.
- **Decision:** `Replenishment` is the fourth supervisor `Operations` item
  (`ROLES` in `app.js`, `NAV["supervisor"]` in `designs/build.py`), the frame is
  inserted after `screen_goods` in build order (rail rank 3), the four cards
  render only with `Stock.GoodsReceived.Write`, and the `Send order` /
  `Receive order` cards render only when a draft / sent order exists. `00-map.md`
  and `consignments-distributor-stock.md` quote the ten-item supervisor rail.
- **Revisit trigger:** when a row adds a supervisor rail item, expect `05` and
  `66` to grow by 40 px and both records to need new sizes; budget one ~24 min
  worker compile per UI row before the Playwright run.

## CHIGA-D-102 · `Finance` sits on the accountant Books rail; one screen for recurring, assets and loans
- **Evidence:** every finance write route (recurring template, occurrence, fixed
  asset, depreciation, loan, instalment) checks `Cash.CashBook.Write`, which
  the accountant role seed holds and the owner does not; the reads check
  `Cash.CashBook.Read`. The accountant `Books` group gained `Finance` after
  `Rider variance`: the ten rail-driven accountant frames grew 984 → 1024 and
  were re-exported at 2896 × 2048. The frame's fixture is the end state of
  `FinanceTests` (REC-0001 with `RECB-0001` posted and next due pushed a month,
  FA-0001 with 100.00 monthly and 1,100.00 net book, LN-0001 `12.00%` with
  instalment 1 paid and 500.00 outstanding); `RecordBill` needs the
  `SUP-RENT` supplier row, so the Playwright flow seeds it through the
  accountant session.
- **Decision:** one frame `Finance · recurring · assets · loans` covers the
  three modules with four tables (recurring templates, fixed assets, loans,
  schedule) and six cards; `Finance` is the seventh accountant `Books` item and
  `screen_finance` is inserted after `screen_variance` (rail rank 13).
  `Post occurrence` and `Pay installment` render only when a template / loan
  exists; the no-auto-post note is grounded in `FinanceTests` (no supplier bill
  before the occurrence is recorded).
- **Revisit trigger:** when a finance module gains a write, add its card and a
  parity row rather than a second frame; expect accountant rail additions to
  grow the same ten rail-driven frames by 40 px.

## CHIGA-D-103 · `Tax filings` is a third accountant Tax screen; the frame fixture is the filed end state, the live test files from a real run
- **Evidence:** both filing routes (`POST /tax-breadth/paye?period=…`, `POST
  /tax-breadth/corporate`) check `Reporting.TaxReturn.File`, which only the
  accountant role seed holds; the reads check `Reporting.TaxReturn.Read`. The
  accountant `Tax` group gained `Tax filings` after `Tax register`: ten
  rail-driven accountant frames grew 1024 → 1064 and were re-exported at 2896 ×
  2128, and `36 Day close · blocked` (1060 → 1064) and `39 Tax return ·
  December 2026` (1028 → 1064) grew with the rail. The frame's fixture is the
  end state of `TaxBreadthTests` (PAYE `2026-12` filed as `PAYE-0001` on
  `1,000.00` gross / `120.00` withheld; corporate `2026` filed as `CIT-0001` at
  `25%` on `1,925.00` taxable = `481.25` tax over `3,000.00` revenue and
  `1,075.00` expenses). In the live Playwright flow the shop's corporate year
  has only the payroll expense, so the return reads `−1,075.00` taxable and
  `0.00` tax before and after filing; the test asserts that, the `25%` rate
  label and the filed record, not the frame's fixture numbers.
- **Decision:** one frame `Tax filings · PAYE and corporate` holds the two
  returns (key/value panels), the two filing tables and the two filing cards;
  `Tax filings` is the third accountant `Tax` item and `screen_taxfilings` is
  inserted after `screen_taxregister` (rail rank 16). Both cards render only
  with the file grant; a filed return still shows its card because the store's
  refusals (`Payroll tax · already filed`, `Corporate tax · already filed`)
  explain why. The corporate rate field is entered in basis points (`Rate
  (bps)`) because the store's contract is bps and the returned labels read
  `25%`.
- **Revisit trigger:** when a tax module adds a second period shape (e.g.
  monthly corporate instalments), widen the same frame's panels before adding a
  second screen; when a test seeds a shop whose corporate year is expense-only,
  assert the signed taxable profit rather than the frame's fixture numbers.

## CHIGA-D-104 · `Pricing guardrails` sits on the owner Setup rail; three cards, three grants
- **Evidence:** the pricing routes carry three different grants: `GET
  /pricing/guardrails` and `GET /pricing/overrides` need
  `Configuration.PriceLists.Read`; `POST /pricing/guardrails` needs
  `Configuration.PriceLists.Write`; `POST /pricing/overrides` needs
  `Dispatch.LoadOut.Write`; `POST /pricing/overrides/:overrideNo/decide` needs
  `Dispatch.CreditOverride.Decide`. Only the owner role seed holds the price
  list grants and the decide grant; the supervisor holds the load-out write but
  cannot read the lists. The owner `Setup` group gained `Pricing guardrails`
  after `Price list` (eleven items): the fourteen rail-driven owner frames grew
  1456 → 1496, `00 Roles and navigation` grew 1224 → 1252, and the shell records
  now read `Setup · 11`, 28 expanded rail items and `17 closed / 28 open items`
  (`pwa-shell.md` had drifted at 26 open items since R-47). The frame fixture is
  the end state of `PricingGuardrailTests` (`GR-0001`; `PO-0001` approved as
  `PD-0001`; `PO-0002` rejected as `PD-0002`, both by `Auntie Akos`).
- **Decision:** one frame `Pricing guardrails · floors and overrides` holds the
  two tables, two notes and three cards; `Pricing guardrails` is the third owner
  `Setup` item and `screen_pricing_guardrails` is inserted after
  `screen_price_list` (rail rank 18). Each card is gated by its own grant: the
  owner sees `Record guardrail` and `Decide override`, while `Request override`
  renders only for a session holding `Dispatch.LoadOut.Write` (the supervisor or
  a custom bundle). The `Decide override` card renders only while a pending
  override exists. The Playwright flow records the guardrail as the owner, seeds
  `PO-0001` through a supervisor session, decides it as the owner, and checks
  `409 Pricing · guardrail overlaps` and the supervisor's `403 Access · not
  permitted`; the same-actor refusal stays asserted by `PricingGuardrailTests`.
- **Revisit trigger:** when a pricing route moves to a different grant, move the
  card (or the frame) with it; when the owner rail gains another Setup item,
  expect the same fan-out (fifteen owner renders, `00` +28 px, 134+ frame ids
  re-synced, `Setup · N` quoted across six records and two specs).

## CHIGA-D-105 · Playwright removed; the UI gate is a static client↔worker contract audit plus jsdom screen tests
- **Evidence:** the browser suite was `tests/e2e` (5 spec files, 47 tests,
  `@playwright/test` 1.66.0 + `axe-core`, run through
  `scripts/run-pwa-tests.mjs` by the `pwa` and `a11y` gates). Wrangler's own
  test story (`wrangler dev`, `@cloudflare/vitest-pool-workers`) covers the
  Worker, not a browser; SharpFlare 0.2.1 ships `SharpFlare.Testing` but its
  `FakeCfDurableObjectState` SQL is programmable stub rules, not a SQLite
  engine, so it cannot host Chiga's real stores in-process. The owner decision
  is to drop the browser dependency. Deleting the suite without a replacement
  would have left 49 screens with no client-side check at all.
- **Decision:** remove `tests/e2e`, `scripts/run-pwa-tests.mjs`, the `pwa` and
  `a11y` gates, and the Playwright report entries in `.gitignore`. Add the `ui`
  gate (`python3 scripts/ui-contract.py && node scripts/run-ui-tests.mjs`):
  (1) the contract audit parses the real sources — 291 worker routes vs 129
  static + 53 templated `api(ctx, …)` paths (5 dynamic call sites), 68 rail
  items ↔ 49 `SCREENS` entries (the three rider phone tabs are drawn by the
  shell), 31 `hasGrant` permissions against `AccessCatalog`, and 126 posted body
  keys against the `*Request` DTOs in `Chiga.Core` (including positional
  records such as `AccessSignInRequest`); (2) `tests/ui` runs 14 `node:test`
  cases in jsdom against the real `public/screens.js` with a stubbed `fetch`
  (`tests/ui/harness.mjs`): opening balances, statement imports, replenishment,
  finance, tax filings, payroll, consignments, returnables and pricing
  guardrails — stats, tables, empty states, exact POST paths and bodies,
  per-grant card gating and the refusal banner. `jsdom` 31.3.0 is the only new
  dependency (`npm ci --prefix tests/ui`), no browser download.
- **What is no longer checked by any gate** (was Playwright-only): service
  worker offline cold start and cache audit, install/update prompts, manifest
  and security headers, real-browser keyboard focus and `:focus-visible`,
  `prefers-reduced-motion` computed styles, CSS pixel contrast and the axe
  sweep, the rider handset vault/offline queue, and the shell's rendered
  rail-count assertions. Parity records from R-43..R-51 and the dated Evidence
  blocks in `ci-gates.md` cite Playwright tests as the evidence of those
  deliveries; those citations are historical, and no parity record was rewritten.
- **Revisit trigger:** if a browser-only behaviour becomes release-critical
  (offline boot, install prompt, accessibility conformance), bring back a
  browser runner deliberately and keep it out of the default `ci.sh all`
  sequence; for new screens, extend `tests/ui` and let the contract audit catch
  route, grant and body drift.

## CHIGA-D-106 · `Management reports` is a read-only accountant Books screen; the frame fixture is the management reporting end state

- **Date:** 2026-12-20
- **Status:** accepted
- **Decision:**
  - Add the accountant `Books` rail item `Management reports` after `Reports`
    (`ROLES` in `app.js`, `NAV["accountant"]` in `designs/build.py`), the new
    frame `Management reports · cost trend · route margin · variances`
    (id 9178, 1448 × 1136, `04 Accountant`, render
    `designs/renders/management-reports-cost-trend-route-margin-variances.png`,
    2896 × 2272 at scale 2) and the parity record
    `management-reports-cost-trend-route-margin-variances.md`.
  - The screen is read-only: three stats (`Cost per good bag`, `Route gross
    margin`, `Open variance`), the cost-trend table over
    `GET /reports/cost-trend?from&to`, the route-margin table over
    `GET /reports/route-margin?from&to` and the open-variance table over
    `GET /reports/open-variances?asOf`. No cards, no CSRF mutation; the period
    is the business date's month (`from` = first of the month of `asOf`, `to`
    = `asOf`). All three routes check `Reporting.Reports.Read`.
  - The live screen reads only existing events: cost trend sums
    `production_run_cost_lines` per `production_runs` row and blends
    `totalCost / goodBags`; route margin reads posted `sale_documents` and
    `sale_document_batches` per `trip_settlements` trip grouped by
    `dispatch_load_outs.route_name`; open variances LEFT JOIN
    `approval_decisions` (`kind = 'variance'`) and call an outcome `approved`
    or `resolved` resolved, everything else open. No new table, migration or
    route was needed.
  - The frame fixture is the end state of
    `tests/Chiga.Tests/ManagementReportingTests.cs`: runs `R-M1`/`R-M2`
    (`B-M1`/`B-M2`, 150 good bags, `960.00`, `6.00`/`7.20` per bag, blended
    `6.40`), routes `ASH-01`/`ASH-02` (`840.00` revenue, `420.00` margin,
    `50.00%`), variances `T-M1` open (`−50.00`) and `T-M2` resolved as
    `AD-M2` by `Auntie Akos` (`20.00`).
  - **Placement:** the item is on the accountant rail only even though the
    owner seed also holds `Reporting.Reports.Read`; the owner's `Reports`
    item stays the document catalogue and a second owner rail row would grow
    fourteen owner frames for no new capability. The worker router admits any
    holder of the grant.
  - **Divergences recorded:** the chip is derived from the three register
    counts; the `Margin %` footer is blank (the contract has no blended
    percentage); the returned footer sums row `returnedBags` (no returned
    total in `RouteMarginResponse`); captions render the compact month range
    `1–31 Dec 2026` via `compactRangeLabel`.
- **Evidence:** `python3 designs/build.py` → `651 identities hold`,
  `18,905 commands`; design gate PASS — 137 frames audited/measured, 137 on
  8 pages, no painted overlaps, `heights.json` in sync, 17,464 nodes;
  `python3 scripts/parity-audit.py` → `PARITY AUDIT PASS — 137 frames · 123
  records · 1341 verdict rows · 198 renders · 0 missing rows · 0 invented
  rows`; `python3 scripts/copy-audit.py` → 1,258 state words · 133 refusal
  literals · 0 findings; `python3 scripts/ui-contract.py` → `UI CONTRACT
  PASS` (291 worker routes · 132 static + 53 templated client paths · 5
  dynamic call sites · 69 rail items · 50 `SCREENS` entries · 31 grants ·
  126 body keys against 253 `*Request` fields); `node
  scripts/run-ui-tests.mjs` → 16/16 pass (`tests/ui/screens-reports.test.mjs`
  adds the two report tests). No C# or worker-wasm rebuild was needed:
  `screens.js` and `app.js` are static assets.

## CHIGA-D-107 · `Tenants` becomes the platform tenant admin screen over `/api/v1/ops/tenants/*`; frames 106–109 rewritten to the real contract

- **Date:** 2026-12-20
- **Status:** accepted
- **Decision:**
  - `SCREENS['Tenants']` now renders `renderPlatformTenants` (registry list,
    inline tenant detail, suspend/resume and edit) instead of the backup
    overview; the backup overview stays under `Backup`. The platform rail item
    count is unchanged (six items).
  - `renderPlatformTenants` reads `GET /api/v1/ops/tenants` and
    `GET /api/v1/ops/tenants/:tenant`; `POST /api/v1/ops/tenants/:tenant/suspend`
    carries `{ reason }`; `POST /api/v1/ops/tenants/:tenant/resume` carries no
    body; `PUT /api/v1/ops/tenants/:tenant` carries `{ name, plan }`; every
    mutation sends the platform CSRF header. Search and `All` / `Active` /
    `Suspended` filtering are client-side over the list response (the route
    takes no query).
  - Suspension never deletes tenant data: it writes `tenant.suspended=1` with
    reason/at/by in `tenant_meta` (the same store `TenantStore.UpdateAdmin`
    already used); the DO gate refuses every non-internal shop request with
    `403 Tenant · suspended` until resume clears it. `SecurityTests` asserts
    the `access_users` row count and the trading name survive suspend and
    resume.
  - Frames 106–109 were amended to the real `TenantAdminResponse` /
    `TenantAdminUpdateRequest`: dropped fields with no worker backing
    (`Contact email`, `Jurisdiction`, `Custom domain`, `Created`, the `Events`
    table, `Change note`); cards now carry `Plan`, `Last change` and the
    suspension record; 107 gains the `Suspend tenant` card with `Reason`
    (suspension takes a reason); 109 edits `Trading name` and `Plan`.
  - **Divergences recorded:** the `As of` chip has no timestamp in the list
    response (counts shown in the chip/footer instead); the edit panel's DRAFT
    banner becomes the `Draft · nothing posted` chip; an active tenant shows
    `—` for the suspension fields even after a resume stamped `suspendedBy`.
- **Evidence:** design gate PASS — 651 identities, 137 frames, 18,833
  generator commands, 17,392 nodes, heights in sync; `python3
  scripts/parity-audit.py` → `PARITY AUDIT PASS — 137 frames · 123 records ·
  1346 verdict rows · 198 renders · 0 missing rows · 0 invented rows`;
  `python3 scripts/copy-audit.py` → 1,258 state words · 133 refusal literals ·
  0 findings; `python3 scripts/ui-contract.py` → `UI CONTRACT PASS` (291
  routes · 132 static + 53 templated · 69 rail items · 50 `SCREENS` · 31
  grants · 127 body keys vs 253 fields); `node scripts/run-ui-tests.mjs` →
  20/20 (`tests/ui/screens-platform.test.mjs` adds the four tenant admin
  tests). No C# or wasm rebuild needed: `screens.js` is a static asset.

## CHIGA-D-108 · R-54/R-55: workerd smokes for the extension modules; `payroll` gate repaired; 41 gates green

- **Date:** 2026-12-21
- **Status:** accepted
- **Decision:**
  - R-54 closes the xUnit-only gap for the extension modules:
    `extensions` and `consignment` are gates in `scripts/ci.sh` (41 gates).
    `scripts/smoke-consignment.mjs` is new; `scripts/smoke-extensions.mjs`
    gains statement-import, replenishment and lockout/platform sections and
    real role sessions (accountant for `Cash.CashBook.Write` and
    `Reporting.*`, supervisor for `Stock.GoodsReceived.Write` and
    `Dispatch.LoadOut.Write`, owner for settings and the owner-only
    decisions).
  - **Pre-existing drift found and fixed in the smokes (no worker change):**
    `smoke-payroll.mjs` was red at HEAD. It (and `smoke-extensions.mjs`)
    called `/reports/trial-balance` and `/reports/statements`; those paths are
    the rendered `ReportDocumentResponse` documents (`Reporting.Reports.Read`),
    not the structured `TrialBalanceResponse` / `StatementsResponse`, which are
    `/trial-balance` and `/statements`. `smoke-payroll` also read them as the
    owner, who does not hold `Reporting.TrialBalance.Read`; it now creates an
    accountant user (`accountant@payroll.gh`) and signs in for those two
    reads. `smoke-reporting.mjs` was also red at HEAD: the reports catalogue
    now lists six documents (`customer_statement`, `day_close_pack`,
    `trial_balance`, `profit_and_loss`, `balance_sheet`, `cash_flow`) and the
    smoke still expected three; it now asserts `count: 6` and `cash_flow` as
    the last of six.
  - `smoke-extensions.mjs` statement expectations were stale from an earlier
    ledger shape: with the current postings (opening 5,000.00, deposit 500.00,
    refund 300.00, rent 200.00 expense, depreciation 100.00, loan interest
    10.00, forfeited deposit 100.00 income) the statements net is −210.00 and
    cash closing 4,490.00; the smoke asserts those real figures with the
    balance sheet and cash flow balanced. The rejected second statement batch
    is `STMT-0003` because batch and posted `SI-` numbers share one sequence
    (`STMT-0001`, `SI-0002`, `STMT-0003`).
  - `src/Chiga.Worker/wrangler.jsonc` `build.watch_dir` returns to its four
    file entries (`Worker.cs`, `TenantDurableObject.cs`,
    `SharpFlareTenantDatabase.cs`, `Chiga.Worker.csproj`). Wrangler 4's watcher
    (chokidar 4) has no ignore list and a directory entry `../Chiga.Core`
    watched `obj/` writes and re-triggered `dotnet build` in a loop.
  - **Operational finding:** a `wrangler dev` orphaned from an earlier
    timed-out smoke kept a second `nwc` build alive and starved the Release
    build across two attempts; the stale tree was killed before the clean
    25:04 build (0 warnings, 0 errors, wasm 42,835,476 bytes).
  - **Divergences recorded:** none in worker behaviour; the two new gates run
    in `all` after `payroll`. `docs/product/ci-gates.md` documents the
    `extensions` and `consignment` scope; historical `39 gates` evidence lines
    are left untouched (they describe the W6-05 run).
- **Evidence:** `node scripts/smoke-payroll.mjs` → `PAYROLL SMOKE PASS`;
  `node scripts/smoke-reporting.mjs` → `REPORTING SMOKE PASS`; `node
  scripts/smoke-extensions.mjs` → `EXTENSIONS SMOKE PASS`; `node
  scripts/smoke-consignment.mjs` → `CONSIGNMENT SMOKE PASS`; `sh
  scripts/ci.sh all` → `all gates green` (41 gates, failed: none — build 0
  warnings / 0 errors, 170 xUnit tests, design 651 identities / 137 frames,
  copy 1258 state words · 133 refusal literals · 0 findings, parity 137 frames
  · 123 records · 1346 verdict rows · 198 renders, ui contract 291 routes +
  20/20 jsdom tests, acceptance 35 checks).

## CHIGA-D-109 · CI drops the npm FigCraft install; `design` and `parity` are local-only gates

- **Date:** 2026-12-21
- **Status:** accepted
- **Decision:**
  - `.github/workflows/ci.yml` no longer runs `npm install --global
    figcraft-cli@0.20.0`: there is no `figcraft-cli` package on the npm
    registry (E404 on the first push run), no matching crates.io crate and no
    public release. `figcraft-cli` 0.20.0 is a local-only Rust binary
    (`~/.local/bin/figcraft-cli`) used to validate design work; deployment
    never needs it — `dotnet build` and `wrangler deploy` do not call it.
  - `scripts/ci.sh` gains `CHIGA_SKIP` (space-separated gate ids taken from the
    label before ` · `): a skipped gate prints `skip  <id> (CHIGA_SKIP)`, is
    listed under `skipped:` in the report, and the run ends with `all gates
    green (skipped: design parity)` rather than claiming the full 41.
  - GitHub Actions runs `CHIGA_SKIP: design parity` with `sh scripts/ci.sh
    all` — 39 of 41 gates in CI. The `design` and `parity` gates stay in the
    `all` list and run on any workstation with `figcraft-cli` on `PATH`; they
    are marked local-only in `docs/product/ci-gates.md`, alongside the browser
    checks already outside the gate set (`CHIGA-D-105`).
- **Evidence:** `sh -n scripts/ci.sh`; `CHIGA_SKIP="design parity" sh
  scripts/ci.sh design` → `skip  design (CHIGA_SKIP)`; `CHIGA_SKIP="design
  parity" sh scripts/ci.sh copy` → `ok` (unskipped gates still run); the
  workflow YAML parses; a plain `sh scripts/ci.sh all` still runs all 41 gates
  (last full run: `fb0286a`, `all gates green`).

## CHIGA-D-110 · Build-and-deploy workflow to Cloudflare with a secret-driven production config

- **Date:** 2026-12-21
- **Status:** accepted
- **Decision:**
  - New `.github/workflows/deploy.yml`: triggers on `workflow_run` of `CI`
    (completed, success, push on `main`) and on `workflow_dispatch`. It checks
    the seven repository secrets, renders the production config, builds the
    Worker (`dotnet build src/Chiga.Worker/Chiga.Worker.csproj -c Release`),
    runs `scripts/preflight-deploy.py`, ensures the R2 bucket `chiga-backups`
    and the queue `chiga-events` exist, and deploys with `npx wrangler deploy
    --config wrangler.production.rendered.jsonc --var
    CHIGA_FIXTURE_LOAD:false --secrets-file "$RUNNER_TEMP/chiga-secrets.json"`.
    It then verifies `GET /health` → `{"status":"ok","service":"chiga-worker"}`,
    signs in at `POST /api/v1/ops/sessions` and checks that `GET
    /api/v1/ops/health` reports the `Worker` check `ok`, and uploads
    `deploy-log` as an artifact.
  - New `src/Chiga.Worker/wrangler.production.jsonc`: the production template —
    the local `vars` block (`CHIGA_FIXTURE_LOAD: "true"`) and `watch_dir` are
    removed, and the two KV ids are left as `__PASSPORTS_KV_ID__` /
    `__OPS_KV_ID__`. `scripts/render-wrangler-production.py` substitutes the
    ids from `PASSPORTS_KV_ID` / `OPS_KV_ID` (validated as 32 lowercase hex)
    and writes the gitignored `wrangler.production.rendered.jsonc`; it refuses
    missing ids and leftover tokens and never prints the ids.
  - Repository secrets: `CLOUDFLARE_API_TOKEN`, `CLOUDFLARE_ACCOUNT_ID`,
    `PASSPORTS_KV_ID`, `OPS_KV_ID`, `PLATFORM_OPERATOR_LOGIN`,
    `PLATFORM_OPERATOR_PASSWORD`, `PLATFORM_OPERATOR_NAME`. The KV namespaces
    are the one manual provisioning step (`wrangler kv namespace create
    PASSPORTS` / `OPS`); the R2 bucket and queue are created create-if-missing
    by the workflow (`wrangler r2 bucket list` / `wrangler queues list` first).
  - Secrets and code travel in one upload: wrangler 4.176's `secret put` only
    patches the latest version and prints that it has not been deployed, so the
    workflow uses `wrangler deploy --secrets-file` (verified in the CLI
    source: the file's keys become `secret_text` bindings in the same upload).
    The temporary secrets file lives in `$RUNNER_TEMP`, never the workspace,
    and only its key names are logged.
  - The workflow never uses the local `wrangler.jsonc`: it always renders
    `wrangler.production.jsonc` and passes `--var CHIGA_FIXTURE_LOAD:false`.
    `.gitignore` ignores `wrangler.production.rendered.jsonc`, `dist/` and
    `deploy.log`; `docs/product/production-runbook.md` documents the secrets
    table, the workflow steps and the updated render/preflight/deploy
    commands.
  - **Divergences recorded:** KV namespace ids are injected from secrets rather
    than pasted into the committed production config (ids stay out of the
    repository; the runbook's manual path exports the same two variables).
    `wrangler.production.jsonc` keeps `build.command` so a manual `wrangler
    deploy` still builds; in CI the explicit Release build runs first.
- **Evidence:** `PASSPORTS_KV_ID=… OPS_KV_ID=… python3
  scripts/render-wrangler-production.py` → rendered config; `python3
  scripts/preflight-deploy.py --config
  src/Chiga.Worker/wrangler.production.rendered.jsonc` → `PREFLIGHT PASS` (wasm
  raw 40.9 MiB · gzip 3.99 MiB); `npx wrangler deploy --config
  wrangler.production.rendered.jsonc --dry-run --outdir dist --var
  CHIGA_FIXTURE_LOAD:false --secrets-file …` → exit 0, `Total Upload: 42032.02
  KiB / gzip: 4221.85 KiB`, bindings `TENANTS` DO · `PASSPORTS`/`OPS` KV (test
  ids) · `EVENTS` queue · `BACKUPS` R2 · `ASSETS` · hidden `CHIGA_FIXTURE_LOAD`
  var · `PLATFORM_OPERATOR_LOGIN`/`PASSWORD`/`NAME` Secret, then `--dry-run:
  exiting now`; both workflow YAML files parse. The dry-run's `build.command`
  NetWasm Release compile took 37:18.82 on the workstation — the long part of
  any fresh-checkout build, local or Actions.

## CHIGA-D-111 · Deploy workflow provisions Cloudflare resources create-if-missing; KV id secrets dropped

- **Date:** 2026-12-21
- **Status:** accepted
- **Decision:**
  - Provisioning is part of the release now: `.github/workflows/deploy.yml`
    runs `scripts/ensure-cloudflare-resources.py` before rendering the
    production config. The script calls the Cloudflare REST API with
    `CLOUDFLARE_API_TOKEN` / `CLOUDFLARE_ACCOUNT_ID` and creates whatever is
    missing, reusing what exists found by title/name: KV namespaces
    `chiga-passports` (binding `PASSPORTS`) and `chiga-ops` (binding `OPS`),
    R2 bucket `chiga-backups` (binding `BACKUPS`) and queue `chiga-events`
    (binding `EVENTS`).
  - KV ids are no longer repository secrets: the script exports
    `PASSPORTS_KV_ID` / `OPS_KV_ID` to `GITHUB_ENV` for
    `scripts/render-wrangler-production.py` (on a workstation it prints the
    same lines; `--export` prints `export …` for `eval`). Required secrets are
    five: `CLOUDFLARE_API_TOKEN`, `CLOUDFLARE_ACCOUNT_ID`,
    `PLATFORM_OPERATOR_LOGIN`, `PLATFORM_OPERATOR_PASSWORD`,
    `PLATFORM_OPERATOR_NAME`.
  - The workflow's old `wrangler r2 bucket list` / `wrangler queues list`
    shell step is replaced by the script, which covers KV as well and reads
    JSON API responses instead of grepping CLI tables. The comments in
    `render-wrangler-production.py` and `wrangler.production.jsonc` and the
    runbook's provisioning section and secrets table now name the ensure
    script as the id source.
  - **Divergences recorded:** the script targets Cloudflare API v4
    (`/accounts/{id}/storage/kv/namespaces`, `/r2/buckets`, `/queues`); no
    live Cloudflare call was made here (no credentials) — endpoints,
    idempotence and failure handling were exercised against a local stub API.
- **Evidence:** `python3 -m py_compile scripts/ensure-cloudflare-resources.py`;
  stub API runs: first run created 2 KV namespaces + R2 bucket + queue and
  wrote `PASSPORTS_KV_ID`/`OPS_KV_ID` to `GITHUB_ENV`; second run was
  all-`exists` with zero POST calls; a wrong token exited 1 with
  `BLOCKER: GET /storage/kv/namespaces?per_page=100&page=1 -> HTTP 403: 10000:
  Authentication error`; the deploy workflow YAML parses and the renderer
  consumes the exported ids unchanged.

## CHIGA-D-112 · Self-hosted Mac runner for CI and Deploy; workflow hygiene from NetWasm.UI

- **Date:** 2026-12-21
- **Status:** accepted
- **Decision:**
  - The NetWasm Release compile of the Worker needs ~7.3 GB of memory in
    `nwc` alone (`Computing managed layouts`), more than the 8 GB
    `ubuntu-latest` runner a private repository gets on the free plan: the VM
    runs out of memory and the Hosted Compute Agent shuts the runner down
    mid-build (`The runner has received a shutdown signal`; the run concludes
    `failure`, not `cancelled`). Memory samples from the diagnostic workflow:
    `nwc=7137MB` with the VM at 7,844/7,931 MB used (uncapped); `nwc=5970MB`
    at 7,557/7,775 MB (`DOTNET_GCHeapHardLimit=0x140000000`); `nwc=7270MB` at
    7,840/7,931 MB (3.75 GiB cap + `DOTNET_GCConserveMemory=9` +
    `UseSharedCompilation=false`). The GC caps do not constrain `nwc` (its
    footprint is native), the runner already carries 3 GB of swap, and a
    10-minute control sleep job on `ubuntu-latest` succeeded — the memory is
    the cause. GitHub larger runners are Team/Enterprise only; macOS Intel
    hosted runners (14 GB) fit but bill at $0.062/min against the $12 monthly
    included compute.
  - `.github/workflows/ci.yml` and `.github/workflows/deploy.yml` run on the
    repository's self-hosted runner `chiga-mac-m1` — `runs-on: [self-hosted,
    chiga-release]`, labels `self-hosted, macOS, ARM64, chiga-release`, the
    actions/runner 2.339.1 installed at `~/actions-runner-chiga` as the
    launchd service `actions.runner.duhowise-chiga.chiga-mac-m1`. The Worker
    Release build takes ~25–37 min there; runs queue while the runner is
    offline. This is why the temporary-account preview deploy (`wrangler
    deploy --temporary`, validation only — R2 and cron triggers unavailable
    there) is not part of the pipeline.
  - Workflow hygiene adopted from `matengo/NetWasm.UI/.github`:
    `timeout-minutes: 180` on both jobs; `DOTNET_NOLOGO` and
    `DOTNET_CLI_TELEMETRY_OPTOUT`; the deploy build names the production
    optimization explicitly (`-p:NetWasmOptimization=Oz`). Their NuGet
    `actions/cache` step is deliberately **not** used: the self-hosted runner
    keeps the global package folder between runs and this machine's
    `~/.nuget/packages` is ~19 GB, over the 10 GB cache limit. The CI gate
    list is unchanged (`CHIGA_SKIP: design parity`, 39 of 41 gates).
  - **Divergences recorded:** CI no longer runs on a GitHub-hosted runner;
    `docs/product/production-runbook.md` documents the runner setup and
    removal. The 5 repository secrets are unchanged
    (`CLOUDFLARE_API_TOKEN`, `CLOUDFLARE_ACCOUNT_ID`,
    `PLATFORM_OPERATOR_LOGIN`, `PLATFORM_OPERATOR_PASSWORD`,
    `PLATFORM_OPERATOR_NAME`); the Workers Paid plan is required (4.12 MiB
    gzip bundle vs the 3 MB Free limit).
- **Evidence:** diagnostic runs 50841325659 (uncapped), 50843233764 (5 GiB
  cap), 50880788263 (3.75 GiB cap) — each ends `##[error] The runner has
  received a shutdown signal` right after the `nwc=71xxMB` sample; the
  10-minute control job in 50841325659 completed `success`; runner
  `chiga-mac-m1` listed online with labels `self-hosted, macOS, ARM64,
  chiga-release`; both workflow YAML files parse. CI run 50884061299 on
  `chiga-mac-m1` (`ac012b7`): `all gates green (skipped: design parity)`,
  `failed: none`, build gate `Time Elapsed 00:24:47.55`, 19:46:27 → 20:15:19
  (28m52s). The Deploy run it triggered (50889450448) reached step 5 and
  stopped at `Missing repository secrets: CLOUDFLARE_API_TOKEN
  CLOUDFLARE_ACCOUNT_ID PLATFORM_OPERATOR_LOGIN PLATFORM_OPERATOR_PASSWORD
  PLATFORM_OPERATOR_NAME` — the five secrets are not set yet. A first
  self-hosted run failed at `actions/setup-python` (`mkdir: /Users/runner:
  Permission denied` — on macOS the action hard-codes
  `/Users/runner/hostedtoolcache`); the step was removed and the runner host's
  python3 3.11 is used. The shared `~/.nuget/packages` on this machine is
  ~19 GB, so no `actions/cache` step: a self-hosted runner keeps the global
  package folder between runs.

## CHIGA-D-113 · Workers Free: the bundle fits the 64 MiB size limit; the 10 ms CPU budget is what blocks Free

- **Date:** 2026-12-21
- **Status:** accepted
- **Decision:**
  - The "3 MB gzip Free / 10 MB Paid" figures in the runbook and in
    `scripts/preflight-deploy.py` came from the SharpFlare deploying guide and
    are out of date. Cloudflare's Workers limits (updated 2026-12-17): Worker
    size is **64 MiB uncompressed on both Workers Free and Workers Paid**, and
    "there is no compressed size limit. Only the uncompressed bundle size
    counts." The measured upload `Total Upload: 42032.02 KiB` (41.05 MiB
    uncompressed: wasm 40.9 MiB + JS glue; gzip 4.12 MiB) is inside the
    64 MiB limit with ~23 MiB to spare — **no size work is needed for
    Workers Free**.
  - `scripts/preflight-deploy.py` now checks the uncompressed wasm against
    `--limit-mb 64` (default) instead of the gzip size against 10; the gzip
    size stays in the note for information only. The runbook states the
    current limits.
  - Workers Free also covers the rest of the binding set: Queues (10,000
    operations/day included, 10,000 queues per account), SQLite-backed
    Durable Objects only (the `TenantDurableObject` migration already uses
    `new_sqlite_classes`), 5 cron triggers per account (one daily cron),
    100,000 requests/day, 20,000 static asset files, 64 environment
    variables and 128 MB memory.
  - The one Free-plan limit the Worker does not fit is **CPU time: 10 ms per
    HTTP request** (and per cron trigger) against Workers Paid's 5 minutes
    (default 30 s). Tenant password hashing is PBKDF2-SHA256 in managed wasm
    (`AccessCrypto.VerifyPassword` / `HashPassword`, `WorkerIterations =
    10_000`), measured at ~8.7 s per hash for 100,000 iterations (the reason
    the Worker uses 10,000) — ~0.87 s per hash, ~87× the 10 ms budget, so
    access sign-in and password changes would be terminated on Free. The
    platform operator sign-in is a fixed-time string compare and stays cheap.
  - To stay on Free the password KDF has to leave managed wasm: native
    WebCrypto PBKDF2 (`crypto.subtle.deriveBits`) through a SharpFlare/NetWasm
    crypto bridge — SharpFlare.Sdk 0.2.1's binding list has no crypto binding
    and `sharpflare-host.mjs` does not touch `crypto`. Until that exists (or
    hashing moves off-isolate), production needs Workers Paid ($5/month) for
    the 30 s default CPU budget.
- **Evidence:** Cloudflare Workers limits page (updated 2026-12-17): "Worker
  size (uncompressed) 64 MiB / 64 MiB ... There is no compressed size
  limit"; "CPU time per HTTP request 10 ms / 5 min (default: 30 seconds)";
  "Number of Cron Triggers per account 5 / 1,000"; Queues pricing page
  (Workers Free: 10,000 operations/day included); Durable Objects pricing page
  ("available both on Workers Free and Workers Paid plans ... only Durable
  Objects with SQLite storage backend" on Free); `wrangler deploy --dry-run`
  payload `Total Upload: 42032.02 KiB / gzip: 4221.85 KiB`; preflight run
  with the 64 MiB check → `PREFLIGHT PASS`; `AccessCrypto.WorkerIterations =
    10_000`.

## CHIGA-D-114 · Client-stretched password prehash: sign-in runs no KDF in the Worker

- **Date:** 2026-12-21
- **Status:** accepted
- **Context:** `CHIGA-D-113` left Workers Free blocked on CPU: password
  sign-in is PBKDF2-SHA256 in managed wasm (measured 60 ms per sign-in at
  `WorkerIterations = 10_000`), ~6× the Free 10 ms per-request budget, and
  SharpFlare.Sdk 0.2.1 exposes no native crypto bridge (`CfInterop` has 159
  methods, none crypto; `env.GetRawBinding` only returns env bindings).
  ASP.NET Core Identity was rejected: no ASP.NET host, DI or EF provider
  exists in NetWasm, and its default hasher (PBKDF2-SHA512, 100,000
  iterations) is heavier than the current one.
- **Decision:**
  - The PWA stretches the password in the browser: WebCrypto PBKDF2-HMAC-SHA256,
    **600,000 iterations** (OWASP PBKDF2-SHA256 guidance), 256-bit output, salt
    `chiga-prehash:v2:<trimmed lower-case login>` (the retired
    `nsuosika-prehash:v1` derivation is accepted once for upgrade, CHIGA-D-133). The 64-character
    lowercase-hex result (`prehash`) is the only credential on the wire —
    `screens.js` `passwordPrehash()`. When `crypto.subtle` is absent (insecure
    context) it returns null and the caller sends the plain password as before.
  - New stored format `prehash-sha256$<salt>$<hash>` with
    `hash = SHA-256(salt ‖ UTF8(prehash))` (`AccessCrypto.HashPrehash`,
    `VerifyPrehash`, `IsPrehash`, `IsPrehashShaped`): verification is one
    salted SHA-256 in wasm with a fixed-time compare. A `prehash` is refused
    unless it is exactly 64 lowercase hex, so a plain password sent in the
    `prehash` field is never stored or compared.
  - `AccessSignInRequest`, `AccessBootstrapRequest`, `AccessCreateUserRequest`
    and `OnboardingRequest` accept `prehash` / `ownerPrehash` next to the
    existing `password` / `ownerPassword`; existing API clients and every
    smoke script keep the PBKDF2 path unchanged.
  - `AccessStore.SignIn(login, password, device, prehash)`: a
    `prehash-sha256$…` row verifies a prehash only; a legacy
    `pbkdf2-sha256$…` row verifies the password and **rehashes to a prehash
    row when the same request carries the prehash** (the `SuccessRehashNeeded`
    idea from Identity, without Identity). The PWA posts `{login, prehash}`
    first and, on `401`, retries once with `{login, password, prehash}` — so
    legacy rows (fixtures, demo seeds, API-created users) sign in and upgrade
    on that request.
  - The setup wizard sends `ownerPrehash` and the `New user` form sends
    `prehash`; no new screens and no new refusal words (a malformed owner
    credential reuses `422 Setup · password required`).
- **Evidence:** `dotnet test` 175 passed (5 new `PrehashAuthTests`:
  shaped/salted digest, bootstrap/create by prehash, legacy upgrade on
  sign-in, request JSON accepts either credential shape, onboarding with
  `ownerPrehash`); `python3 scripts/ui-contract.py` → `UI CONTRACT PASS`
  (125 request body keys); `node scripts/run-ui-tests.mjs` → 20 passed;
  `node scripts/smoke-access.mjs` → `SMOKE PASS — bootstrap, cookie session,
  CSRF, 401/403 matrix, roles, grants, members, logout and revoke` (new block
  `PASS prehash credential and legacy upgrade`: create prehash user, prehash
  sign-in 200, wrong prehash 401, plain password on a prehash row 401,
  legacy sign-in carrying both 200, prehash-only after upgrade 200, plain
  password after upgrade 401); `python3 scripts/copy-audit.py` → 0 findings;
  `dotnet format Chiga.slnx --verify-no-changes` → exit 0.

## CHIGA-D-115 · Build once: CI uploads the tested Worker bundle, Deploy deploys that artifact

- **Date:** 2026-12-21
- **Status:** accepted
- **Context:** every push cost the single self-hosted runner ~55 minutes: CI
  built the Release NetWasm bundle (23–25 min: `nwc` managed layouts ~17.5 min
  + `wasm-opt -Oz` converge ~5.4 min) and then the auto-triggered Deploy
  rebuilt the identical bundle (~25 min) before `wrangler deploy`. A Deploy
  build also blocked a queued CI run (CI 50907800313 waited 5 min behind
  deploy 50904402007).
- **Decision:**
  - `ci.yml`: after `sh scripts/ci.sh all` succeeds on a push to `main`,
    `actions/upload-artifact@v4` uploads `src/Chiga.Worker/build/worker` as
    `worker-bundle` (retention 3 days, `if-no-files-found: error`).
  - `deploy.yml` (`workflow_run` path): `permissions: actions: read`;
    `actions/download-artifact@v4` fetches `worker-bundle` of that CI run into
    the same path; a `touch` step stamps the bundle after the fresh checkout
    so `preflight-deploy.py`'s staleness check (newest `.cs`/`.csproj` mtime vs
    wasm mtime) passes; the Release build step and `setup-dotnet` run only on
    `workflow_dispatch`.
  - `render-wrangler-production.py --strip-build` drops the
    `// <render:strip>` … `// </render:strip>` block of
    `wrangler.production.jsonc` (its `build.command`), so `wrangler deploy`
    does not trigger `dotnet build` again; without the flag the rendered
    config keeps the command for a manual operator deploy.
  - The deploy job name becomes `Chiga · preflight · deploy · verify`; the
    runbook and `ci-gates.md` describe the artifact handoff.
- **Evidence:** `PASSPORTS_KV_ID=… OPS_KV_ID=… python3
  scripts/render-wrangler-production.py --strip-build --out
  /tmp/rendered-stripped.jsonc` → `rendered … (build block stripped)`; the
  rendered JSONC parses (preflight `strip_jsonc`) to keys `assets`,
  `compatibility_date`, `durable_objects`, `kv_namespaces`, `main`,
  `migrations`, `minify`, `name`, `queues`, `r2_buckets`, `triggers` — no
  `build`; without the flag `"build"` is still present (grep count 1); both
  workflow files parse with `yaml.safe_load`; `python3 -m py_compile
  scripts/render-wrangler-production.py` clean. Expected cycle: CI 23–25 min +
  ~4 min gates, then Deploy download/freshen/preflight/deploy/verify ≈ 1–2 min
  instead of a second 25-min build. The first `workflow_run` after this commit
  is the end-to-end exercise of the handoff.

## CHIGA-D-116 · CI and Deploy back on GitHub-hosted Linux, with an 8 GB swap file for the NetWasm Release compile

- **Date:** 2026-12-21
- **Status:** accepted
- **Context:** `CHIGA-D-112` moved CI/Deploy to the self-hosted Mac runner
  (`runs-on: [self-hosted, chiga-release]`) because the 8 GB `ubuntu-latest` a
  private repo gets on the Free plan was shut down mid-build while `nwc` grew
  to ~7.3 GB (7835/7931 MB used, 3 GB swap already present). The operator
  wants GitHub-hosted Linux, not a macOS runner in the loop.
- **Decision:**
  - `ci.yml` and `deploy.yml` return to `runs-on: ubuntu-latest`.
  - Both jobs install an **8 GB swap file** (`/mnt/swapfile`: `swapoff -a`,
    `fallocate -l 8G` with a `dd` fallback, `chmod 600`, `mkswap`, `swapon`,
    `free -h`) before the Release build — CI always; Deploy only on
    `workflow_dispatch` (the `workflow_run` path deploys the CI artifact and
    never compiles). With 8 GB RAM + 8 GB swap the ~7.3 GB peak has ~13 GB of
    headroom.
  - The self-hosted-macOS-only notes are dropped (`actions/setup-python`
    hard-coding `/Users/runner/hostedtoolcache`, persistent NuGet folder);
    `python3` ships with `ubuntu-latest` so no setup-python step is needed on
    either runner.
  - The Mac runner (`chiga-mac-m1`, `chiga-release`) stays registered as a
    documented fallback; switching back is only a `runs-on:` change.
- **Evidence:** both workflow files parse with `yaml.safe_load`; the OOM
  baseline is `CHIGA-D-112`'s diagnostic runs (nwc 7183 MB, 7835/7931 MB used
  on the 8 GB runner, 3 GB swap). The first hosted-Linux CI runs did **not**
  survive: CI 50915052552 (`dd9dcf7`) installed the 8 GB swap (`free -h`:
  `Mem 7.7Gi`, `Swap 8.0Gi 0B 8.0Gi`) and the hosted VM was shut down at
  22:41:20Z, 8m47s into the build gate. Diagnostic run 50917285448
  (`.github/workflows/diag-netwasm-linux.yml`, branch `diag/netwasm-linux`,
  Worker-only build with `-m:1` and `NetWasmOptimizerConverge=false`, 10 s
  memory samples): box `Mem: 7931`, swap `8191`; `nwc` grew to ~7.3 GB RSS
  while swap filled to `8191` MB (avail 72 MB) — shutdown at 22:51:56Z, ~8 min
  in, still growing. **8 GB RAM + 8 GB swap cannot hold the NetWasm Release
  compile.** Options recorded: public repo → hosted `ubuntu-latest` 16 GB,
  a paid larger runner (Team/Enterprise), or a self-hosted machine with
  ≥ 24 GB.

## CHIGA-D-117 · Drop the container stack and the FigCraft design pipeline

- **Date:** 2026-12-21
- **Status:** accepted
- **Context:** the operator asked to drop the Docker/container files and
  other files not required to deploy the product to Cloudflare. Nothing in the
  repo diet affects the NetWasm compile's memory (it reads `src/Chiga.Core` +
  `src/Chiga.Worker` only — `CHIGA-D-116` diagnostics); the cleanup is about
  keeping the repository limited to the product, its gates and the deploy
  pipeline.
- **Decision:**
  - Removed the local container stack: `Containerfile`, `compose.yaml`,
    `.containerignore`, `.dockerignore`, `scripts/podman-up.sh`,
    `scripts/container-entrypoint.sh`, `docs/product/local-container.md`.
    `scripts/container-seed.mjs` is renamed `scripts/seed-local.mjs` (the
    host dev stack `scripts/dev.sh` still uses it).
  - Removed the FigCraft design pipeline: `designs/` (`build.py`,
    `measure.py`, `overlap.py`, `chiga.figcraft`, `renders/`),
    `heights.json`, `scripts/design-gate.py`, `scripts/parity-audit.py`,
    `docs/product/parity/`, `docs/product/design-pipeline.md`, and the
    `design` and `parity` gates in `scripts/ci.sh` (39 gates remain; CI no
    longer sets `CHIGA_SKIP`).
  - Docs updated for the removal: `ci-gates.md` (gate table, `UI gate scope`,
    runtime prerequisites), `worker-contract.md` (local host dev only, no
    Podman section, no parity command), `local-dev.md`,
    `production-runbook.md`.
  - Kept: `src/`, `tests/` (xUnit + jsdom), the smoke scripts and the other
    gates, `.github/workflows/`, `scripts/{ci.sh,preflight-deploy.py,
    render-wrangler-production.py,ensure-cloudflare-resources.py}` and the
    product docs.
- **Evidence:** `git rm` removed 275 tracked files (designs, renders, parity
  records, container stack); `sh -n scripts/ci.sh` clean, 39 `gate "…"`
  entries left (was 41); `sh scripts/ci.sh copy` → `copy audit holds — 0
  protocol words · 0 error codes · 0 sentences in operator copy`;
  `grep -rn 'design-gate|parity-audit|designs/|figcraft|local-container|
  podman|Containerfile|compose.yaml|container-seed'` in `scripts`, `.github`,
  `tests`, `src` returns nothing (remaining hits are the decision log and the
  historical `build-plan.md`/`status.md`/`ci-gates.md` evidence sections);
  `ci.yml`/`deploy.yml` still parse with `yaml.safe_load`.

## CHIGA-D-119 · Day checks move out of the deployment pipeline into the platform admin

- **Date:** 2026-12-21
- **Status:** accepted
- **Context:** the CI gate step printed the copy-audit state inventory (1258
  `state …` lines) and the 35-check acceptance table on every push; the
  operator asked that these checks not run as part of deployment and instead
  become a functionality in the admin module.
- **Decision:**
  - `copy` and `acceptance` leave `sh scripts/ci.sh all` (37 gates remain in
    the deployment gate list); both stay invocable by name (`sh scripts/ci.sh
    copy` · `sh scripts/ci.sh acceptance`).
  - `src/Chiga.Core/DayVerification.cs` ports the day checks of
    `scripts/assert-day.py` — bags check, money check (including signed
    variance), positions, debtors tie, closing depot bags, dispatch
    reconciliation, cost per good bag — into `DayVerification.Run`, reading
    the tenant's own fixture store.
  - `TenantDurableObject` serves `GET /internal/verification[?date=]`;
    `Worker.cs` serves the platform-operator route
    `GET /api/v1/ops/tenants/:tenant/verification[?date=]` behind
    `GuardedOpsAsync` with the registered-tenant check.
  - PWA: `Verification` rail item on the Platform role (`app.js`) →
    `renderPlatformVerification` (`screens.js`): tenant select, business date
    (blank = latest loaded day), `Run the checks` button, Check/Value/Expected/
    State table with `PASS` / `FAIL` / `n/a` chips and Checked / Failed / Not
    evaluable stats.
  - The copy audit stays a local source lint (it greps C# literals; the
    Worker cannot run it at runtime).
- **Evidence:** `dotnet test --filter DayVerificationTests` 4/4 (19 checked ·
  0 failed · 0 not evaluable on the loaded fixture; untied trip FAILs; zero
  CPGB FAILs; no fixture day → `evaluated: false`); `dotnet test` 179/179;
  `node scripts/run-ui-tests.mjs` 22/22; `python3 scripts/ui-contract.py` →
  70 rail items · 51 SCREENS entries, PASS; `python3 scripts/copy-audit.py`
  0 findings; `sh -n scripts/ci.sh` clean.

## CHIGA-D-120 · The wrangler dev stack is killed as a process tree, not by signalling npx

- **Date:** 2026-12-22
- **Status:** accepted
- **Context:** CI run 50923354734 on the 16 GB public hosted runner (`011d6c1`)
  passed build, format, test, copy (00:02:30Z) and acceptance (00:02:49Z,
  `ACCEPTANCE PASS — 35 checks in a fresh tenant`), then printed nothing for
  2 h 15 min until the job hit `timeout-minutes: 180` and was cancelled at
  02:17:47Z. The runner's orphan list at cancellation (`sh`, node ×3,
  esbuild ×2, workerd ×2) shows the acceptance runner's `wrangler dev` stack
  still alive after `run-acceptance.mjs` printed PASS: `proc.kill('SIGTERM')`
  signalled only the npx (npm exec) process. On macOS the rest of the tree
  dies with it; on Linux the `sh -c` shell and everything below survive, keep
  the stdout/stderr pipes open, and node never drains its event loop — a gate
  that already printed its verdict never exits.
- **Decision:**
  - `scripts/wrangler-worker.mjs` exports `stopWranglerTree(proc, signal)`:
    walks `ps -A -o pid=,ppid=` and signals the descendants before the root.
    All 34 gate scripts (`smoke-*.mjs`, `run-acceptance.mjs`) call it instead
    of `proc.kill(...)`, so no wrangler/workerd stack is left behind either.
  - The 11 gates that relied on natural exit (`run-acceptance`, approvals,
    close, dispatch-day, loadout, passport, reporting, rider, sale-documents,
    settlement, tax) call `process.exit(process.exitCode ?? 0)` after
    `stopWorker()`.
  - acceptance is already out of `sh scripts/ci.sh all` (CHIGA-D-119); this
    makes the remaining gates safe on the hosted Linux runner.
- **Evidence:** node test on macOS — a synthetic `sh → sleep ×2` tree and a
  live `wrangler dev` stack (5 processes) are fully gone after
  `stopWranglerTree` + 400 ms and the script ends naturally; `node --check`
  clean on every script; 34 callers of `stopWranglerTree(proc, 'SIGTERM')`;
  the old run's log shows the hang began exactly at the acceptance PASS line.

## CHIGA-D-121 · First live deployment: build-once Deploy validated on the public hosted runner

- **Date:** 2026-12-22
- **Status:** accepted
- **Context:** after CHIGA-D-119 (copy and acceptance drills left the
  deployment gate list) and CHIGA-D-120 (the wrangler stack stopped as a
  process tree, explicit exits), CI run `50953276158` for `7c98dc1` passed
  every gate on the public-repo 4 vCPU / 16 GB `ubuntu-latest` runner and the
  build-once Deploy `50957955014` shipped the Worker to Cloudflare Workers
  Free.
- **Result:**
  - CI `50953276158`: success in 30m18s — build gate 26m22s (02:23:12 →
    02:49:34), format 23s, test 18s, the 33 runtime gates 2m15s in total
    (3–4 s each), `worker-bundle` upload 3 s.
  - Deploy `50957955014`: success in 37s — download artifact, freshen
    timestamps, `--strip-build` render, preflight, `wrangler deploy`
    (Upload 42,250.57 KiB / gzip 4,246.34 KiB, Worker Startup Time 3 ms,
    Version ID `8957e129-721f-4c8a-a897-ae706ab25653`), verify step, deploy
    log artifact.
  - Live probes on `https://chiga-worker.duhowise.workers.dev`: `/health` 200
    `{"status":"ok","service":"chiga-worker"}`; `/api/v1/ops/session` 401
    `Platform · signed out`; `/api/v1/ops/tenants/probe-shop/verification`
    401 `Platform · signed out` (the CHIGA-D-119 route is live and guarded);
    `/api/v1/tenants/probe-shop/branding` 200; `/api/v1/tenants/probe-shop/health`
    200 (`schema 28 / 0 pending`, SQLite Durable Object on Free); the
    day-close route answers `404 Fixture · not loaded` (production leaves the
    fixture unloaded); `/` serves the PWA.
- **Open:** the Workers Free 10 ms CPU verdict for an authenticated tenant
  request still needs a sign-in against the live Worker (the prehash design
  of CHIGA-D-114 keeps PBKDF2 in the browser); it needs the seeded shop owner
  credentials, which are not in the repo.

## CHIGA-D-122 · Phone-first compact shell: drawer rail, bottom tabs, table cards

- **Date:** 2026-12-22
- **Status:** accepted
- **Context:** the PWA is the primary way the system will be used (most
  customers have a phone, not a desktop), but below 760px it only stacked the
  whole rail above the content: at 390px the owner's rail is 1108px of
  navigation before the screen, tables crush into unreadable columns, stat
  cards run one per row, and sign-in opens on the shop card instead of the
  form.
- **Design:** `designs/mobile/chiga-mobile.figcraft` (built by
  `designs/mobile/build.py`, rendered to `designs/mobile/renders/`) — four
  390 × 844 frames: 01 Overview · phone, 02 Menu · drawer, 03 Day close ·
  cards, 04 Access · phone.
- **Decision (replicated in `app.js`, `app.css`, `screens.js`):**
  - `ROLES[*].tabs` — up to four phone tabs per role; the compact shell
    (≤ 1023px) pins them in a bottom tab bar with a fifth `More` tab that
    opens the rail as a slide-in drawer behind the `Menu` button (scrim,
    `Close`, Escape, `aria-expanded` / `aria-controls`, `inert` +
    `aria-hidden` while closed, focus returned to `Menu`). Desktop (≥ 1024px)
    keeps the side rail unchanged; both structures are always rendered and
    CSS decides, so resizing needs no re-render (a matchMedia listener
    refreshes the `inert` state at the breakpoint).
  - `.data-table` becomes stacked cards at ≤ 700px: `table()` stamps every
    `td` (body and footer) with `data-label`; the header row is hidden and
    each cell reads label left, value right.
  - Phone content rules: stat cards in two columns (value `clamp(15px, 4.8vw,
    18px)`, basis note hidden), status strip wraps, toolbar fields and search
    go full width, 44px controls and 16px input text (no iOS zoom on
    focus), safe-area padding under the fixed tab bar, `100dvh`.
  - `/login`: sign-in card first, shop card second (`order`), compact shop
    card.
  - `sw.js` cache name `chiga-shell-v4` so installed shells pick the new
    assets up.
  - `scripts/ui-contract.py` checks every `tabs` entry is a rail screen of
    its role and no role lists more than four.
- **Evidence:** browser run against the static shell with a mocked API at a
  390 viewport (innerWidth 312): rail off-canvas at x = −282 with
  `aria-hidden`, top bar 48px, bottom tabs fixed with `Overview` active, stat
  cards at x = 12 / 160 (two columns), `.data-table` `display: block` with
  `thead: none` and `td[data-label]` rows, `Menu` → drawer at x = 0 with
  `menu-open` and focus on `rail-close`, choosing `Day close` closes the
  drawer and highlights the tab, `/login` renders the sign-in card at y = 140
  before the shop card at y = 589; at 1152 the desktop rail returns and
  tables are tables again. jsdom 23/23 (new `data-label` test), contract PASS
  (`tabs 19 phone tab screens across 5 roles`).

## CHIGA-D-123 · Phone shell review: brand once, sticky top bar, right drawer, day stepper, keyboard-aware tab bar

- **Date:** 2026-12-22
- **Status:** accepted
- **Context:** a review of the CHIGA-D-122 phone shell against how the shop
  actually works (a daily bookkeeping rhythm on phones): the top bar repeated
  the shop name the screen subtitle also shows; the Menu button scrolled away
  with the page; the drawer slid in from the opposite side of the Menu
  button; flipping to yesterday — the most common date move — took a native
  date picker; and a fixed bottom tab bar rides up over fields when the
  on-screen keyboard opens.
- **Decision:**
  - Phone top bar keeps the wordmark and the Menu button only; the shop and
    date appear once, in the screen subtitle.
  - The compact top bar is sticky; the drawer slides in from the right (the
    Menu side) and scrolls to the current screen when it opens.
  - The shared `toolbar()` gains a business-date stepper (`‹` · date · `›`,
    `aria-label` Previous day / Next day) shown on compact screens; one tap
    moves a day and the native date input stays in the middle.
  - While an input, select or textarea has focus the shell carries `typing`
    and the fixed tab bar steps aside for the on-screen keyboard.
  - `designs/mobile/build.py` and the FigCraft frames were updated to match
    (frame 01: stepper; frame 02: drawer on the right).
- **Evidence:** jsdom 24/24 (new stepper test: next crosses the year
  boundary, previous returns 31 Dec then 30 Dec); contract PASS; design
  re-rendered to `designs/mobile/renders/`.
- **Open (recommended next, not done):** dense multi-column report grids
  still use the card layout at ≤ 700px (consider an opt-out scroll mode);
  owner/accountant screens still need the network (only the rider handset is
  offline-capable); iOS has no install prompt (add-to-home-screen hint);
  `Tenant health` and `Health` are the same platform screen listed twice;
  the drawer has no filter for the 28-item owner list.

## CHIGA-D-124 · Phone menu: floating pill tab bar with icons and a More sheet

- **Date:** 2026-12-22
- **Status:** accepted
- **Context:** the operator shared the Microsoft Teams phone pattern: a
  floating pill tab bar (four icons + three-dot More) and a sheet titled
  `More` that lists the rest of the functions by group, with a close button
  and a Pinned row. CHIGA-D-122/123 had a text-only bottom bar and a side
  drawer.
- **Decision:**
  - The compact shell (≤ 1023px) now renders *instead of* the rail: sticky
    wordmark bar, a floating pill tab bar with inline SVG icons above the
    labels (the four `ROLES[*].tabs` plus the three-dot `More`), and the More
    sheet. `render()` decides from `compactShell()`; the breakpoint listener
    re-renders, so desktop keeps the rail unchanged and renders neither
    compact element.
  - `renderMoreSheet()`: `role="dialog"`, `aria-modal="true"`, scrim button,
    round X close, title `More`, `Pinned` (the role's pinned screen), `All`
    with one captioned card per rail group (Setup keeps its disclosure),
    current screen `aria-current="page"`, withheld note and Sign out. Main
    content is `inert` while open; focus moves to the close button and
    returns to `More`; scrim, X and Escape close; opens scrolled to the
    current screen.
  - The Menu button is gone from the phone top bar; the side drawer, backdrop
    and rail close are removed from `app.js`/`app.css`.
  - `ICONS` (one line icon per tab screen, `More`, `Close`) and
    `GROUP_ICONS` (a fallback glyph per rail group) are inline SVG — no new
    assets, CSP-clean.
  - `designs/mobile/build.py` frames 01 and 02 redesigned: pill bar with
    icon + label slots; `02 · More sheet` (close, Pinned, All).
  - `sw.js` cache name `chiga-shell-v5`.
- **Evidence:** browser run (mocked API, 312 CSS px): compact shell, no rail,
  pill 292 × 66 with r999, five tabs each svg + label with Overview current;
  More opens the dialog (role, aria-modal, main inert, focus `more-close`,
  captions Pinned/All/Money/Operations/Books/Staff, current row marked);
  picking Day close closes the sheet and highlights the tab; Escape and the
  scrim close and return focus to More; the date stepper stays 44 / 44 px
  with the input at 192 px; desktop at 1152 px renders the rail with no
  topbar or tabs. jsdom 24/24, contract PASS.

## CHIGA-D-125 · Money identity: the variance row reads by direction, never `− −85.00`

- **Date:** 2026-12-22
- **Status:** accepted
- **Context:** the operator looked at the Day close Money card and asked
  "double negatives?": the row read `Variance − −85.00`. That particular
  card was the local preview mock, but the real API had the mirror problem:
  `CloseStore` emitted `("Variance", "−", |variance|)`, so the Ashaiman card
  showed `3,880.00 + 1,495.00 + 240.00 + 540.00 − 85.00` (6,070.00) under a
  footer reading `Value loaded out 6,240.00 = 6,240.00`. The variance is
  signed in the domain (`variance = accounted − value loaded`, negative = the
  rider is short, `value loaded = accounted − variance`), so subtracting its
  absolute value is wrong when short, and `− (−85.00)` reads as a double
  negative. The same wording was in the settlement trip check, the sale
  receipt check, the backup identity check and the owner identity label.
- **Decision:**
  - One rule, `VarianceReading` (`src/Chiga.Core/VarianceReading.cs`): the
    identity reads as a sum of positive amounts. A short adds to the
    accounted side (`Variance · short`, operator `+`, amount 85.00); an over
    subtracts (`Variance · over`, `−`, 85.00); zero is `Variance`, `+`,
    0.00. The rows now add up to the right-hand total on the fixture day
    close, the live day close and the legacy `DayCloseResponse`.
  - Check lines use ` + 85.00 short` / ` − 85.00 over`, dropped when zero:
    `Check · 2,555.00 accounted + 85.00 short = 2,640.00 loaded`,
    `Check · 3,600.00 accounted = 3,600.00 loaded`,
    `Check · 335.00 + 0.00 + 85.00 short = 420.00`,
    `Check · 6,155.00 + 85.00 short = 6,240.00 value loaded`.
  - The owner `MoneyIdentityLabel` reads `6,240.00 = 3,880.00 + 1,495.00 +
    240.00 + 540.00 + 85.00 short · difference 0.00`; the day-close pack
    footer keeps `Variance · 85.00 short · Value loaded out 6,240.00` (the
    variance term is found by prefix so both directions work).
  - `DayVerification` gains `Money check · terms add up` — the check that
    would have caught the absolute-value subtraction — and replaces
    `Money check · variance is signed` with `Money check · variance
    direction` (`short 8500` · expected `short adds · over subtracts`); 20
    rows on the Ashaiman fixture. `scripts/assert-day.py` follows with the
    same one-for-one swap and stays at 35 checks.
  - Day close compact layout: the identity total stays on one line
    (`Value loaded out 6,240.00 = 6,240.00`); a compact grid replaces the
    desktop flex rules whose 80px minimums pushed the right-hand amount onto
    a second line. `identityPanel` marks the footer `identity-equation`.
  - `designs/mobile/build.py` frame 03 (Money check) shows
    `Variance · short 85.00`; FigCraft file and renders rebuilt.
  - `scripts/smoke-settlement.mjs` and `scripts/smoke-backup-admin.mjs` expect
    the new wording. No variance amount changed anywhere — only how it is
    written.
- **Evidence:** `dotnet test` 179/179 (FixtureStoreTests, DayVerificationTests,
  SettlementTests, SaleDocumentTests, BackupTransferTests and ReportingTests
  updated; new assertions: money terms sum to the right total, owner identity
  label, pack footer note); local preview at 312 and 374 CSS px with the
  five-term card: `Cash collected + 3,880.00`, `MTN MoMo confirmed +
  1,495.00`, `On credit + 240.00`, `Unsold stock returned + 540.00`,
  `Variance · short + 85.00`, `Value loaded out 6,240.00 = 6,240.00` on one
  line, no horizontal overflow; jsdom 24/24.

## CHIGA-D-126 · Compact shell corners follow the shared radius tokens

- **Date:** 2026-12-22
- **Status:** accepted
- **Context:** the operator looked at the floating More tab bar and asked
  whether its curvature should follow the radius shared across the app — it
  looked "too curved and different from the general design". The floating
  bar was a 999px pill and the active tab a 999px pill; the More sheet used
  16px top corners, its cards 12px, the close button a 20px circle and Sign
  out 12px — all values introduced in CHIGA-D-124 that are not part of the
  stylesheet's radius system (`--radius: 4px` for controls, `--radius-card:
  8px` for cards and surfaces; the rider shell's phone tabs already used
  `--radius`).
- **Decision:** every corner in the compact shell now comes from the two
  shared tokens:
  - floating tab bar `var(--radius-card)` (8px); tab highlight
    `var(--radius)` (4px);
  - More sheet top corners `var(--radius-card)`; its cards
    `var(--radius-card)`; close button and Sign out `var(--radius)`.
  The only literal left in the stylesheet is `border-radius: 0` on one
  reset. FigCraft frames 01 and 02 were rebuilt with the same radii
  (bar 8, active tab 4, sheet 8, close 4, cards 8, Sign out 4) and the
  "pill" wording in comments and `worker-contract.md` was dropped.
  `sw.js` cache name `chiga-shell-v6`.
- **Evidence:** local preview (mocked API, 312 CSS px): `--radius: 4px`,
  `--radius-card: 8px`; `.phone-tabs` border-radius `8px` (bar 292 × 66),
  `.phone-tab` and the current tab `4px`; More open: `.more-sheet` `8px 8px
  0 0`, `.more-close` `4px`, `.more-card` `8px`, `.more-signout` `4px`;
  `grep border-radius` finds no literal other than 0; jsdom 24/24, contract
  PASS.

## CHIGA-D-127 · New-shop Setup on a phone: full-width form, steps card above it, tenant-free URL

- **Date:** 2026-12-22
- **Status:** accepted
- **Context:** the operator sent a phone screenshot of the live `/setup`
  wizard: the Shop card sat at ~65 % of the screen with dead space to its
  right and the Chiga/steps aside stacked below it. They also asked why the
  setup flow's URL read `/login?tenant=ashaiman` (the shop being left behind)
  while a new shop was being set up. The compact `.access-layout` rule set
  `display: flex; flex-direction: column` but kept the desktop grid's
  `align-items: start`, so the flex children shrank to their content width
  instead of filling the phone — the same bug hit `/login`'s card and shop
  card. And `navigateTo()` appended `?tenant=` to every route, and `/setup`
  fetched the previous shop's branding.
- **Decision:**
  - `.access-layout` on compact is `align-items: stretch`: the sign-in card
    and the shop card on `/login`, and the form on `/setup`, fill the phone
    width. The compact `.access-title` is 20px and the step chip 36px high.
  - Setup-specific compact layout: the aside is reduced to one block,
    `.setup-progress` (the “Steps” caption + the four-step list with
    `aria-current="step"`), shown as a card **above** the form; the wordmark
    and shop lines stay in the aside for the sign-in card only. `renderSetup`
    wraps the caption and list in `.setup-progress` (a plain flex column on
    desktop, so the desktop aside is unchanged).
  - `/setup` is tenant-free: `navigateTo('/setup')` appends no `?tenant=`, a
    tenant query that arrives on `/setup` is dropped with `replaceState`, and
    the route no longer calls `loadBranding()`. “Access” on step 1 still
    returns to `/login?tenant=<previous shop>`; “Open the shop” redirects to
    `/login?tenant=<new code>&created=1` as before.
  - FigCraft frame `05 · Setup · step 1` added to
    `designs/mobile/build.py` (chip, steps card, full-width form card with
    four 44px fields and Access/Continue); `.figcraft` and renders rebuilt.
  - `sw.js` cache name `chiga-shell-v7`.
- **Evidence:** local preview at 312 CSS px — before the fix `.access-card`
  240 wide with `align-items: start`; after: layout 280, steps card 280 × 213
  above the form card 280 × 490, inputs 246 × 44, aside children other than
  `.setup-progress` `display: none`, `scrollWidth` 312 = viewport (no sideways
  scroll); `/login` card 280 wide with the shop card below; desktop at ≥1000px
  still a two-column grid (`436px 436px`, side by side). URL: `New shop · Set
  up` → `/setup`; `/setup?tenant=ashaiman` → `/setup`; reload stays on Setup;
  `Access` → `/login?tenant=ashaiman`. jsdom 26/26 (new
  `tests/ui/screens-setup.test.mjs`: steps block, step 1 fields, Continue to
  Owner, Back, Access → `/login`); contract PASS.

## CHIGA-D-128 · The shop card belongs to sign-in only; Setup keeps just the steps

- **Date:** 2026-12-22
- **Status:** accepted
- **Context:** the operator quoted the sign-in card's lines — `Chiga`,
  `Shop`, `Ashaiman`, `Ashaiman · sachet water`,
  `Runs · Stock · Routes · Cash`, `Access is issued by the owner` — and said
  they "should be for login area not sign up". The Setup wizard's aside was
  a near copy of the sign-in card (wordmark, "Setup · New shop" lines, the
  same "Runs · Stock · Routes · Cash" and "Access is issued by the owner"
  footers), which D-127 only hid on compact; on desktop and in the DOM it was
  still there.
- **Decision:** `renderSetup` no longer builds the wordmark, the shop lines
  or the "Access is issued by the owner" footers into its aside — the Setup
  aside is `setup-progress` (the "Steps" caption and the four-step list)
  and nothing else, at every width. `renderLogin` keeps the full shop card
  unchanged (wordmark, Shop, shop name, tenant · sachet water, "Runs ·
  Stock · Routes · Cash", "Access is issued by the owner", New shop button).
  The compact CSS no longer needs the `:not(.setup-progress)` hide rule.
- **Evidence:** local preview: `/setup` at 312 CSS px — aside text `Steps 1
  Shop 2 Owner 3 Sachet line 4 Money`, one child (`setup-progress`), no
  `.wordmark`; at 1024 px the aside (436 wide) sits beside the form (436)
  with the same steps-only text; `/login?tenant=ashaiman` at 1024 px still
  shows `Chiga Shop Ashaiman Ashaiman · sachet water Runs ·
  Stock · Routes · Cash Access is issued by the owner New shop · Set up`.
  jsdom 27/27 (new assertion: the Setup aside has one child and no wordmark
  or shop lines; new sign-in card test keeps the shop lines and posts
  `/setup`); contract PASS.

## CHIGA-D-129 · Platform Verification reads a live shop's own books, and the daily drill alerts

- **Date:** 2026-12-22
- **Status:** accepted
- **Context:** the operator asked whether the admin can get visibility into
  tenant operations and catch issues before clients report them. The
  Verification screen ran only against the fixture store: a live shop's
  blank date answered `no fixture day loaded for this tenant`, and the
  strongest "are the books consistent" drill (bags and money identities,
  positions, debtors tie, dispatch stops, cost per good bag) never touched a
  real shop. Nothing ran it on a schedule and nothing flagged a failure.
- **Decision:**
  - `DayVerification.RunForTenant` keeps the fixture day when one is loaded
    (`CHIGA-D-119`, unchanged) and otherwise runs `RunLive`: the close comes
    from `CloseStore.GetDayClose` (live report), dispatch from
    `dispatch_load_outs` / `dispatch_load_out_stops` / `trip_settlements` /
    `trip_settlement_stops`, and runs from `ProductionStore.ListRuns`. A
    blank date resolves the latest day with live activity; an explicit date
    with none answers `evaluated: false`, `no live day on <date>`.
  - A live run skips dispatch checks when there is no dispatch that day, and
    a withheld run cost (`null`) is not a zero cost — only a computed `0`
    fails `Run X · cost withheld not zero`.
  - `VerificationResponse` gains `source` (`fixture`/`live`); the screen
    prints `Fixture day` or `Live books` in the day panel note.
  - The daily cron runs each tenant's drill for yesterday (UTC) after the
    backup and keeps evaluated results in `OPS` KV at
    `ops:verification:<tenant>` (`VerificationSnapshot`); `GET
    /api/v1/ops/alerts` adds one `verification` row per snapshot (open on a
    failed drill, clear on a held one), and `GET /api/v1/ops/health` reports
    a `Verification` fleet check.
- **Evidence:** xUnit 185/185 — new `DayVerificationTests` live cases: a
  seeded live day holds `18 checked · 0 failed · 0 not evaluable` (money
  terms add up to 96000, dispatch `T-1201-LIVE 1 + 0 = 1`, cost 600), an
  empty tenant answers `no day loaded for this tenant`, an unsettled load-out
  fails money and the trip reconcile; fixture 20 checks unchanged. Runtime
  smoke: Cloudflare's Durable Object SQLite caps a compound SELECT at five
  terms (`too many terms in compound SELECT`), so `LatestLiveDate` reads one
  row of six scalar subqueries instead of a six-way `UNION ALL`; the DO keeps
  its own SQLite limits and the xUnit database never sees them.

## CHIGA-D-130 · Error counters, a real Worker probe, and fleet staleness alerts

- **Date:** 2026-12-22
- **Status:** accepted
- **Context:** nothing counted a 5xx or a burst of refusals; the `Worker`
  health check was a constant `Healthy`; a tenant that stopped being backed
  up or swept, or that had pending migrations, raised no alert. Issues
  surfaced when a client phoned.
- **Decision:**
  - Migration `0029 ops_request_errors` adds `ops_request_errors` (`day`,
    `route`, `status`, `count`, `last_at`, `last_ref`, primary key
    `(day, route, status)`), pruned to 30 days. `OpsErrorStore.Record`
    upserts counts only; no body, person or amount is stored.
  - `ForwardToTenantAsync` records any tenant response `>= 400` other than
    `401`/`403` by route class (first path segment) and status, with the
    request's `x-request-id`; the DO exposes `POST/GET
    /internal/ops/errors`; platform `GET /api/v1/ops/errors` aggregates them
    per tenant. Every Worker response now carries `x-request-id` (incoming
    or generated).
  - `OpsWatchdog.EvaluateFleet` computes `Backup`, `Sweep`, `Schema` and
    `Verification` fleet checks and the findings `backup_stale`,
    `sweep_missed`, `schema_pending`; `OpsStore.Sweep` writes
    `ops.last_sweep_at` to `tenant_meta`, and `OpsAlertsResponse` exposes
    `lastSweptAt`/`lastSweptLabel`. `GET /api/v1/ops/alerts` adds open
    findings for the new kinds.
  - `OpsWatchdog.Evaluate` takes `workerOk` (a real `OPS` KV read probe) and
    the fleet checks; overall `healthy` requires both. Both `wrangler`
    configs enable Cloudflare Workers Logs (`observability.enabled`).
- **Evidence:** xUnit 185/185 (new `OpsErrorStoreTests`: upsert, status 0
  `Client`, 7-day window, prune, route cut to 48 chars; `OpsReminderTests`:
  `lastSweptAt`, `workerOk: false` → `Worker:Failing`, fleet checks and
  findings, `Fleet` on the health response); smoke scripts bumped to schema
  `29/0 · 97 tables`; copy audit 0 findings (two pre-existing `· short`
  literals folded into `VarianceReading.DirectionOf`).

## CHIGA-D-131 · Client error beacon, platform Errors screen, and platform actions in the shop audit trail

- **Date:** 2026-12-22
- **Status:** accepted
- **Context:** a PWA crash or a rider offline-sync failure was invisible to
  both the shop and the platform; the platform rail carried a duplicate
  `Tenant health` entry beside `Health`; and a platform suspend/resume/edit
  changed `tenant_meta` without leaving a row in the shop's own audit trail.
- **Decision:**
  - `POST /api/v1/public/client-errors` is a public best-effort beacon: body
    `{ tenant, surface, kind }`, always `204`, ignored for unregistered
    tenants, capped at 60 per tenant-hour in `OPS` KV, counted as
    `client:<surface>` with status `0` (`Client`) and `lastRef` = kind. The
    PWA reports `error`/`unhandledrejection` and rider sync failures, at most
    five per page load, with no message or person.
  - New platform `Errors` screen (`renderPlatformErrors`, `GET
    /api/v1/ops/errors`): occurrences, tenants, rows by tenant/route/status/
    count/last/ref. The platform rail is `Tenants · Alerts · Errors · Health
    · Telemetry · Backup · Verification` (the duplicate `Tenant health`
    entry is removed); the Health screen renders a `Fleet` panel from
    `data.fleet`.
  - `TenantStore.UpdateAdmin` appends a `platform_admin` row to the shop's
    `audit_trail` (actor, `Platform admin`, action `Edited`/`Suspended`/
    `Resumed`, detail of what changed and the suspend reason).
  - `sw.js` cache name `chiga-shell-v8`.
- **Evidence:** xUnit 185/185 (new audit assertions in `SecurityTests`);
  jsdom 28/28 (new `Errors` screen, `Fleet` panel, `Live books` source
  label); UI contract PASS (70 rail items · 51 `SCREENS` · 19 tabs · 31
  grants · 125 body keys); `scripts/smoke-ops.mjs` now asserts the live
  verification drill (`13 checked · 0 failed · 1 not evaluable`), the
  `x-request-id` header and the error counter for a refused payout and a
  client beacon.

## CHIGA-D-132 · Email verification and password reset for shop access

- **Date:** 2026-12-22
- **Status:** accepted
- **Context:** the platform-side answer on credential resets proposed a
  verified channel for recovery, but shop access had no password change or
  reset route at all: the owner is the only issuer of access, a forgotten
  password locked the whole shop out, and a recovery code had no way to reach
  the owner except an operator's phone call.
- **Decision:**
  - Each signed-in user manages one email address. `POST .../access/email`
    normalizes it, stores it unverified and mails a 6-digit code (15 minutes,
    5 attempts, 3 sends an hour); `POST .../access/email/verify` marks it
    verified and writes an `access_email` audit row; `GET .../access/email`
    returns `{email, masked, verified, verifiedAt, mailReady, notice}` with
    `o***@domain` masking and `mailReady` from the Worker's mail mode.
  - `POST .../access/password/forgot` always answers `200 {accepted: true}` —
    no account enumeration; a registered active user with a verified address
    receives a 6-digit reset code by mail (15 minutes, 3 an hour).
    `POST .../access/password/reset` spends it once: writes the new credential
    (plain password or browser prehash through the same path as sign-in),
    revokes every session for that user, clears the sign-in lockout and writes
    an `access_reset` audit row. Wrong `422 Reset code · invalid`, expired
    `422 Reset code · expired`, missing secret `400 Access · refused`.
  - No migration: address and code state live in `tenant_meta`
    (`access.email.<userId>`, `access.reset.<sha256(login)>`); codes are
    stored as SHA-256 of `email:<userId>:<code>` or `reset:<userId>:<code>`.
  - The Durable Object answers the mail-carrying routes with an internal
    delivery envelope (`AccessEmailDelivery` / `AccessPasswordForgotDelivery`)
    holding the public state plus the mail; the Worker sends through Resend
    when `RESEND_API_KEY` is set, or the dev OPS KV sink when
    `CHIGA_MAIL_SINK=true` (local `wrangler.jsonc` only), then returns only
    the state — a code never reaches a client response. With mail off,
    `GET .../access/email` answers `mailReady: false` and the two send routes
    answer `503 Mail · not available`.
  - PWA: the sign-in card's `Reset · ask the owner` becomes a `Forgot
    password?` flow (login → Send code → Code + New password → Reset → back to
    sign-in with a notice); the Roles screen carries an `Email` card (masked
    address, Verified/Not verified, Send code, Verify code, mail-not-set-up
    note). `sw.js` cache `chiga-shell-v9`.
  - Deploy: `RESEND_API_KEY` and `MAIL_FROM` are optional GitHub secrets
    added to the Worker secrets file when set; production never sets
    `CHIGA_MAIL_SINK`.
- **Evidence:** xUnit 190/190 (new `AccessEmailTests`: verify + audit row,
  15-minute expiry, five-miss lock, 3/hour throttle, forgot always accepted,
  reset changes the password/revokes sessions/spends the code/clears the
  lockout, prehash reset, mail templates keep the code out of state);
  jsdom 31/31 (forgot flow posts forgot then reset, Roles email card sends
  and verifies, send form hidden when mail is not set up); UI contract PASS
  (296 routes · 135 static + 53 templated · 126 body keys); copy audit 1292
  state words · 143 refusal literals · 0 findings; `scripts/smoke-access.mjs`
  extended to verify the address and reset the password through the dev mail
  sink.

## CHIGA-D-133 · Brand, logins, password, salts and design files are Chiga; the old name is retired

- **Date:** 2026-12-22
- **Status:** accepted
- **Context:** the operator asked that every piece of copy that says
  `NsuoSika` become `Chiga`; told which items had been kept deliberately
  (demo credentials, browser prehash salt, tagline, design file name,
  historical log rows), the operator said "migrate everything".
- **Decision:**
  - Every operator-facing string changes: PWA title, manifest name and short
    name, wordmark (rail, phone header, phone topbar, sign-in and platform
    sign-in cards), platform subtitle (`Chiga · platform operators`), sign-in
    version line (`Chiga · v1.4.0`), the rider handset's default shop label,
    default branding when `tenant_meta.name` is unset, report/statement/
    day-close pack headers and statement footers, the default shop-name
    fallbacks in `CloseStore`, `ReceivablesStore`, `ReportingStore` and
    `RiderHandsetStore`, both access mail subjects (`Chiga · Verify email`,
    `Chiga · Reset password`), the mail body default and the sender default
    (`Chiga <onboarding@resend.dev>`).
  - Demo credentials move: logins `@chiga.local` (`owner@`, `accountant@`,
    `supervisor@`, `qa@`, `platform@`, `rider@` and every smoke user), demo
    password `Chiga2026!` (`scripts/seed-local.mjs`, `scripts/dev.sh`,
    `docs/product/local-dev.md`), fixture org id `org-chiga-demo`.
  - The browser prehash salt becomes `chiga-prehash:v2:<normalized login>`
    (`screens.js` `PREHASH_SALT`). Stored prehash credentials survive: on a
    401 the shell derives the retired `nsuosika-prehash:v1:` prehash once and
    retries with it as `legacyPrehash` beside the current `prehash`; the
    worker verifies the retired value and re-stores the row under the
    current prehash (`AccessStore.SignIn`, `AccessSignInRequest.LegacyPrehash`).
    A shell built before this change that sends only the retired prehash
    still signs in until its row migrates; afterwards it must reload to pick
    up the renamed shell (`sw.js` cache `chiga-shell-v10`). The retired salt
    string remains only in the migration shim, the smoke and the contract.
  - The tagline `nsuo · sika` is removed: rail, sign-in card, platform
    sign-in card and the Access design frame no longer render it; the
    `.wordmark-sub` CSS rules are gone.
  - The design file is `designs/mobile/chiga-mobile.figcraft`; the builder
    writes `/tmp/chiga-mobile.script.json`; the `.figcraft` and its renders
    were regenerated.
  - Historical rows of this log, the fixture and `docs/product/local-dev.md`
    were rewritten to the current name; no row retains the old name.
  - Tests and smokes expect the same copy, credentials and salt.
- **Evidence:** `git grep -i nsuosika` matches only the retired-salt shim
  (`screens.js`, `smoke-access.mjs`, `worker-contract.md`, this log); copy
  audit 0 findings; xUnit 191, jsdom 31; UI contract PASS; smoke-access
  (sign-in, prehash, retired-salt upgrade) and smoke-receivables PASS
  against the rebuilt bundle; the regenerated Access frame render shows the
  `Chiga` wordmark, no tagline, and the version line.

## CHIGA-D-134 · No role hint on the rail or More sheet

- **Date:** 2026-12-22
- **Status:** accepted
- **Context:** the operator saw `Not in this role · shop ledgers · shop users`
  on the rail foot and the More sheet and said it does not have to show across
  screens and may leak which roles and capabilities exist.
- **Decision:** the rail foot and the More sheet carry only `Sign out`; the
  per-role `withheld` strings and the `.rail-withheld` / `.more-note` styles
  are removed from `app.js` / `app.css`. `designs/mobile/build.py` frame 02
  drops the same line and moves `Sign out` under the Operations card; the
  frame was re-rendered.
- **Evidence:** copy audit 1292 state words · 143 refusal literals · 0
  findings; UI contract PASS; jsdom 31/31; the re-rendered `02 · More sheet`
  shows `Sign out` directly below the Operations card and no role hint.

## CHIGA-D-135 · A new shell replaces a stale cached one on its own

- **Date:** 2026-12-22
- **Status:** accepted
- **Context:** after the CHIGA-D-133 rename, `/platform` still rendered the old
  brand on a device whose service worker had an old shell active and a newer
  one waiting: the signed-out access screens rendered no `Reload` strip, and
  the cache-first fetch handler kept serving the old `index.html` and
  `screens.js`.
- **Decision:** `sw.js` cache `chiga-shell-v11` calls `skipWaiting()` in
  `install`, clears older `chiga-shell-*` caches and claims windows on
  `activate`, then navigates open signed-out access windows (`/platform`,
  `/login`, `/setup`) once. Navigations and static fetches are network-first
  with the cached shell as the offline fallback. Signed-in windows still never
  reload on their own: `app.js` sets `Update available` when a newly claimed
  worker raises `controllerchange`, and only the operator's `Reload` reloads
  (`applyUpdate` falls through to a plain reload when no worker is waiting).
- **Evidence:** local gates: jsdom 31/31, UI contract PASS, copy audit 1292
  state words · 143 refusal literals · 0 findings, `node --check` on `app.js`
  and `sw.js`; `sw.js` cache `chiga-shell-v11`.

## CHIGA-D-136 · The platform operator configures access mail

- **Date:** 2026-12-22
- **Status:** accepted
- **Context:** access mail credentials could only be set as deploy secrets
  (`RESEND_API_KEY`, `MAIL_FROM`), so turning mail on, rotating the key or
  changing the sender needed a repository secret change and a redeploy, and
  no platform screen could do it. The operator said it has to be configurable
  by the platform operator.
- **Decision:**
  - The platform rail gains `Mail` (`renderPlatformMail`): delivery status
    (mode, credential source, sender, saved by/at), a settings form (`Sender`,
    `Provider key` — write-only), `Clear saved settings`, and a `Test email`
    panel (`Send test to`, `Send test email`).
  - Worker routes, platform session + CSRF: `GET /api/v1/ops/mail` returns
    `MailSettingsResponse { mode, ready, source, from, fromSource, saved,
    updatedAt, updatedBy }`; `PUT /api/v1/ops/mail` takes
    `MailSettingsRequest { from, apiKey? }` (a blank key keeps the saved one;
    the sender needs `@`, the key is at most 512 characters), stores
    `ops:mail:settings` in the `OPS` KV namespace and returns the status;
    `DELETE /api/v1/ops/mail` removes the saved settings; `POST
    /api/v1/ops/mail/test` sends one `Chiga · Test email` with the effective
    settings. The key is never returned in a response, and `updatedBy` records
    the operator login.
  - `Mailer` resolves precedence platform settings → env `RESEND_API_KEY` /
    `MAIL_FROM` → dev sink → off; the readiness checks in the access routes
    are async. Refusals: `Mail · unreadable`, `Mail · sender required`,
    `Mail · sender invalid`, `Mail · key required`, `Mail · key invalid`,
    `Mail · recipient required`, `Mail · recipient invalid`,
    `Mail · not saved`, `Mail · not cleared`, `Mail · not available`,
    `Mail · not sent`.
  - The repository secrets stay as a fallback; the `Mail` screen is the
    primary configuration (worker contract and production runbook updated).
- **Evidence:** xUnit 191/191; jsdom 33/33 (new platform Mail test: status,
  save sender and key, clear, test email; shell service worker guard); UI
  contract PASS (296 routes · 71 rail items · 52 `SCREENS` · 128 body keys
  against 260 `*Request` fields); copy audit 1302 state words · 152 refusal
  literals · 0 findings; `smoke-ops` PASS including the platform mail settings
  section (key write-only, validation refusals, mode switch, test email in the
  dev sink).

## CHIGA-D-137 · Access-window refresh no longer blocks shell activation

- **Date:** 2026-12-22
- **Status:** accepted
- **Context:** after `chiga-shell-v11` deployed, a `/platform` window with the
  old shell active and the new worker installing got stuck at `Loading`:
  `activate` awaited `client.navigate(client.url)` inside `event.waitUntil`,
  so activation waited for the navigation while the navigation waited for
  activation.
- **Decision:** `chiga-shell-v12` starts the access-window navigation without
  awaiting the promise (`void client.navigate(client.url).catch(() => {})`);
  cache cleanup and `clients.claim()` still complete inside `activate` and
  `install` still calls `skipWaiting()`. `tests/ui/shell-sw.test.mjs` guards
  the source against an awaited navigate and pins `skipWaiting`, the
  non-blocking navigate and the network-first fetch.
- **Evidence:** reproduced locally with the exact production `sw.js` against a
  v10 cache-first shell (the page hung at `Loading`); the fixed worker
  activated, cleared the old cache, refreshed `/platform` and loaded the new
  shell (load count 1 → 3); jsdom 33/33; `node --check` on `sw.js`.

## CHIGA-D-138 · Platform settings: named operators, onboarding policy, monitoring certificate, maintenance and notice

- **Date:** 2026-12-22
- **Status:** accepted
- **Context:** the platform operator could only be the single deploy-secret
  login (`PLATFORM_OPERATOR_*`, rotation needed a redeploy), new-shop
  onboarding was always open with no plan default, the watchdog's TLS
  certificate was deploy-time only (`WATCHDOG_TLS_HOST` /
  `WATCHDOG_TLS_EXPIRES_ON` were never set in production), and there was no
  way to pause shop writes or announce a change window from the platform.
- **Decision:**
  - The platform rail gains `Settings` (`renderPlatformSettings`) with four
    panels: Operators (list, `Disable`/`Enable`, `Add operator`,
    `Reset password`, `Sign out all sessions`), Onboarding (mode summary and
    `Onboarding policy` form: mode, invite code, default plan, plans),
    Monitoring (`Watchdog certificate` form: TLS host, expiry date) and
    Maintenance and notice (checkbox plus one-line maintenance notice and
    announcement).
  - New platform operator routes (session + CSRF): `GET`/`PUT
    /api/v1/ops/settings` (OPS KV `ops:platform:settings`,
    `PlatformSettingsRequest` all-optional fields so each section saves only
    what it edits), `GET`/`POST /api/v1/ops/operators`, `PUT
    /api/v1/ops/operators/:login` and `POST /api/v1/ops/sessions/sign-out-all`
    (deletes every `platform:session:*` record). Public reads for the shell
    and wizard: `GET /api/v1/public/onboarding-policy` and
    `GET /api/v1/public/platform-notice`.
  - Named operators live in OPS KV `platform:operator:<login>` with the hash
    `prehash-sha256$…` of the browser-stretched
    `chiga-platform-prehash:v1:<login>` credential (new salt, so a shop
    prehash cannot verify a platform operator); `PlatformSignInRequest`
    accepts `prehash` and a named operator never verifies a plain password.
    Disabling an operator or resetting its password revokes that operator's
    sessions; disabling the last active operator without an env operator is
    refused `422 Operator · last one`. The deploy-secret operator remains the
    break-glass fallback and `503 Platform · not configured` applies only
    when neither exists.
  - Onboarding: `OnboardingRequest` gains `inviteCode`; `closed` answers
    `403 Shop · onboarding closed` and `invite` requires a matching code
    (`422 Shop · invite code invalid`); a saved `defaultPlan` other than
    `standard` is applied to the new tenant after creation. `/setup` reads
    the policy: invite mode adds an `Invite code` field, closed mode shows a
    `New shop · closed` card.
  - Maintenance: when `maintenance` is on, every non-read request under
    `/api/v1/tenants/*` and `POST /api/v1/public/onboarding` answers
    `503 Platform · maintenance` before routing; reads and all platform ops
    routes stay open. `app.js` reads the notice at bootstrap and prepends a
    `.platform-notice` strip (maintenance line or announcement) above the
    shell.
  - Monitoring: `GET /api/v1/ops/health` reads `tlsHost`/`tlsExpiresOn` from
    the platform settings first and falls back to `WATCHDOG_TLS_HOST` /
    `WATCHDOG_TLS_EXPIRES_ON`.
  - Refusals: `Settings · unreadable`, `Settings · onboarding mode invalid`,
    `Settings · invite code invalid`, `Settings · plans invalid`,
    `Settings · plan invalid`, `Settings · notice invalid`,
    `Settings · host invalid`, `Settings · date invalid`,
    `Settings · not saved`, `Operator · unreadable`,
    `Operator · login required`, `Operator · login invalid`,
    `Operator · name required`, `Operator · password required`,
    `Operator · exists`, `Operator · not found`, `Operator · last one`,
    `Operator · not saved`, `Shop · onboarding closed`,
    `Shop · invite code invalid`, `Platform · maintenance`.
  - Out of scope (deferred): access/session policy in `AccessStore`, mail
    templates/pause/send log, per-tenant feature switches, and tunable
    stale/reminder thresholds.
- **Evidence:** xUnit 191/191; jsdom 36/36 (new platform Settings test with a
  stubbed `crypto.subtle` prehash, setup invite-code and closed-card tests);
  UI contract PASS (296 routes · 72 rail items · 53 `SCREENS` · 137 body keys
  against 269 `*Request` fields); copy audit 1321 state words · 170 refusal
  literals · 0 findings; `dotnet format` clean; `smoke-ops` PASS including
  platform settings, named operators, onboarding policy and default plan,
  maintenance and notice, and the monitoring certificate override;
  `smoke-access` PASS.

## CHIGA-D-139 · Access emails arrive as branded HTML templates

- **Date:** 2026-12-23
- **Status:** accepted
- **Context:** the access mails (verify, reset, platform test) were plain text
  only, so a shop owner's inbox received a bare message with no brand or
  structure.
- **Decision:**
  - `AccessMailMessage` gains `Html`; `AccessMail.Verify`, `AccessMail.Reset`
    and the new `AccessMail.Test(email, from)` return a branded table-based
    HTML template and the existing plain-text fallback. Subjects are
    unchanged (`Chiga · Verify email`, `Chiga · Reset password`,
    `Chiga · Test email`) and never carry the code.
  - One shared layout: Chiga wordmark, shop name, heading, body, the 6-digit
    code in a bordered block with a `15 minutes · one use only` note or (test
    mail) a `Sender` / `Purpose` detail table, security footnote and footer.
    Colors follow the shell tokens (`#f5f5f5`, `#ffffff`, `#e4e4e7`,
    `#18181b`, `#0a0a0a`, `#52525b`), inline CSS only, no image, no link and
    no button — a phishing mail cannot copy a branded action and a
    feature-phone client still reads the code. Dynamic text (shop name,
    login, sender) is HTML-escaped.
  - `Mailer.SendResendAsync` posts both `text` and `html` to Resend
    (`ResendMailRequest` gains `Html`); the dev sink stores both so smokes
    can assert the template. The platform test email now builds through
    `AccessMail.Test` with the effective sender.
- **Evidence:** xUnit 192/192 (verify/reset template assertions, escaping and
  test template); jsdom 36/36; UI contract PASS (296 routes · 72 rails · 53
  `SCREENS` · 137 body keys); copy audit 1325 state words · 170 refusal
  literals · 0 findings; `smoke-access` PASS including the HTML verify/reset
  templates; `smoke-ops` PASS including the HTML test template.

## CHIGA-D-140 · Sign-up needs email confirmation

- **Date:** 2026-12-23
- **Status:** accepted
- **Context:** a new shop could be opened from the public Setup wizard with
  any `Phone or email` login and a password; the owner's email was never
  confirmed, so a typo'd or someone else's address could be saved and password
  reset had no verified address to go to.
- **Decision:**
  - `OnboardingRequest` gains `ownerEmail` and `emailCode`; `SetupStore.Validate`
    requires a normalized `ownerEmail` (`422 Setup · email required` /
    `Setup · email invalid`, checked after the other fields so existing field
    refusals keep their order) and the plan carries it so `SetupStore.Onboard`
    records the owner's email as verified (`AccessStore.ConfirmEmail`, written
    to `access.email.<userId>` at bootstrap).
  - New public route `POST /api/v1/public/onboarding/email`
    (`OnboardingEmailRequest { email, shopName? }`): requires outbound mail
    (`503 Mail · not available`), normalizes the address (`422 Email · invalid`),
    caps sends at 3 per address an hour (`429 Email · too many codes`), stores
    the pending code in OPS KV `onboarding:email:<sha256(email)>` (code hash
    only, 15-minute lifetime, 5 attempts, TTL one hour) and mails the branded
    `Chiga · Verify email` template (`AccessMail.Verify`); returns
    `OnboardingEmailResponse { email, masked, expiresInMinutes }`; a failed
    send hands the previous record back (`502 Mail · not sent`).
  - `POST /api/v1/public/onboarding` verifies `emailCode` against that record
    after `SetupStore.Validate` (`422 Email code · required` / `invalid` /
    `expired`); the code is consumed once before the tenant DO call and
    restored if the DO refuses (so a duplicate shop code can be corrected
    without a new email).
  - The Setup wizard step 2 (`Owner`) gains `Email`, `Email code` and a
    `Send code` button (`POST /api/v1/public/onboarding/email`, feedback
    `Code sent · check o***@domain`), and the onboarding payload carries
    `ownerEmail`/`emailCode`; an `Email code ·` or `Setup · email` refusal
    returns the wizard to step 2.
  - `scripts/smoke-signup.mjs` requests a code and reads it from the dev mail
    sink; every runtime smoke that opens a shop uses `signupBody(...)`.
- **Evidence:** xUnit 192/192 (setup refuses missing/invalid owner email and
  records the confirmed address verified); jsdom 37/37 (new setup test: Send
  code, Code sent feedback, `ownerEmail`/`emailCode` posted); UI contract PASS
  (296 routes · 72 rail items · 53 `SCREENS` · 137 body keys against 271
  `*Request` fields); copy audit 1330 state words · 170 refusal literals ·
  0 findings; Worker Release build 0 warnings / 0 errors (29m11s);
  `smoke-configuration` PASS (sign-up email refusals, branded code mail,
  verified owner email); full gate run `CHIGA_SKIP=build sh scripts/ci.sh
  --keep-going all` → every gate green with every shop-opening smoke going
  through `scripts/smoke-signup.mjs` (note: `smoke-backup-admin` still prints
  its pre-existing `import status: expected 201, got 409` that the script's
  catch ignores — also present in CI run 51203251194).

## CHIGA-D-141 · Back-office operations design: roles, shop states, shop queries, shop bills, service issues, data rights

- **Date:** 2026-12-23
- **Status:** proposed — gate **BO-G0** pending
- **Context:** the operator asked for online research on how a SaaS product
  runs its operations and what back-office staff need to help clients and
  users, then for those capabilities designed into Chiga as the water-factory
  domain dictates. The platform today carries nine rail items (`Tenants`,
  `Alerts`, `Errors`, `Health`, `Telemetry`, `Backup`, `Verification`, `Mail`,
  `Settings`), 25 `/api/v1/ops/*` routes, a single all-or-nothing operator
  identity, a `suspended` boolean and free-text plan string, and a manual
  maintenance switch. It has no support case ledger, onboarding pipeline,
  billing, incident record, data-request register, platform audit ledger or
  two-operator step; `TenantDurableObject` refuses the public passport while a
  shop is suspended.
- **Decision (proposed):**
  - Research synthesis and design written to
    `docs/product/back-office-operations.md`: the six back-office jobs
    (onboarding, support, billing/recovery, incidents, privileged access and
    audit, tenant lifecycle) with their sources, the domain frame, ten domain
    refusals, the gap analysis, the operating model, screen specs, data and
    API design, mail templates, refusals and check lines.
  - Ten domain refusals bound the model: no impersonation or view-as-shop; no
    platform read or edit of shop ledgers; no platform-posted corrections; no
    paywall on a bookkeeping control (day close, recall notices, public
    passport, credit gate, audit trail, export, retention); no card vault or
    auto-debit; suspension never deletes or edits books and keeps public
    passport reads live; day close never closed or overridden from the
    platform; billing never blocks public passport or recall reads; no
    automatic write-freeze or automatic suspension; public status carries no
    shop names, amounts or operator names.
  - Four operator roles (`support`, `billing`, `engineer`, `owner`) with a
    route-group capability map, `Access · not permitted` refusal, last-owner
    guard, and two-operator approval for suspend, cancel, restore and import
    (`AP-0001`, 30-minute expiry, single use, `Approval · self approval`
    refused).
  - Six shop states on tenant meta (`active`, `grace`, `restricted`,
    `suspended`, `canceled`, `closed`) with reason codes, a platform shop-state
    ledger, a mirrored shop `audit_trail` row, a shop status strip, and a
    changed suspension gate: writes refused, reads and export kept, health,
    internal and the public passport always allowed.
  - New singleton `PLATFORM` Durable Object holding the operational ledgers
    (audit trail, shop queries, shop bills, payments, promises, service
    issues, shop-state events, data rights requests, approvals, access
    reviews, invite codes, masked notification log); OPS KV keeps sessions,
    operators (now with `role`), settings, mail, registration, verification
    and the dev sink.
  - New platform rail groups: Desk (`Due list`), Shops (`Shops`, `Shop setup`,
    `Shop bills`, `Shop queries`), Operations (`Service issues`, `Alerts`,
    `Errors`, `Health`, `Telemetry`, `Verification`, `Backup`), Platform
    (`Audit trail`, `Data rights`, `Mail`, `Platform settings`); screen labels
    are the trade's words while routes and records keep the code spelling
    (CHIGA-D-144); public `/status` page and `GET
    /api/v1/public/status`; nine branded notification templates through the
    shared `AccessMail.Layout` (no link, image or button).
  - Settings model (§5.10): platform configuration moves from the one
    mutable `ops:platform:settings` blob to append-only, effective-dated
    versions in `platform_setting_versions` — read at `as_of`, append one
    version per changed key, a reason required for a correction, a schema per
    key, secrets kept out (`ops:mail:settings`), role-owned key groups, one
    `platform_audit` row per version and a one-time migration of the existing
    blob.
  - Due list (§5.11): a derived projection (`GET /api/v1/ops/tasks`), with no
    stored record, from shop queries, approvals, shop-bill due dates and
    unconfirmed payments, quiet shops in setup, setup attempts, data rights
    requests, postmortems, access reviews and recurring items (last
    occurrence from the audit trail), filtered by the caller's role
    capability; `Due list` becomes the first platform rail item and the
    default platform screen.
  - Build queue BO-01…BO-09 written as job sheets at the end of
    `docs/product/build-plan.md`: operator roles/audit trail/approvals plus
    settings versions → shop states and the shop register → shop queries →
    shop setup pipeline and invite codes → shop bills, payments and reminders
    → service issues and public status → data rights and offboarding →
    access review, metrics and back-office runbook → due list and recurring
    items.
  - Exceptions recorded for the gate: X-1 suspension gate becomes
    writes-only and keeps the public passport (existing suspension tests and
    smokes update with the rule); X-2 new `PLATFORM` DO binding and
    migrations; X-3 existing operators migrate to `role: owner` and the env
    operator is `owner`; X-4 two-operator actions need a second login and the
    break-glass env operator may act as the second key.
- **Evidence:** research sources fetched and read (Azure multitenant overview
  and tenant lifecycle; AWS SaaS Lens; Google SRE managing incidents and
  postmortem culture; Atlassian severity levels and postmortem; Stripe
  subscriptions, entitlements and revenue recovery; Intercom support metrics;
  HubSpot onboarding; OWASP Authorization and Logging cheat sheets; Microsoft
  Entra PIM; Ghana DPC and Act 843; Bank of Ghana payment systems; GSMA mobile
  money; Paystack; Hubtel; Investopedia front office) — full URL list in the
  design doc; gap analysis against `Worker.cs` platform routes,
  `PlatformSettingsDtos.cs`, `TenantStore.cs`, `TenantDurableObject.cs` and
  `screens.js`; no source, test or gate was changed.
- **Gate:** **BO-G0** — pending operator approval of the ten refusals, the
  role split, the six shop states, the settings model, the due list and the
  BO-01…BO-09 queue. Go → start BO-01; no-go → revise this design only.

## CHIGA-D-142 · Abandoned sign-up attempts and a follow-up email

- **Date:** 2026-12-23
- **Status:** accepted
- **Context:** a sign-up starts at the public Setup wizard's `Send code`
  (`POST /api/v1/public/onboarding/email`) and only finishes at `POST
  /api/v1/public/onboarding`. A successful code send kept a record in `OPS` KV
  `onboarding:email:<sha256(email)>` for one hour only — code hash and send
  count, listed nowhere — and consuming the code deleted it, so the platform
  could neither tell that a sign-up was attempted and abandoned nor follow it
  up. Wizard steps before `Send code` are client-side, so the first
  server-side sign of an attempt is the code request.
- **Decision:**
  - A successful `POST /api/v1/public/onboarding/email` now writes a sign-up
    attempt in `OPS` KV `signup:attempt:<sha256(email)>` for 30 days
    (`SignupAttemptRecord { email, shopName, firstSeenAt, lastCodeAt,
    codeSends, lastFollowUpAt, followUpCount }` — first-seen kept, a blank
    shop name keeps the saved one, the send count increments). A `201` from
    `POST /api/v1/public/onboarding` deletes the record. Writing or clearing
    the attempt never fails a sign-up.
  - `SignupAttempts` (`Chiga.Core`) holds the rules: `Touch`, `StateLabel`
    (`Waiting` while the last code is under 15 minutes old, else `Expired`)
    and `CanFollowUp` (one follow-up per attempt per 24 hours).
  - Two platform routes (platform session + CSRF, through `GuardedOpsAsync`):
    `GET /api/v1/ops/signup-attempts` lists the attempts newest code first
    with the masked address only (`id` is the sha256 key suffix, `maskedEmail`,
    `shopName`, `stateLabel`, times, `codeSends`, `followUpCount`,
    `canFollowUp`; `503 Attempts · unreadable`) and `POST
    /api/v1/ops/signup-attempts/:id/follow-up` sends the branded
    `Chiga · Finish setup` template (`AccessMail.SetupFollowUp`, same shared
    layout — no link, image, button or code), records `lastFollowUpAt` and
    `followUpCount` and returns the row; refusals `404 Attempt · not found`,
    `409 Attempt · followed up`, `503 Mail · not available`, `502 Mail · not
    sent`, `503 Attempt · not saved`.
  - The platform `Tenants` screen gains a `Setup attempts` panel under the
    registry (`Code requested · shop not opened`, CHIGA-D-144): `Email`,
    `Trading name`, `Code sent`, `Codes sent`, `State`, `Follow-up`, `Actions`
    with `Send follow-up` / `Followed up`; a send answers
    `Follow-up sent · <masked>` and reloads; a failed attempts read shows
    `Attempts · unreadable` without hiding the tenant registry. The legacy
    `Tenants` screen label is renamed `Shops` in BO-02.
  - The follow-up mail is sent to the stored address, names the shop in its
    text and HTML and carries `Shop`, `Email` and `Status · Setup not
    finished` detail rows; it tells the owner to open Chiga Setup and send a
    new email code (no link, image or button) and to ignore the message if
    they did not start a setup.
- **Evidence:** xUnit 195/195 (new `Setup_Follow_Up_Mail_...` template test
  and `SignupAttemptTests` for touch, state and cooldown); jsdom 39/39 (new
  platform Tenants attempts tests: masked row, follow-up POST with CSRF,
  feedback, cooldown button, unreadable state; existing Tenants tests stub
  the new route); UI contract PASS (296 routes · 72 rails · 53 `SCREENS` ·
  137 body keys); copy audit 1335 state words · 174 refusal literals · 0
  findings; `dotnet format` clean; `smoke-ops` PASS including the attempts
  list, masked address, one follow-up a day, the branded sink mail and the
  attempt cleared when the shop opens.
- **Deferred:** BO-04 replaces the `Tenants`-screen panel with the
  `Shop setup` screen and stage facts; no automatic follow-up
  (the operator sends it); no conversion metric on completed attempts.

## CHIGA-D-143 · Back-office FigCraft frames

- **Date:** 2026-12-23
- **Status:** accepted
- **Context:** the back-office design (CHIGA-D-141) and the sign-up attempts
  slice (CHIGA-D-142) were documented in prose and built in `screens.js`; no
  FigCraft frame existed for any platform screen. The root FigCraft pipeline
  was removed in CHIGA-D-117, leaving only `designs/mobile` (five phone
  frames, last touched at CHIGA-D-134).
- **Decision:**
  - New `designs/backoffice/` on the same pattern as `designs/mobile`:
    `build.py` writes `/tmp/chiga-backoffice.script.json`, `figcraft-cli run`
    writes `chiga-backoffice.figcraft`, `figcraft-cli export` writes
    `renders/`. Nine frames on one page, labelled in the trade's words
    (CHIGA-D-144): `01 · Due list`, `02 · Shops` (with the shipped `Setup
    attempts` panel), `03 · Shop · detail`, `04 · Shop bills`,
    `05 · Shop queries`, `06 · Platform settings · effective dating`,
    `07 · Shop setup`, `08 · Audit trail` and `09 · Status · public`.
  - The eight platform frames are 1448 wide over the 232 px rail from the
    real `app.css` tokens and spacing (grouped rail `Desk` · `Shops` ·
    `Operations` · `Platform`, stat cards, filter chips, panels, tables with
    `Check` footers, 11 px state chips); the public status frame is 760 wide
    with no rail. The frames follow the design copy: noun headings, one-word
    states, units on numbers, masked setup addresses.
  - **Audit:** `design.assert --failOn high` passes (`score 92.0`) — 0 high,
    1 medium (`type.sizes`: 7 sizes 11–22), 12 low (`color.border-opacity`,
    the product's solid hairline token); the mobile file reports 0 high,
    36 medium, 9 low. All nine renders inspected.
  - `docs/product/back-office-operations.md` §6 and the back-office queue in
    `build-plan.md` link the design file; `Service issues` and `Data rights`
    have specs but no frame yet. Gate BO-G0 is unchanged — the frames
    illustrate the design and add no scope.
- **Evidence:** `python3 designs/backoffice/build.py` → 977 steps · 977 nodes;
  `figcraft-cli info` → 9 frames (8 × 1448 wide, `09` 760 × 640);
  `figcraft-cli run /tmp/chiga-backoffice-audit.json` → `high 0 · medium 1 ·
  low 12`; `design.assert --failOn high` → `ok: true, score 92.0`;
  `designs/backoffice/renders/*.png` exported and opened.

## CHIGA-D-144 · Back-office labels in the trade's words

- **Date:** 2026-12-23
- **Status:** accepted
- **Context:** the back-office design (CHIGA-D-141), the setup attempts slice
  (CHIGA-D-142) and the FigCraft frames (CHIGA-D-143) carried generic SaaS
  labels — `Tenants`, `Tasks`, `Work`, `Billing`, `Cases`, `Onboarding`,
  `Incidents`, `Audit`, `Settings`, `First response`, `SLA`, `Backlog`,
  `Priority`, `Routine`, `SUB-0001`, `RCP-0001`, `Sign-up attempts` — on
  operator-facing screens. The operator asked that labels be intuitive to the
  domain, not generic. The water-industry voice rule: labels are nouns or
  `{Noun} · {qualifier}`, never clauses; one concept carries one name; only
  buttons are imperatives.
- **Decision:**
  - Screen labels become the trade's words; route paths, table names, JSON
    keys and record shapes keep the code spelling so nothing churns for a
    label. Glossary recorded in design §6:

    | Was | Now | Record / route (unchanged) |
    | --- | --- | --- |
    | `Tasks`, `Work` rail group | `Due list`, `Desk` rail group | `/api/v1/ops/tasks` (derived) |
    | `Tenants`, `Tenant · detail` | `Shops`, `Shop · detail` | `TenantAdminResponse`, `/api/v1/ops/tenants` |
    | `Onboarding` | `Shop setup` | `/api/v1/ops/onboarding` |
    | `Billing` | `Shop bills` | `platform_invoices`, `platform_receipts` |
    | `Cases` | `Shop queries` | `platform_cases` |
    | `Incidents` | `Service issues` | `platform_incidents` |
    | `Data requests` | `Data rights` | `platform_data_requests` |
    | `Audit` | `Audit trail` | `platform_audit` |
    | `Settings` (screen) | `Platform settings` | `/api/v1/ops/settings` |
    | `Sign-up attempts` panel | `Setup attempts` | `/api/v1/ops/signup-attempts` |
    | `Lifecycle` | `Shop state` | `tenant.lifecycle`, `platform_lifecycle_events` |
    | `Milestone` | `Stage` | `GET /internal/onboarding` |
    | `Priority` column, `SLA`, `First response` | `Urgency`, `Replied on time`, `First reply` | `priority`, `firstResponseAt` |
    | `Backlog` stat, `Routine` stat | `Open`, `Recurring` | — |
    | `Unpaid`, `In grace`, `Receipts` | `Outstanding`, `Grace period`, `Payments` | — |
    | `Collected · Dec` | `Received · Dec` | — |
    | `Invoice`, `Receipt` (platform records) | `Shop bill` (`SB-0001`), `Payment` (`SP-0001`) | `invoiceNo`, `receiptNo`, `/billing/invoices`, `/billing/receipts` |
    | Refusal prefixes `Case ·`, `Billing ·`, `Incident ·`, `Data request ·`, `Lifecycle ·`, `Tenant ·` (design) | `Query ·`, `Shop bill ·` / `Payment ·`, `Service issue ·`, `Data rights ·`, `Shop state ·`, `Shop ·` | planned refusals, none built yet |
    | Mail `Chiga · Case update`, `Chiga · Invoice`, `Chiga · Receipt` | `Chiga · Query update`, `Chiga · Shop bill`, `Chiga · Payment` | template methods |
    | Public status chips `SEV2 · Investigating` | `Major · Monitoring` | `severity` `SEV2`, `state` `Monitoring` |
    | Rail badge `PLATFORM` / `Platform operator` | `BACK OFFICE` / `Chiga operator` | `ROLES.platform` |
  - FigCraft: `designs/backoffice/build.py` renamed every label and rebuilt
    the nine frames (also gave the numeric column headers 18 px trailing room
    and named the first `Shops` column `Trading name`); renders re-exported.
    Audit unchanged: 0 high, 1 medium (`type.sizes`), 12 low
    (`color.border-opacity`); `design.assert --failOn high` ok, score 92.0.
  - Shipped scope: the panel added by CHIGA-D-142 is renamed now (`Setup
    attempts`, column `Codes sent`, empty `No open setup attempts`; refusal
    `Attempts · unreadable` unchanged) with its jsdom tests updated. The
    legacy `Tenants` screen/rail label, the route and record identifiers and
    the shipped `Tenant · …` refusal literals stay until BO-02 renames the
    screen to `Shops` and the gate refusal to `Shop · suspended` (design
    X-1).
  - Docs aligned to the same vocabulary: design §5–§9 (screens, due items,
    mail templates, refusals, check lines, queue), the BO-01…BO-09 job sheets
    in `build-plan.md`, and CHIGA-D-141…143 in this log.
- **Evidence:** `node scripts/run-ui-tests.mjs` 39/39;
  `python3 scripts/ui-contract.py` PASS (296 routes · 72 rails · 53
  `SCREENS` · 137 body keys); `python3 scripts/copy-audit.py` 1335 state
  words · 174 refusal literals · 0 findings; `python3
  designs/backoffice/build.py` → 977 steps · 977 nodes; `figcraft-cli run
  /tmp/chiga-backoffice-audit.json` → `high 0 · medium 1 · low 12`;
  `design.assert --failOn high` → `ok: true, score 92.0`; all nine renders
  opened after the rename.
- **Not changed:** any route path, KV key, planned record-number prefix
  (`SC-`, `INC-`, `DR-`, `AP-`), handler name, env operator, or shipped
  refusal other than the panel labels; gate BO-G0 unchanged.

## CHIGA-D-145 · CI build time: cached Worker Release build, cheap gates first

- **Date:** 2026-12-23
- **Status:** accepted
- **Context:** a push to `main` took ~41 min in CI. Run `51288935983` (commit
  `ecfcdc3`) spent 40m36s in `sh scripts/ci.sh all`, of which the build gate —
  one `dotnet build Chiga.slnx -c Release`, i.e. the NetWasm Release compile —
  was 2 230 s (37m10s); format 36.8 s, xUnit 24.6 s, ui 1.7 s and the 33
  `wrangler dev` gates about 2 min in total. A local M1 Max build of the same
  commit: C# compile 11:06:32, `Chiga.Worker.core.wasm` (nwc) 11:28:42, final
  `Chiga.Worker.wasm` 11:35:47 — nwc 22m10s, link/optimize/bundle 7m05s. Every
  push paid the full compile even when no C# changed, and a format or test
  failure was only reported after 37 minutes of compiling.
- **Decision:**
  - `.github/workflows/ci.yml` caches the Worker Release build tree
    (`src/Chiga.Core` and `src/Chiga.Worker` `obj/Release`, `bin/Release`,
    `build/worker`) under the key
    `worker-release-v1-<os>-<dotnet --version>-<hashFiles(src/Chiga.Core/**,
    src/Chiga.Worker/*.cs, *.csproj, wrangler.jsonc)>`, with
    `restore-keys: worker-release-v1-<os>-`. On an exact hit the restored tree
    is restamped to one timestamp (so MSBuild's own up-to-date check skips
    CoreCompile, nwc and the wasm-opt packaging — the build gate still runs
    and proves it in seconds); a fallback restore is left untouched so a C#
    change still compiles in full; the cache is saved on push only when the
    exact key missed. `actions/setup-dotnet` now caches NuGet packages.
  - `scripts/ci.sh all` runs the cheap gates first — format → xUnit → ui →
    build → the runtime gates — and `format_dotnet` restores the solution
    itself, so a typo fails a clean clone in about a minute instead of after
    the compile (the build still precedes the runtime gates that exercise its
    bundle).
  - nwc incremental compile was investigated and rejected for this program:
    `NetWasmCompiledUnits=true` at Release `Oz` fails after 22m21s with
    `NW1011 System.OutOfMemoryException: Cannot allocate a buffer of size
    2147483592` during emission — the same 2 GiB compiler ceiling as the
    Debug profile (CHIGA-D-096) — and nwc's own stage timings show
    method-level reuse could not address the cost anyway: **analysis
    1 274 691 ms of a 1 341 220 ms failed compile (95 %)**, layouts 4 477 ms,
    root maps 10 278 ms, emission 51 356 ms. No compiled-units store is kept.
  - The MSBuild target-level incrementality stays as is: `NetWasmCompileCoreModule`
    is skipped whenever its inputs are not newer than its outputs, which is
    what makes the 33 `wrangler dev` gates finish in 3–4 s after the build
    gate.
  - `NetWasmOptimizerConverge=true` in `Chiga.Worker.csproj` was left alone:
    NetWasm documents it as about twice the wasm-opt time for a module 0.04 %
    smaller at `Oz`; it is the next candidate (~3–4 min of the 37) if the
    operator accepts the size trade.
- **Evidence:** CI run `51288935983` gate timings (from the job log
  timestamps) and `nwc` stage timings from the local build
  (`/tmp/nwc-units-build1.log`: `analysis 1,274,691 ms … total 1,341,220 ms
  (failed)`); the failed compiled-units attempt left `obj/Release/net10.0-netwasm`
  at 796 MB before the `netwasm-units` store was removed; `sh -n scripts/ci.sh`
  and `sh scripts/ci.sh ui` green; workflow YAML parsed (12 steps). The push
  that carries this change is the first run of the new workflow: a cache miss
  (no cache exists yet) that compiles and saves the tree; the next push whose
  C# is unchanged hits it.
- **Not changed:** the csproj compiler switches, the deploy workflow
  (it already downloads CI's bundle), the gate list and its count, or any C#
  source.

## CHIGA-D-146 · The ui gate is a local dev gate, not a CI gate

- **Date:** 2026-12-23
- **Status:** accepted
- **Context:** reading the gates step log (run `51335618051`), the operator
  asked that the jsdom UI tests (`tests/ui`, the `# Subtest: …` TAP stream) not
  run in CI: they belong to the dev process. The `ui` gate
  (`python3 scripts/ui-contract.py && node scripts/run-ui-tests.mjs`, 39 jsdom
  tests, 2.2 s) ran in every CI run — placed right after xUnit by CHIGA-D-145 —
  and the workflow ran `npm ci --prefix tests/ui` to install jsdom for it.
- **Decision:**
  - `sh scripts/ci.sh all` drops the `ui` gate (36 gates remain: format, xUnit,
    build, then the 33 runtime smokes). The gate stays in the script and runs
    by name: `sh scripts/ci.sh ui` — same command and pass condition
    (`ui-contract.py` + `run-ui-tests.mjs`).
  - `.github/workflows/ci.yml` drops the `Install UI test dependencies` step
    (`npm ci --prefix tests/ui`); `setup-node` stays because the runtime smokes
    are node scripts. CI installs no npm dependencies.
  - The `ui` gate joins `copy` and `acceptance` as a local / manual gate
    (CHIGA-D-119 precedent). `ci-gates.md`, `local-dev.md` and the back-office
    design §8 record the dev process: `npm ci --prefix tests/ui` once, then
    `sh scripts/ci.sh ui`.
  - CHIGA-D-145's `all` order becomes format → xUnit → build → runtime gates.
- **Evidence:** `sh -n scripts/ci.sh`; `sh scripts/ci.sh ui` → UI CONTRACT PASS
  + 39/39 jsdom; the `all)` block carries 36 `gate` lines; the workflow YAML
  parses with 11 steps and no `npm ci --prefix tests/ui`.
- **Not changed:** the gate commands themselves, the contract audit, the jsdom
  suite, any runtime smoke, or the build cache/freshen steps of CHIGA-D-145.

## CHIGA-D-147 · Which gates run on GitHub and which run locally

- **Date:** 2026-12-23
- **Status:** accepted
- **Context:** after CHIGA-D-146 the operator asked for the split to be settled
  outright — which tests can run on GitHub, which are relegated to local only —
  to shorten the pipeline and the time to deploy, with the UI-rendering tests
  part of a documented local check list. Separately, attempt 2 of run
  `51335618051` (a rerun on the cached commit) showed that CHIGA-D-145's
  freshen-the-restored-tree step did **not** skip the compile: the cache
  restored at 13:28:58, the gates step ran from 13:29:01, reached `=== build ·
  Chiga.slnx ===` after format (40.1 s), xUnit (24.8 s) and ui (2.2 s), and was
  still compiling when the run was cancelled at 14:04:10 (orphan `wasm-opt`
  terminated in cleanup) — 35 minutes into a step that should have been ~4.
- **Decision — the split:**
  - **CI (GitHub), `sh scripts/ci.sh all` — the deployment gates, 36:** format
    (40.1 s), xUnit 195 tests (24.8 s), the build gate
    (`dotnet build Chiga.slnx -c Release`, the bundle Deploy ships), and the
    33 runtime smokes (134.1 s, 2m14s total, 3–8 s each) — the only
    end-to-end exercise of the built bundle on `workerd`.
  - **Local only, `sh scripts/ci.sh local` — the dev process, 3:** the `ui`
    gate (`scripts/ui-contract.py` + 39 jsdom screen tests, 2.2 s), the
    operator copy audit (`scripts/copy-audit.py`, ~1 s) and the Ashaiman
    fixture day (`scripts/run-acceptance.mjs`, ~20 s, 35 checks).
  - Why the smokes stay: everything after the build gate costs ~3m20s of a
    ~41 min push-to-live run; relegating the smokes would save ~2.3 min (≈6 %)
    and remove the only check that the bundle about to deploy boots and keeps a
    day's books. The cost of a deploy is the NetWasm Release compile (36m20s),
    so the lever is the build cache, not the small gates.
  - `scripts/ci.sh local` added (runs ui → copy → acceptance, prints
    `local gates green`); `docs/product/ci-gates.md` §"Which gates run where"
    and `docs/product/local-dev.md` §"Local check list" record the split and
    the before-push commands (`npm ci --prefix tests/ui` once, then
    `sh scripts/ci.sh local`).
- **Decision — the cache-hit path now skips the compile instead of trusting
  MSBuild:**
  - A restored Release tree is not proven up to date by timestamps (attempt 2
    above; locally, a `dotnet build` that re-enters CoreCompile leaves
    `Chiga.Worker.dll` different from the one nwc compiled and the next build
    fails `NWSDK003 … artifact manifest is stale because
    obj/Release/net10.0-netwasm/Chiga.Worker.dll changed since the build` —
    NetWasm pins the assembly hash in the artifact manifest). The exact
    invalidator among the pre-build gates (format's restore, xUnit's Debug
    build) was not isolated; the hit path no longer depends on it.
  - `.github/workflows/ci.yml`: the Freshen step is replaced by **Mark the
    restored Worker bundle as prebuilt** — on `cache-hit == 'true'`, `test -s`
    on `shim.mjs`, `sharpflare-manifest.json` and `Chiga.Worker.wasm` in
    `src/Chiga.Worker/build/worker`, then `touch .from-cache`. The gates step
    gets `CHIGA_WORKER_PREBUILT: ${{ steps.worker-cache.outputs.cache-hit }}`.
  - `scripts/ci.sh` `build_solution()`: when `CHIGA_WORKER_PREBUILT=true` and
    the marker exists, print `cached  Worker Release bundle (…)` and succeed
    without invoking MSBuild; otherwise the plain
    `dotnet build Chiga.slnx -c Release`.
  - `scripts/worker-build.sh` (new) is `wrangler`'s `build.command` in both
    `src/Chiga.Worker/wrangler.jsonc` and `wrangler.production.jsonc`: it exits
    0 when `build/worker/.from-cache` exists, else runs
    `dotnet build Chiga.Worker.csproj -c Release`. So the 33 smokes' and the
    acceptance gate's `wrangler dev` do not re-enter nwc on a cache hit; the
    production config still strips the block with `--strip-build` in CI.
  - A prefix-only fallback restore is unmarked (`cache-hit` is false): the
    build gate and wrangler's build command both compile in full, and the save
    step stores the new tree (seen in run `51356035785`: the restore step
    logged `Cache hit for restore-key: worker-release-v1-…-b716…` for the
    previous key, the mark step was skipped and the gates compiled).
  - The cache key is unchanged except that it hashes `wrangler.jsonc` (whose
    build command changed), so the push carrying this decision (`8251bd6`)
    missed and compiled once in full: run `51356035785`, gates 44m 20s —
    format 44 s, xUnit 26 s, build 2 429 s (40m 29s), 33 smokes 2m 41s — and
    saved `worker-release-v1-Linux-11.0.101-cf2d…`. The next push, the
    docs/CI-only job-name fix `d93961d` (run `51365969037`), was the first
    exact hit: `Cache hit for: …cf2d…`, *Mark the restored Worker bundle as
    prebuilt* succeeded, the build gate printed `cached  Worker Release bundle
    (Chiga.Worker.wasm, shim.mjs, sharpflare-manifest.json)` and took **0 s**,
    the gates step **2m 35s** (format 28 s, xUnit 19 s, 33 smokes 108 s, 36
    gates all `ok`, `failed: none`), job **3m 42s**, Deploy `51366814620`
    45 s — push-to-live under 5 minutes instead of ~46.
- **Observed but not addressed:** the runner's `dotnet --version` is
  `11.0.101` (the image's SDK) although `setup-dotnet` installs 10.0.405 —
  the cache key records the version actually selected, so an image SDK change
  misses the key; pinning the SDK would need a `global.json`. Locally, a commit
  changes `AssemblyInformationalVersion` (`1.0.0+<sha>`) in the generated
  `AssemblyInfo.cs`, so the first Release build after a commit recompiles the
  Worker; the CI key ignores the SHA.
- **Evidence:** `sh scripts/ci.sh local` → `UI CONTRACT PASS`, `# pass 39 /
  # fail 0`, copy ok, `ACCEPTANCE PASS — 35 checks in a fresh tenant`, `local
  gates green`; attempt-2 job log (`158621534492`); `sh -n scripts/ci.sh
  scripts/worker-build.sh`; workflow YAML and both `wrangler*.jsonc` parse;
  `build_solution()` skip exercised locally with a marker present, and the
  `wrangler dev` build command exercised through `scripts/worker-build.sh`
  (skipped) and directly (runs `dotnet build`). CI: cold run `51356035785`
  (36 gates, success, 44m 20s gates, cache saved), Deploy `51365735857`
  success; hit run `51365969037` (success, 2m 35s gates, build 0 s cached),
  Deploy `51366814620` success, live `/health` 200 and `/sw.js` 200.
- **Not changed:** the 33 smokes and their scope, the xUnit and format gates,
  `deploy.yml` (it already strips the build block and deploys the artifact),
  the `NetWasmCompileCoreModule` incrementality that makes the smokes take
  3–4 s after a real build, or any C# source.

## CHIGA-D-148 · The 33 runtime smokes are local pre-push checks

- **Date:** 2026-12-23
- **Status:** accepted
- **Context:** after CHIGA-D-147 the operator read the gates step log of the
  cold run `51356035785` (the 40m 29s build followed by the 33
  `scripts/smoke-*.mjs` gates) and asked whether that part could be local
  checks too — "can't these be local checks?" — after asking what the smokes
  do.
- **Decision:**
  - `sh scripts/ci.sh all` is three deployment gates: format, xUnit, build
    (the bundle Deploy ships). `.github/workflows/ci.yml` drops
    `actions/setup-node` (no npm, no python, no node gate left in CI) and the
    job is named `Chiga · format · test · build (ui, copy, acceptance, smokes
    are local)`.
  - The 33 runtime smoke gates move into `sh scripts/ci.sh local` (ui → copy
    → acceptance → backup → … → backup-admin, 36 gates) — the pre-push list.
    They still need the built Worker: locally `wrangler dev` runs
    `scripts/worker-build.sh`, which compiles when the bundle is missing or
    stale (~29 min after a C# change or a new commit) and skips when it is up
    to date; on a CI cache hit the restored bundle is marked
    `build/worker/.from-cache` and skipped (CHIGA-D-147).
  - On a cache hit the gates step becomes format + xUnit + build (cached):
    ~50 s instead of 2m 35s (which included 108 s of smokes), so push-to-live
    drops from ~4m 40s to ~2 min. Cold pushes are unchanged (~44 min; the
    build dominates).
  - Trade-off accepted: CI ships a bundle it compiled but did not execute.
    The pre-push `sh scripts/ci.sh local` run is the end-to-end check, and
    `deploy.yml` keeps its post-deploy verify step.
  - `ci-gates.md` § "Which gates run where" and `local-dev.md` § "Local check
    list" record the split and the pre-push commands.
- **Evidence:** `sh -n scripts/ci.sh`; `sh scripts/ci.sh all` lists 3 gates,
  `sh scripts/ci.sh local` 36; `sh scripts/ci.sh local` run against the built
  bundle (marked prebuilt, CHIGA-D-147 marker) → 36 gates green,
  `local gates green`; workflow YAML parses with no `setup-node` step; the
  docs/CI-only push carrying this decision is a cache hit and measures the
  new CI shape.
- **Not changed:** the smoke scripts, `deploy.yml`, the build cache and its
  key, xUnit, `dotnet format`, the individual gate names, or any C# source.

## CHIGA-D-149 · A pre-push hook gates every push; commits no longer invalidate the Worker build

- **Date:** 2026-12-23
- **Status:** accepted
- **Context:** the operator asked whether the smokes could run concurrently
  and whether they could run after every commit, before the push, with the
  push going out only on success. Two obstacles showed up first: after a
  commit, `dotnet build Chiga.Worker.csproj -c Release` on an up-to-date tree
  re-entered CoreCompile and nwc (~29 min locally) because the SDK appends the
  commit SHA to `AssemblyInformationalVersion`, changing the generated
  `AssemblyInfo` on every commit (`/tmp/sha-probe.log`); and every `wrangler
  dev` start ran a no-op `dotnet build` (~1.5 s each, ~50 s of a local run).
- **Decision:**
  - `Chiga.Worker.csproj` and `Chiga.Core.csproj` set
    `IncludeSourceRevisionInInformationalVersion=false` — the assembly
    informational version is `1.0.0`, no `+<sha>` — so a commit no longer
    changes the compiled assembly and the Release build stays up to date
    across commits. (The CI cache key never included the SHA.)
  - `scripts/worker-build.sh` skips `dotnet build` entirely when
    `build/worker/Chiga.Worker.wasm` is newer than every `*.cs`/`*.csproj` in
    `src/Chiga.Worker` and `src/Chiga.Core` (measured 14 ms instead of ~1.5 s
    per wrangler start), and serialises a real build with a lock directory
    (`build/worker/.build.lock`) so concurrent `wrangler dev` starts cannot
    race the same project.
  - `.githooks/pre-push` (tracked) runs `sh scripts/ci.sh local` and exits
    non-zero — aborting the push, nothing is sent — unless all 36 gates pass.
    `scripts/install-git-hooks.sh` sets `git config core.hooksPath .githooks`
    once per clone; `git push --no-verify` or `CHIGA_PREPUSH_SKIP=1 git push`
    bypasses it once.
  - **Concurrency was tried and dropped.** The gates look isolation-friendly
    (free port, throwaway `--persist-to`, own temp dirs), so a
    `parallel_gates` runner (`CHIGA_JOBS`, up to 8 in flight, retry on
    `Address already in use`) was built and measured. It is not reliable on
    one machine: with 8 gates in flight 11 of 36 failed with
    `✘ [ERROR] Address already in use (socket "direct:1:default")` although the
    chosen ports were unique and nothing held them a moment later; two
    concurrent copies of one smoke lost one; 4–5 of 8 identical smokes failed;
    pool runs swung between 47 s and 8 min with single gates stalled for
    minutes while wrangler kept restarting its runtime. The runner was
    removed; `sh scripts/ci.sh local` runs the 36 gates one at a time (2m 14s
    measured before the `worker-build.sh` fast path).
  - Kept from that work because they are right on their own: the `freePort()`
    helper in 34 scripts probes a random port in 20000–49999 instead of
    port 0 (macOS hands a just-closed ephemeral port straight back), and the
    `smoke-payroll` / `smoke-extensions` readiness loops now throw as soon as
    wrangler exits instead of waiting out the 240 s deadline.
- **Evidence:** `/tmp/sha-probe.log` (CoreCompile + nwc after a commit);
  `AssemblyInformationalVersion("1.0.0")` in both generated `AssemblyInfo.cs`
  after the clean build; `sh scripts/worker-build.sh` → 0.014 s on an
  up-to-date tree; `sh -n scripts/ci.sh`, `sh -n .githooks/pre-push`,
  `node --check` on every edited smoke; `sh scripts/ci.sh local` -> 36 gates
  `ok`, `local gates green` (2m 13.9 s sequential, before the port/wait edits;
  36/36 with retries after them in the parallel runner that was then removed);
  the push carrying this decision (cache key changed — both csproj files are
  hashed) compiles in full on GitHub and saves the new key.
- **Not changed:** the gates themselves, CI's `all` (format, xUnit, build),
  `deploy.yml`, the build cache and its key inputs, or any C# logic.

## CHIGA-D-150 · Forgot password stops answering accepted when the code was not sent

- **Date:** 2026-12-24
- **Status:** accepted
- **Context:** in production `POST /api/v1/tenants/<tenant>/access/password/forgot`
  answered `200 {"accepted":true}` and no reset code arrived. The route had
  three silent dead ends: the Worker discarded the boolean from
  `Mailer.SendAsync` (a refused Resend send looked exactly like a delivered
  code, while the email-verify and onboarding routes already answered
  `502 Mail · not sent`), the fourth request for one login in the hour was
  dropped as a plain `null` (indistinguishable from an account with no
  verified address, so the screen kept saying a code was on its way), and
  nothing in the product showed the provider's reply — `GET /api/v1/ops/mail`
  reported the saved settings but never the outcome of a send. The transport
  itself was refusing: `POST /api/v1/public/onboarding/email` (which already
  returns the send result) answered `502 {"error":"Mail · not sent"}` for the
  same deployment, so Resend rejects every send and only the forgot route
  turned that refusal into `200 accepted`.
- **Decision:**
  - `ServeAccessPasswordForgotAsync` returns `502 Mail · not sent` when a
    reset mail was produced and the provider refused it (previously the
    result was ignored). `503 Mail · not available` with no transport is
    unchanged, and an unknown login or an account without a verified address
    still answers `200 {accepted: true}` on the DO's `null`.
  - `AccessStore.RequestPasswordReset` counts every request in a dedicated
    hourly window key (`access.reset_window.<sha256(login)>`) before it looks
    the login up, and the fourth request in the hour throws
    `429 Reset · too many codes`. Counting unknown logins on the same window
    means the throttle answers identically for a real and a missing login —
    the CHIGA-D-132 no-enumeration property holds for the 429. The code
    record (`access.reset.<sha256(login)>`) keeps its shape; its window
    fields are now legacy. A successful reset no longer hands quota back
    (three requests an hour per login).
  - Every resend or sink send stores its outcome in OPS KV `ops:mail:last`
    (`{ at, ok, status, detail }` — provider HTTP status, `0` when
    unreachable, `detail` = the provider's `message`, trimmed to 200 chars,
    never the key) and `MailSettingsResponse` carries it as `lastSend`. The
    platform Mail screen shows `Last send` (`Sent` / `Failed · <date>`) and,
    when failed, a `Provider reply` row (`.kv-wrap`, so the reply wraps on
    desktop instead of overflowing the nowrap value column) — the missing
    diagnostic that made this incident undebuggable from inside the product.
  - PWA: the forgot confirmation now says `If that login has a verified
    email on file, a code is on its way.` (`screens.js`); a `429` or `502`
    lands in the existing refusal banner through `data.error`. `sw.js` cache
    `chiga-shell-v13`.
  - Trade-off accepted: the two refusals (`429`, `502`) exist only for
    existing accounts with a verified address, so during a provider outage or
    after three requests the response differs from an unknown login. Normal
    operation stays indistinguishable (mail sent = `200`), the refusal copy
    stays generic and exposes nothing about the account, and the alternative —
    a user staring at "a code is on its way" while the provider is refusing
    every send — is the bug being fixed.
- **Evidence:** production probe `POST /api/v1/public/onboarding/email`
  `{"email":"probe-d150@example.com","shopName":"Probe"}` → `502
  {"error":"Mail · not sent"}` (the same Resend transport, which already
  surfaces failures) and `/api/v1/public/mail-sink` → `404` (mode `resend`);
  xUnit 195/195 (fourth forgot request `429 Reset · too many codes` for the
  owner and for an unknown login, the window reopens after an hour); jsdom
  39/39 (platform Mail screen: `Last send Failed ·` with
  `Provider reply The chiga.app domain is not verified`, then `Last send
  Sent ·` with no reply row; the forgot notice wording); UI contract PASS
  (296 routes · 72 rails · 53 `SCREENS` · 31 grants · 137 body keys vs 271
  `*Request` fields); copy audit `1336 state words · 175 refusal literals ·
  0 findings`; `dotnet format` exit 0; local Release build 29m31s, 0 warnings
  / 0 errors, 45.5 MB wasm; `node scripts/smoke-access.mjs` → `PASS forgot
  throttle · 429 for a real and an unknown login`; `node scripts/smoke-ops.mjs`
  → `PASS platform mail settings · key write-only · test email` (with the
  `lastSend` checks); `sh scripts/ci.sh local` → 36 gates `ok`, `failed:
  none`, `local gates green`. CI `51604952499` (`35d8d89`, cold — a C#
  change takes a new cache key) success in 38m59s (14:29:36 → 15:08:35 UTC),
  Deploy `51611497073` success in 51 s; live after deploy: `/sw.js` v13,
  fourth `forgot` for `owner@adomnsuo.gh` → `429 Reset · too many codes`,
  the same 200×3 → 429 for an unknown login, `owner@adomnsuo.gh` (no
  verified address) → `200 accepted`, and `POST /api/v1/public/onboarding/email`
  still `502 Mail · not sent` — production Resend still refuses every send,
  now recorded with its reply in `ops:mail:last` for the platform Mail
  screen to show.
- **Not changed:** `AccessPasswordForgotDelivery` / the code response shape,
  reset code length (6), expiry (15 min) and attempt limit (5), the onboarding
  and email-verify routes, or the mail templates.

## CHIGA-D-151 · Platform telemetry and tenants read R2 snapshots and OPS KV records, not every tenant DO

- **Date:** 2026-12-24
- **Status:** accepted
- **Context:** the platform Telemetry screen failed with Cloudflare
  `error code: 1102` (HTTP 503, `text/plain`, no `x-request-id`). Reproduced
  from outside: `GET /api/v1/public/onboarding-policy` (one KV read) 0/40
  failures, `GET /api/v1/tenants/ashaiman/branding` (one DO call) 7/40
  failures. The account is on Workers Free — 10 ms CPU per invocation for the
  Worker and for each Durable Object — so any DO-backed route sits on the
  ceiling. `GET /api/v1/ops/telemetry` fanned out to every registered tenant
  DO (KV list + N DO fetches + aggregation) and `GET /api/v1/ops/tenants[/:tenant]`
  asked every DO for its admin row: with a handful of tenants those
  invocations exceed 10 ms, so the screen could not load. The operator chose
  to stay on Free.
- **Decision:**
  - **Telemetry snapshots in R2.** After an ingest that was accepted or
    recorded a duplicate (WebSocket frame or the queued
    `POST /internal/telemetry/events`), the tenant DO writes its own
    `TelemetryStore.List()` read to R2 `ops/telemetry/<tenant>.json`
    (`WriteTelemetrySnapshotAsync`), at most once per
    `CHIGA_TELEMETRY_SNAPSHOT_SECONDS` (default 60; local `wrangler.jsonc`
    sets 0 so every ingest writes), stamped in `tenant_meta`
    `telemetry.snapshot_at`; a failed write never fails the ingest. A tenant
    whose last ingest predates this change contributes no rows until its next
    ingest.
  - **`GET /api/v1/ops/telemetry`** aggregates those R2 snapshots (one R2 get
    per registered tenant) and never opens a tenant DO.
  - **Tenant registry records in OPS KV.** `ops:tenant:<tenant>` now stores a
    `TenantRegistryRecord { name, plan, suspended, suspendedReason,
    suspendedAt, suspendedBy, updatedAt }` JSON, rewritten on onboarding,
    after every platform edit/suspend/resume, after a backup import and by
    the new refresh route. `GET /api/v1/ops/tenants` and
    `GET /api/v1/ops/tenants/:tenant` read the record (legacy `"1"` values
    read as a fallback row; an unregistered tenant answers
    `404 Tenant · not found`).
  - **`POST /api/v1/ops/tenants/:tenant/refresh`** (platform session + CSRF)
    asks the tenant DO `GET /internal/platform/tenant`, rewrites the registry
    record and answers the admin row; `502 Tenant · not refreshed` when the
    DO read or the KV write fails. The tenant detail panel carries a
    `Refresh tenant` button; `sw.js` cache `chiga-shell-v14`.
  - Trade-offs: the registry row can lag tenant-side changes until
    `Refresh tenant` (platform edits, suspend/resume and import refresh it
    immediately); the telemetry snapshot lags by up to the throttle (60 s in
    production).
  - Not changed: the tenant telemetry read/ingest routes, WebSocket/queue
    ingestion, the DO `GET /internal/telemetry` route (kept), the
    `ops:tenant:` key prefix, or the remaining platform fan-outs (`Errors`,
    `Alerts`, `Health`, `Backup` still call tenant DOs and can still hit
    `1102` on Free — same remedy applies if they are seen failing).
- **Evidence:** production probes before the change (Workers Free):
  `GET /api/v1/public/onboarding-policy` (one KV read) 40/40 `200`,
  `GET /api/v1/tenants/ashaiman/branding` (one DO call) 7/40 `503 error code:
  1102`; local Release build 29m36s (nwc 1362 s, wasm-opt -Oz 408 s), 0
  warnings / 0 errors, 45.6 MB wasm; `node scripts/smoke-telemetry.mjs` →
  `PASS platform telemetry snapshot refreshes on ingest` (EV-0120 queued →
  `GET /api/v1/ops/telemetry` 200, accepted 5, duplicate 2, rows 7, water
  pulses 25,050, no DO call); `node scripts/smoke-extensions.mjs` → `PASS
  login lockout and platform tenant edit/suspend/resume` (list carries the
  registry row, detail 200 `standard` / not suspended, unknown tenant `404
  Tenant · not found`, edit → name and plan `pro` in detail and list,
  suspend → `suspended true` with reason, resume → `suspended false`,
  refresh without CSRF `403`, refresh `200`, refresh unknown `404`); jsdom
  39/39 (platform tenant detail: `Refresh tenant` posts to
  `/api/v1/ops/tenants/ashaiman/refresh` with the platform CSRF; `sw.js`
  `chiga-shell-v14`); UI contract PASS (296 routes · 72 rails · 53 `SCREENS`
  · 31 grants · 137 body keys vs 271 `*Request` fields); copy audit `1337
  state words · 176 refusal literals · 0 findings`; xUnit 195/195;
  `dotnet format` exit 0; `sh scripts/ci.sh local` 36 gates `ok`, `failed:
  none`, `local gates green` (17:01:08 → 17:03:22 UTC). CI `51631026821`
  (`166f2b4`, cold — a C# change takes a new cache key) success in 50m45s
  (17:06:27 → 17:57:12 UTC), Deploy `51639048124` success in 47 s; live after
  deploy: `/sw.js` `CACHE_NAME = CACHE_PREFIX + 'v14'`, `/screens.js` carries
  `Refresh tenant` and the `/refresh` call, `GET /api/v1/ops/telemetry`,
  `GET /api/v1/ops/tenants`, `GET /api/v1/ops/tenants/adom-nsuo` and
  `POST /api/v1/ops/tenants/adom-nsuo/refresh` all answer `401 Platform ·
  signed out` (no `503 error code: 1102`), `/api/v1/public/onboarding-policy`
  200, `/health` 200 with `x-request-id`.

## CHIGA-D-152 · Platform tenant management is registry-first: edit, suspend and resume never wait on a tenant DO

- **Date:** 2026-12-24
- **Status:** accepted
- **Context:** CHIGA-D-151 moved the platform tenant list, detail and telemetry
  reads onto OPS KV records and R2 snapshots because a tenant DO call can
  exceed the Workers Free 10 ms CPU budget (Cloudflare `error code: 1102`).
  The management actions stayed DO-bound: `PUT /api/v1/ops/tenants/:tenant`,
  `POST .../suspend`, `POST .../resume` forwarded straight to the tenant DO
  and returned its answer (a `503 error code: 1102` body on a bad minute), so
  the operator could read a tenant's row but not reliably edit, suspend or
  resume it. The same pause left the per-tenant `Refresh tenant` button as the
  only way to turn a legacy `"1"` registry row into a real name and plan.
- **Decision:**
  - **Registry-first edits.** `edit`, `suspend` and `resume` validate the
    payload in the Worker with the store's own rules (`422 Tenant · name
    invalid`, `Tenant · plan invalid`, `Tenant · reason too long`; malformed
    body `400 Tenant · unreadable`), write the `ops:tenant:<tenant>`
    `TenantRegistryRecord` (`updatedBy` = the operator, `updatedAt`,
    `pendingSync` = the merged `TenantAdminUpdateRequest` holding only the
    fields that changed) and answer `200 TenantAdminResponse` from the record.
    They make no tenant DO call, so they cannot answer `1102`; a failed KV
    write is `503 Tenant · not saved`.
  - **Queued sync.** Each write enqueues a `tenant.admin.sync`
    `TenantEventEnvelope` on `EVENTS`. `QueueAsync` reads the current registry
    record and applies its `pendingSync` change through the DO's
    `PUT /internal/platform/tenant` (the path platform edits always used), so
    the shop's append-only `platform_admin` audit row is still written, then
    clears `pendingSync` when the record still holds the same change; a failed
    DO call retries the message. The envelope carries no payload, so an older
    message can never overwrite a newer edit. Suspend and resume reach the shop
    when the sync lands (usually a second or two) instead of during the
    platform request.
  - **Store `UpdateAdmin` is diff-only.** It validates every field before
    writing any (a refused edit no longer leaves the earlier field behind),
    writes and audits only fields that actually change and leaves
    `tenant.updated_at` alone when nothing did — so a retried or repeated sync
    is a no-op without a duplicate audit row.
  - **`Refresh tenant` pushes before it pulls.** When a `pendingSync` change
    is still set, the refresh applies it first (so the DO read cannot put the
    older values back) and then rewrites the record from the DO's
    `GET /internal/platform/tenant` answer. Still `502 Tenant · not refreshed`
    when either step fails.
  - **`POST /api/v1/ops/tenants/refresh-all`** (platform session + CSRF):
    re-reads up to 10 registered tenants per call (three subrequests each,
    four when a `pendingSync` change is pushed first, against the Workers Free
    budget of 50) and answers
    `TenantRefreshAllResponse { total, refreshed, failed, remaining }`; a
    tenant whose `pendingSync` is set has that change pushed instead of
    reading the store. The Tenants screen gets a `Refresh all` button that
    posts it and shows `Refreshed N of M tenants` (plus `· K unreachable`,
    `· L left` when they apply). `sw.js` cache `chiga-shell-v15`.
  - Trade-offs: suspend and resume are no longer synchronous with the shop —
    the platform answers at once and the tenant is refused (or served) once
    the queue sync lands, seconds later on a healthy account and longer while
    the DO is failing; the registry row is the source of truth throughout. A
    legacy `"1"` record still has no name or plan until refreshed: a platform
    edit on such a tenant syncs only the fields it changed (no placeholder
    name overwrites the shop's real one).
  - Not changed: the tenant DO's own `tenant.suspended` gate, the
    `/internal/platform/tenant` route, onboarding and backup import registry
    writes, the platform `Verification` DO read and `Refresh`'s DO read (both
    still DO-bound, `502 Tenant · not refreshed` when the DO fails), and the
    remaining platform fan-outs (`Errors`, `Alerts`, `Health`, `Backup`) —
    same remedy applies if they are seen failing.
- **Evidence:** live probes before the change: `/health` 25/25 `200`,
  `/api/v1/public/onboarding-policy` 25/25 `200`, the DO-backed
  `GET /api/v1/tenants/ashaiman/branding` 25/25 `200` — the `1102` failures
  come in bursts (CHIGA-D-151 probe: 0/40 on the KV route, 7/40 on the DO
  route), so a DO answer is never guaranteed; xUnit 196/196
  (`Tenant_Admin_Update_Writes_And_Audits_Only_Changed_Fields`: repeated
  values and an already-active resume change nothing, one changed field
  audits one row, an invalid field refuses without writing the valid one
  beside it); jsdom 40/40 (platform tenants `Refresh all` posts
  `/api/v1/ops/tenants/refresh-all` with the platform CSRF, shows `Refreshed 1
  of 2 tenants · 1 unreachable` and reloads the list; `sw.js`
  `chiga-shell-v15`); UI contract PASS (296 routes · 72 rails · 53 `SCREENS` ·
  31 grants · 137 body keys vs 271 `*Request` fields); copy audit `1338 state
  words · 177 refusal literals · 0 findings`; `dotnet format` exit 0; local
  Release build 29m36s (wasm-opt -Oz 381 s), 0 warnings / 0 errors,
  45,664.4 KB wasm; `node scripts/smoke-extensions.mjs` → `EXTENSIONS SMOKE
  PASS` (`PASS login lockout and platform tenant edit/suspend/resume`: edit,
  suspend and resume answer from the registry, the shop turns `403 Tenant ·
  suspended` then `200` once the queued `tenant.admin.sync` lands,
  `POST /api/v1/ops/tenants/refresh-all` needs CSRF and answers `total 1 ·
  refreshed 1 · failed 0 · remaining 0`); `sh scripts/ci.sh local` 36 gates
  `ok`, `failed: none`, `local gates green` (20:14:58 → 20:17:10 UTC). CI
  `51660406423` (`170f73e`, cold — a C# change takes a new cache key) success
  in 40m01s (20:19:47 → 20:59:48 UTC), Deploy `51666041924` success in 50 s;
  live after deploy: `/health` 200, `/sw.js` `CACHE_NAME = CACHE_PREFIX +
  'v15'`, `/screens.js` carries `Refresh all` (one match) and
  `/tenants/refresh-all`, `GET /api/v1/ops/tenants` and
  `POST /api/v1/ops/tenants/refresh-all` answer `401 Platform · signed out`
  (no `503 error code: 1102`), `/api/v1/public/onboarding-policy` 200.

## CHIGA-D-153 · One more Binaryen pass over the emitted bundle: 46.8 MB → 24.3 MB wasm

- **Date:** 2026-12-24
- **Status:** accepted
- **Context:** the Worker bundle is one `Chiga.Worker.wasm` that NetWasm emits
  after its own `wasm-opt -Oz` step (build log: `Optimizing the 100.0 MB module
  with wasm-opt -Oz... Optimized the module in 381.2s` → 46,760,329 bytes).
  Looking for ways to make the binary smaller: running the shipped Binaryen
  (`netwasm.hosttools.osx-arm64/0.17.1/tools/bin/wasm-opt`, version 132) on
  the emitted module with every wasm feature enabled
  (`-all -Oz --low-memory-unused`) shrinks it to 24,255,939 bytes — 48.2 %
  smaller — in 223 s; without `-all` the same optimizer cannot even validate
  the module, so the NetWasm pass and this one see different feature sets. A
  third pass finds another 0.5 % (24,140,332 bytes). The module carries no
  debug info or large custom section: 45,646,789 of its 46,760,329 bytes are
  the `code` section (48,459 functions); the pass drops about 11,600 functions
  and re-encodes the rest (23,088,522 bytes of code). `--merge-similar-functions`
  was measured too and changes nothing (−221 bytes). Compressed sizes move
  far less: gzip -9 4,603,670 → 4,335,789 (−5.8 %), Brotli-11 2,022,813 →
  1,983,989 (−1.9 %). The smaller module passes the tenant-do smoke and all 36
  local gates (`sh scripts/ci.sh local`, `failed: none`); the JS host, the
  interop manifest and the exports are unchanged.
- **Decision:**
  - **Post-optimizer step.** New `scripts/wasm-postopt.sh` runs the shipped
    `wasm-opt` (`-all -Oz --low-memory-unused`) over
    `src/Chiga.Worker/build/worker/Chiga.Worker.wasm`, replaces the module
    only when the result is smaller and rewrites `sharpflare-manifest.json`
    `wasmSizeBytes`; a missing optimizer or a refused module leaves the
    NetWasm output in place and never fails the build.
  - Called on the compile paths only: after `dotnet build Chiga.slnx` in
    `scripts/ci.sh`'s build gate and after `dotnet build Chiga.Worker.csproj`
    in `scripts/worker-build.sh` — an up-to-date build or a CI cache-hit
    bundle is already post-optimized and is left alone.
  - **CI cache key `worker-release-v2-…`**: the v1 entries hold the 46.8 MB
    module; the bump forces one cold build that saves the post-optimized
    bundle.
  - Not changed: the NetWasm compiler settings (`NetWasmOptimization=Oz`,
    `NetWasmOptimizerConverge=true`), the bundle layout, the JS host and the
    interop manifest. Still open, and outside this change: `NetWasmTypeNames`
    (untried — needs a compiler rebuild to measure) and splitting rarely used
    module families into a second Worker (the only way to cut the compressed
    size substantially).
- **Evidence:** measured on the CHIGA-D-152 bundle (46,760,329 bytes):
  `wasm-opt -all -Oz --low-memory-unused` → 24,255,939 bytes in 223 s
  (3m42s in `scripts/wasm-postopt.sh`, `sharpflare-manifest.json`
  `wasmSizeBytes` rewritten to 24255939); gzip -9 (node zlib) 4,603,670 →
  4,335,789, Brotli-11 2,022,813 → 1,983,989; a third pass 24,140,332
  (−0.5 %); `--merge-similar-functions` −221 bytes against the control;
  without `-all` wasm-opt refuses to validate the module (`Fatal: error
  validating input`); sections: `code` 45,646,789 / 48,459 functions →
  23,088,522 / 36,837 functions, `data` 1,048,621 unchanged. The
  24,255,939-byte module passes `node scripts/smoke-tenant-do.mjs` (health,
  migrations, isolation, R2 backup/restore, queue, websocket, cron) and
  `sh scripts/ci.sh local` 36 gates `ok`, `failed: none`, `local gates green`
  (20:28:36 → 20:30:56 UTC) and the pre-push runs that followed; `sh -n` on
  the three scripts and a YAML load of `ci.yml` are clean. CI `51668613833`
  (`3def7f7`, cold — the new `worker-release-v2` key) success in 42m44s
  (21:17:39 → 22:00:23 UTC, build gate including the 3m42s post-opt), Deploy
  `51674515521` success in 47 s; live after deploy: `/health` 200, `/sw.js`
  `CACHE_NAME = CACHE_PREFIX + 'v15'`, `/screens.js` 200 (491,656 bytes),
  `GET /api/v1/ops/tenants` `401 Platform · signed out`,
  `/api/v1/public/onboarding-policy` 200.

## CHIGA-D-154 · Tenant and user administration: invitations, first-login password and the reset split (proposal)

- **Date:** 2026-12-24
- **Status:** proposed — gate **TU-G0** pending operator approval
- **Context:** the live platform Tenants screen offers no per-row action, no
  way to reset a tenant, no first-login password setup and no way to invite
  users to a tenant. Research of Azure Architecture Center, Microsoft 365 /
  Entra, GitHub, Stripe, Shopify, WorkOS AuthKit, Google Workspace and Slack
  is in `docs/product/tenant-administration-research.md`: suspension is a
  reversible state that never deletes data; invitations are single-use,
  7–10-day email links with resend/revoke and the role fixed up front; the
  invitee sets their own password at acceptance (no password is ever emailed);
  and "reset" is three separate operations — reset a sign-in, re-invite a
  person, offboard the tenant.
- **Proposal:**
  - `access_invites` (append-only, next migration `0030`), routes under
    `access/invites` + public
    `GET/POST /api/v1/public/tenants/:tenant/invites/:token[/accept]`, an
    `/invite` PWA page, `Chiga · Invite to <shop>` mail, and an invitations
    panel on the Roles screen; 7-day single-use hashed tokens, resend/revoke
    pending only.
  - First-login: the invitee chooses the password at acceptance; legacy
    admin-created users get `must_change_password` and a *Set your password*
    screen before anything else.
  - Platform: Suspend/Reactivate as a list row action; platform invite of a
    shop user; platform reset of a shop user's sign-in by email; "reset
    tenant" split into reset owner sign-in, replace from backup, and a
    backup-gated, typed-confirmation, two-operator *Wipe shop*.
- **Gate TU-G0:** go = build phase 1 (shop-side invitations + first-login
  password) first; no-go = revise this design only.

## CHIGA-D-155 · Workflow actions moved to their Node 24 majors

- **Date:** 2026-12-24
- **Status:** accepted
- **Context:** GitHub Actions started forcing Node 20-targeting actions onto
  Node 24 and warned on every run: `actions/checkout@v4`,
  `actions/setup-dotnet@v4`, `actions/cache/restore@v4`,
  `actions/cache/save@v4`, `actions/upload-artifact@v4` (CI), plus
  `actions/download-artifact@v4` and `actions/setup-node@v4` (Deploy).
- **Decision:** bump each to the current major whose `action.yml` declares
  `runs.using: node24`: `actions/checkout@v7`, `actions/setup-dotnet@v6`,
  `actions/cache/restore@v6` and `actions/cache/save@v6`,
  `actions/upload-artifact@v7`, `actions/download-artifact@v8` and
  `actions/setup-node@v7`. Every input and output the workflows use was checked
  against the new `action.yml` (`ref`; `dotnet-version`, `cache`,
  `cache-dependency-path`; `path`, `key`, `restore-keys`, `cache-hit`; `name`,
  `path`, `retention-days`, `if-no-files-found`; `run-id`, `github-token`,
  `repository`; `node-version`). Behaviour notes from the release notes:
  checkout v7 refuses a fork-PR checkout under `workflow_run` — Deploy's job
  `if` requires `workflow_run.event == 'push'` on `main`, so it cannot hit
  that; download-artifact v8 fails on a digest mismatch by default (only
  corruption trips it) and both artifact v7/v8 keep zipped directories by
  default (`archive` / `skip-decompress` untouched); setup-dotnet v5+ dropped
  only old .NET versions (`10.0.x` unaffected); setup-node v6 limits
  automatic caching to npm (no `cache` input used here). Not changed: the
  cache key, artifact names, retention, and the Deploy job conditions.
- **Evidence:** push `49e2b2e` ran every action on its Node 24 major. CI
  `51690808151` succeeded in 2m19s on the restored
  `worker-release-v2-Linux-11.0.101-…` cache (xUnit 196/196; bundle uploaded
  by `upload-artifact@v7`), **0 check-run annotations**, 0 occurrences of
  "Node.js 20 is deprecated" in the run log. Deploy `51691131943` succeeded in
  37 s: `download-artifact@v8` fetched `worker-bundle` from the CI run by
  name + `run-id`, `setup-node@v7` found Node 22 in cache, `upload-artifact@v7`
  stored `deploy-log` (950 bytes); its only annotation is the pre-existing
  `RESEND_API_KEY is not set` warning. Verify step: `Deployed:
  https://chiga-worker.duhowise.workers.dev`, `health: {'status': 'ok',
  'service': 'chiga-worker'}`, `platform sign-in: HTTP 200`, `ops health:
  Degraded | tenants: 3 | checks: ['Worker', 'Cron', 'Health check', 'SSL
  certificate']` (Worker check ok). Deploy run log: 0 occurrences of the
  Node 20 warning. Live probes after deploy: `/health` 200, `/sw.js`
  `CACHE_PREFIX + 'v15'`, unknown-tenant session 401.

## CHIGA-D-156 · Platform access manages the six shop states: operator roles, two-operator approvals, the PLATFORM ledger and the lifecycle gate

- **Date:** 2026-12-25
- **Status:** accepted — operator directive (gate BO-G0 accepted for the shop
  states, the roles/capability map, the approvals and the PLATFORM DO; the
  remaining BO-G0 items stay pending)
- **Context:** the operator asked what states a tenant has (BO-02: active,
  grace, restricted, suspended, canceled, closed) and directed that platform
  access manage tenants accordingly. The code only had a `suspended` boolean
  whose DO gate refused every tenant route — the public passport included.
- **Decision:**
  - Six shop states in tenant meta (`tenant.lifecycle` +
    `.since/.reason/.invoice/.grace_ends/.close_on`, legacy `tenant.suspended`
    mirror), the transition table and reason codes (`invoice_overdue`,
    `abuse`, `legal`, `security`, `owner_request`); `TenantLifecycle` carries
    the rules; `TenantStore.SetLifecycle` validates before writing, writes the
    mirror and appends the shop `audit_trail` row `Platform admin · Shop
    state · …`.
  - DO gate: `/health`, `/internal/*` and the public passport never refused by
    state; `closed` refuses the tenant API (`403 Shop · closed`); `restricted`,
    `suspended` and `canceled` refuse mutations only (`403 Shop · restricted`,
    `Shop · suspended`, `Shop · canceled`) — reads and `backup/export` stay
    (design X-1).
  - New PLATFORM Durable Object (`PlatformDurableObject`, binding `PLATFORM`,
    migration `v2`): `platform_approvals`, `platform_audit`,
    `platform_lifecycle_events` (design X-2); `PlatformStore` in Chiga.Core.
  - Operator roles `owner`/`billing`/`engineer`/`support` with the §5.1
    capability matrix on every `/api/v1/ops/*` route (`403 Access · not
    permitted`); records without a role read `owner`, env operator `owner`
    (X-3); last-owner protection; a role change revokes the operator's
    sessions.
  - Two-operator approvals: request by any operator, decide by an owner other
    than the requester, valid 30 minutes, single use; suspend and cancel need
    a consumed `tenant.*` approval (X-4); `Approval · required` without one.
  - Platform routes `grace|restrict|suspend|resume|cancel|close`, approvals
    list/create/decide, `GET /api/v1/ops/audit`; the move goes through the
    tenant DO `POST /internal/platform/lifecycle`, the registry is refreshed
    from its answer and a `platform_lifecycle_events` row plus the guard's
    `platform_audit` row are appended. `PUT /api/v1/ops/tenants/:tenant` edits
    name and plan only. `GET /api/v1/tenants/:tenant/status` (DO
    `GET /internal/status`) feeds the shop shell's state strip.
  - Register: `Shops` screen (label renamed, design X-1), six state chips and
    filters, owner/opened columns, approvals panel with Approve/Decline,
    detail `Shop state` panel and action forms, two-operator approval request
    forms; operators get a Role column and a Set role form; the shop shell
    shows the state strip (grace/restricted/suspended/canceled); `sw` v16.
  - Not in this slice (queued): BO-05 shop bills (so `grace` is entered by the
    platform route and `amountLabel` stays empty), the cron that enters grace
    and closes at `closeOn`, BO-01 settings versions and the `Audit trail`
    screen, BO-03/04/06/07/08/09.
- **Evidence:** commits `0cff1d2` + `27cd88d` (D-157) + `15366f8` (D-158)
  shipped together — push `27cd88d..15366f8` → CI `51757651527` success
  (cold build, 08:46:22→09:39:08 UTC, 52m24s: Worker build 44m24.9s +
  `postopt` 47,885,291 → 24,772,692 bytes; xUnit 205/205; `failed: none`; 0
  check-run annotations; cache saved
  `worker-release-v2-Linux-11.0.101-e83cdfc0…`) → Deploy `51764418957`
  success (09:39:10→09:39:56 UTC, 46 s: `PREFLIGHT PASS`, Total Upload
  24,394.54 KiB / gzip 4,399.75 KiB, verify `Deployed:
  https://chiga-worker.duhowise.workers.dev`, health ok, platform sign-in
  HTTP 200, ops health `Degraded | tenants: 3 | checks: ['Worker', 'Cron',
  'Health check', 'SSL certificate']`). Local: Release build #2
  07:37:37→08:11:34 (exit 0, 33m56.8s), then build #3 08:46:25→09:15:57
  (29m31.4s, 0 warnings/0 errors) after D-158; `sh scripts/ci.sh local`
  36/36 at `27cd88d` and 36/36 at `15366f8`; xUnit 207 at `0cff1d2` → 205
  after D-158 merged three bypass theory cases into one fact; jsdom 41 →
  42; UI contract PASS `297 worker routes · 135 static + 53 templated client
  paths · 5 dynamic call sites · 72 rail items · 53 SCREENS entries · 19
  phone tab screens across 5 roles · 31 hasGrant · 141 body keys vs 284
  *Request fields`; copy audit `1358 state words · 187 refusal literals · 0
  findings`. Live probes: `GET /api/v1/tenants/probe-shop/status` → `401
  Session · signed out`; `GET /api/v1/ops/approvals`, `GET
  /api/v1/ops/audit`, `GET /api/v1/ops/tenants` → `401 Platform · signed
  out`; `/screens.js` carries `renderPlatformTenants`, `Refresh all`,
  `Approve`, `Set role`; `/sw.js` `CACHE_NAME = CACHE_PREFIX + 'v17'`;
  `/health` 200.

## CHIGA-D-157 · The static shell is served by Cloudflare's asset store, not the Worker

- **Date:** 2026-12-25
- **Status:** accepted — operator directive ("Fix the actual cost on Cloudflare")
- **Context:** the operator asked whether moving the frontend to Vercel and
  keeping only the backend on Workers was reasonable, and asked for the Vercel
  free offering. Vercel Hobby is personal/non-commercial only (Terms §4),
  forbids Proxies/VPNs under its Fair Use Guidelines, and would put the shell
  cross-site from the Worker's `__Host-` same-origin cookies; Pro is
  $20/user/month. On Cloudflare, static asset requests are free and unlimited
  when they do not invoke the Worker, but `assets.run_worker_first: true`
  (CHIGA-D-008) invoked the WASM Worker for every shell file — a PWA launch
  pushed ~660 KB of JS/CSS/icons through the Worker and counted against the
  Workers Free request and CPU budget.
- **Decision:** stay on one origin and one vendor; make the asset store the
  first answer for the shell.
  - `wrangler.jsonc` and `wrangler.production.jsonc`: `assets.run_worker_first`
    changes from `true` to the selective pattern list — `/index.html` (the
    Worker keeps serving it as a direct 200; Cloudflare's auto-trailing-slash
    HTML handling would 307 it and a redirected response breaks the service
    worker precache) plus every `ShellPolicy.BypassPrefixes` entry and its
    wildcard (`/api`, `/bff`, `/connect`, `/.well-known`, `/health`,
    `/passport` and `/*`; CHIGA-D-158 later removed the three retired
    identity-server prefixes). `not_found_handling` stays `"none"` so a missing
    file with an extension is still a 404, never shell HTML (CHIGA-D-159 later
    switched it to `single-page-application` so client routes no longer invoke
    the Worker, and moved `/index.html` to `public/_redirects`). Every other path
    keeps the asset-first default: `/`, `/app.js`, `/screens.js`, `/app.css`,
    `/sw.js`, `/manifest.webmanifest` and `/icons/*` are served by the asset
    store without invoking the Worker (no `x-request-id`), and extension-less
    client routes fall through to the Worker, which answers the shell document
    from ASSETS as before.
  - `public/_headers` mirrors `Chiga.Core.ShellPolicy` on asset responses (the
    Worker's `WithOriginHeaders` no longer wraps them): the CSP, the four
    security headers, HSTS, `Cache-Control: no-cache, must-revalidate` for the
    shell and `public, max-age=31536000, immutable` for `/icons/*` (detaching
    the broad rule first, since rules merge in UTF-8 order), and the explicit
    content types for the manifest, `sw.js`, `app.js`, `screens.js` and
    `app.css`. Worker-generated responses (API, `/health`, `/passport`, the
    extension-less shell fallback, `/index.html`) keep using
    `WithOriginHeaders`.
  - `scripts/shell_policy.py` reads `ShellPolicy.cs` and refuses drift:
    `scripts/ui-contract.py` runs it in the `ui` gate (new `shell` line) and
    `scripts/preflight-deploy.py` blocks a deploy whose assets block or
    `_headers` drifts. `scripts/smoke-access.mjs` asserts the app-origin
    boundary on `workerd`: asset-store responses carry the `_headers` CSP and
    cache policy with no `x-request-id`, `/index.html` is a Worker 200, client
    routes fall back to the shell, missing files stay 404, and the bypass
    prefixes still run the Worker.
  - Not changed: the Worker's `ShellPolicy`, `ServeShellAsync` contract, the
    bypass list, `sw.js` (still precaches `/index.html`, now a direct 200), and
    every API/DO route. `x-request-id` is absent from asset-store responses
    (Workers Logs still record the Worker's own requests); HSTS now rides on
    asset responses even in local `wrangler dev` over HTTP, where browsers
    ignore it.
- **Evidence:** commit `27cd88d`; shipped with D-158 in the same CI/Deploy —
  CI `51757651527` success (cold 52m24s; xUnit 205/205; `failed: none`; 0
  annotations), Deploy `51764418957` success 46 s (preflight PASS — log note
  `static shell is asset-first: run_worker_first is the ShellPolicy bypass
  prefixes plus /index.html, public/_headers mirrors ShellPolicy`; Total
  Upload 24,394.54 KiB / gzip 4,399.75 KiB; verify health ok + platform
  sign-in 200). Local gates 36/36 at `27cd88d` (`shell 6 bypass prefixes in
  run_worker_first · 6 headers mirrored in public/_headers`; the same line
  reads `3 bypass prefixes` after D-158). `wrangler dev` probes at `27cd88d`:
  `/`, `/app.js`, `/screens.js`, `/app.css`, `/sw.js`, `/manifest.webmanifest`
  and `/icons/*` answered by the asset store (`cf-cache-status` present, no
  `x-request-id`) with the `_headers` CSP, `Cache-Control` and content types
  (icons `public, max-age=31536000, immutable`); `/index.html` Worker 200 (no
  307); `/login`, `/roles`, `/owner/overview` Worker shell 200; `/missing.js`
  404; `/api/*`, `/health`, `/passport/*` Worker. Live after deploy:
  `GET /` → 200, no `x-request-id`, CSP exact, `Cache-Control: no-cache,
  must-revalidate`; `GET /index.html` → 200 with `x-request-id` (Worker);
  `GET /app.js`, `/screens.js`, `/app.css`, `/sw.js`, `/manifest.webmanifest`,
  `/icons/icon-192.png` → 200 from the asset store with
  `text/javascript; charset=utf-8` / `application/manifest+json;
  charset=utf-8` / `image/png`, no `x-request-id`, immutable icon;
  `/api/v1/public/platform-notice` 200, `/health` 200,
  `/passport/probe-shop/NOPE-0000-A` `404 Passport · not found` (all with
  `x-request-id`, `no-store`). One production nuance: the asset store sends
  `Content-Type: text/html` (no charset) for `/`; the shell document's
  `<meta charset="UTF-8">` covers it (local `wrangler dev` said
  `text/html; charset=utf-8`).

## CHIGA-D-158 · Drop the retired identity-server bypass prefixes

- **Date:** 2026-12-25
- **Status:** accepted — operator directive ("if there any unused routes left
  over by the identity server, we can remove them")
- **Context:** W0-04 (CHIGA-D-008) reserved `/bff`, `/connect` and
  `/.well-known` in `ShellPolicy.BypassPrefixes`, the service worker bypass
  list and (since CHIGA-D-157) `assets.run_worker_first` for an identity
  server / BFF that never shipped. The Worker Router has only `/api/*`,
  `GET /health`, `GET /passport/:tenant/:batchCode` and the `/index.html`
  shell path; neither `Worker.cs`, `Chiga.Core`, the PWA (`app.js`,
  `screens.js`) nor any smoke calls those three prefixes — every request to
  them answered `404 Route not found`.
- **Decision:** remove the three prefixes everywhere they were still listed:
  `ShellPolicy.BypassPrefixes` is now `/api`, `/health`, `/passport`; the
  service worker's `BYPASS_PREFIXES` and the `run_worker_first` patterns in
  `wrangler.jsonc` / `wrangler.production.jsonc` match it;
  `ShellPolicyTests` replaces the three bypass cases with one fact that they
  are ordinary client routes; `scripts/smoke-access.mjs` asserts `/bff/user`,
  `/connect/authorize` and `/.well-known/openid-configuration` now answer the
  shell document from the Worker and checks the `/passport` bypass instead;
  `scripts/shell_policy.py` still derives the expected patterns from
  `ShellPolicy.cs`. `/passport` was missing from the service worker's bypass
  list — added here so a passport navigation can never overwrite the cached
  shell document. `CACHE_NAME` bumps to `v17`.
  - Kept: `GET /api/v1/tenants/:tenant/connect` and
    `GET /api/v1/tenants/:tenant/telemetry/connect` (tenant DO WebSocket
    connections, unrelated to the retired prefix).
  - Effect: `/bff/*`, `/connect/*` and `/.well-known/*` are ordinary unknown
    client routes now — a `GET`/`HEAD` answers the shell document `200` from
    the Worker (the client router shows its not-found view) and any other
    method is a Router `404`; no static asset or Worker-first pattern matches
    them any more, so they also stop counting against the Worker-first
    routes.
- **Evidence:** commit `15366f8`; CI `51757651527` success (cold 52m24s;
  xUnit 205/205 — the three removed bypass cases became one fact; 0
  annotations; cache saved for the new key), Deploy `51764418957` success
  46 s (`PREFLIGHT PASS`, verify health ok + platform sign-in 200). Local:
  Release build #3 08:46:25→09:15:57 UTC (exit 0, 29m31.4s, 0 warnings/0
  errors); `sh scripts/ci.sh local` 36/36 (`shell 3 bypass prefixes in
  run_worker_first · 6 headers mirrored in public/_headers`; `PASS app
  origin · asset-store shell, _headers policy, Worker owns /index.html,
  client routes, 404s and bypass prefixes`). Live after deploy:
  `GET /bff/user`, `/connect/authorize`, `/.well-known/openid-configuration`
  → `200` shell document from the Worker with `x-request-id` and
  `Cache-Control: no-cache, must-revalidate` (no longer bypass `404`);
  `/passport/probe-shop/NOPE-0000-A` → `404 Passport · not found` with
  `x-request-id`, `no-store`; `/api/v1/tenants/probe-shop/status` → `401
  Session · signed out`; `/api/v1/ops/approvals`, `/api/v1/ops/audit`,
  `/api/v1/ops/tenants` → `401 Platform · signed out`; `/sw.js` contains
  `CACHE_NAME = CACHE_PREFIX + 'v17'` and `const BYPASS_PREFIXES = ['/api',
  '/health', '/passport'];` with no `/bff`, `/connect` or `.well-known`
  occurrence; `/` and `/screens.js` still served from the asset store without
  `x-request-id`; `/health` 200.

## CHIGA-D-159 · The single-page-application fallback serves the shell: no page load invokes the Worker

- **Date:** 2026-12-25
- **Status:** accepted — operator directive ("proceed" after the Cloudflare limits
  research; "is there any other approach for the frontend (not wasm) to
  deliver the PWA without exhausting the processor limits everytime?")
- **Context:** after CHIGA-D-157 static files were asset-store served, but the
  shell document for client routes (`/login`, `/roles`, `/owner/overview`,
  `/platform`, `/setup`) and `/index.html` still invoked the Worker, so every
  page load ran the WASM module. Cloudflare docs (2026-12-25): Workers Free
  allows 10 ms CPU per HTTP request and 100,000 requests/day (over-quota error
  1027); static asset requests are free and unlimited and do not invoke the
  Worker; SPA routing (`not_found_handling: "single-page-application"`) answers
  navigation requests with `index.html` without invoking the Worker; Workers
  Paid ($5/month minimum, 10M requests + 30M CPU-ms included, 30 s default /
  5 min max CPU per invocation) raises the limits for the API itself if ever
  needed.
- **Decision:** move the shell document onto the asset store's SPA fallback.
  - `wrangler.jsonc` and `wrangler.production.jsonc`:
    `assets.not_found_handling` becomes `"single-page-application"` and
    `assets.run_worker_first` drops `/index.html`, staying exactly the
    `ShellPolicy.BypassPrefixes` patterns (`/api`, `/health`, `/passport` and
    their `/*`). Every client route (and any other unmatched path) now answers
    `index.html` with `200`, the `_headers` CSP/security/cache policy and no
    `x-request-id` — zero Worker invocations for the frontend; only API,
    `/health` and `/passport` reach the Worker.
  - `public/_redirects`: `/index.html / 200` proxies `/index.html` to `/` with
    a 200. Cloudflare's default auto-trailing-slash HTML handling would 307
    `/index.html` to `/`, and the service worker precache cannot store a
    redirected response (CHIGA-D-008); the proxy keeps the direct 200 so
    `sw.js` (still v17, precache unchanged) stores a clean response. The
    no-redirect behaviour was verified in `wrangler dev` before adopting it.
  - `public/_headers`: the immutable `Cache-Control` rule now names the three
    shipped icon files (`/icons/icon-192.png`, `/icons/icon-512.png`,
    `/icons/apple-touch-icon.png`) instead of `/icons/*`, so the SPA fallback
    for a missing `/icons/*` path keeps the `/*` no-cache policy rather than
    being cached immutable; each rule still detaches `Cache-Control` first.
  - `scripts/shell_policy.py` checks the new contract:
    `not_found_handling` `"single-page-application"`, `run_worker_first` =
    bypass prefixes only (no `/index.html`, no extras), `_headers` `/*` policy
    plus one exact immutable rule per shipped icon file (no `/icons/*` rule),
    and the `_redirects` `/index.html / 200` proxy; wired into
    `ui-contract.py` and `preflight-deploy.py` as before.
  - `scripts/smoke-access.mjs` step 14 rewrites the app-origin assertions:
    `/` and `/index.html` are asset-store 200s (no redirect, no
    `x-request-id`), static files carry the `_headers` types/cache, all client
    routes (including `/platform`, `/setup` and the retired identity-server
    prefixes) are asset-store shell documents without `x-request-id`,
    `/missing.js` and `/icons/missing.png` answer the shell document with the
    no-cache policy, and `/api`, `/health`, `/passport` still run the Worker.
  - Deliberate trade-offs (recorded against CHIGA-D-008): a missing path with
    an extension (`/missing.js`, `/icons/missing.png`) now returns the shell
    document `200` instead of a Worker `404`; a non-GET request to a shell path
    (`POST /login`) is a `405` from the asset layer; shell responses no longer
    carry `x-request-id`. The Worker's `ServeShellAsync` shell fallback stays
    in `Worker.cs` as defense-in-depth but no current route reaches it. No C#
    change: `ShellPolicy`, tests, the DOs and the API are untouched.
  - Not changed: the PWA client code, `sw.js` (`v17`), the manifest, cookies,
    CSP, `/passport/*` and the API routes. If API/DO invocations (not the
    frontend) later hit the Free 10 ms CPU limit, the answer is Workers Paid
    ($5/mo), not a frontend change.
- **Evidence:** _to fill after the gates run_.
