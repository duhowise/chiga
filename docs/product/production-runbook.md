# Production runbook · deploy · secrets · rollback · monitoring

Flow follows the SharpFlare deploying guide: Wrangler for `dev` and `deploy`
(`cf` may be used for account/resource management), binding ids in
`wrangler.jsonc`, secrets via `wrangler secret put` (or `--secrets-file` in
CI).

## Deploy from GitHub Actions

`.github/workflows/deploy.yml` deploys the Worker to Cloudflare
(`chiga-worker`) after the `CI` workflow succeeds on `main`, or on manual
`workflow_dispatch`. **Build once** (`CHIGA-D-115`): a push to `main` makes CI
upload the bundle it tested as the `worker-bundle` artifact, and the Deploy
that follows downloads that artifact instead of compiling the Worker again;
only `workflow_dispatch` builds the Worker itself. It deploys
`wrangler.production.jsonc` (rendered with the account's KV ids), never the
local `wrangler.jsonc`. `--var CHIGA_FIXTURE_LOAD:false` is always passed.
Cloudflare resources are
provisioned as part of the release: nothing has to be created by hand before
the first deploy.

Both `CI` and `Deploy` run on GitHub-hosted Linux (`runs-on: ubuntu-latest`,
2-core / 8 GB RAM / 14 GB SSD for a private repository on the Free plan). The
NetWasm Release compile peaks around 7.3 GB of native memory inside `nwc`, so
both workflows install an **8 GB swap file** (`/mnt/swapfile`) before any
Release build — without it the 8 GB runner was shut down mid-build
(CHIGA-D-112); with the swap file the build completes (`CHIGA-D-116`). The
self-hosted Mac runner (`chiga-mac-m1`) stays installed and documented below
as a fallback; switching back is only a `runs-on:` change.

Add these repository secrets (Settings → Secrets and variables → Actions):

| Secret | Value |
| --- | --- |
| `CLOUDFLARE_API_TOKEN` | API token: Account → Workers Scripts: Edit, Workers KV Storage: Edit, Workers R2 Storage: Edit, Queues: Edit |
| `CLOUDFLARE_ACCOUNT_ID` | Cloudflare account id |
| `PLATFORM_OPERATOR_LOGIN` | platform operator login (Worker secret) |
| `PLATFORM_OPERATOR_PASSWORD` | platform operator password (Worker secret) |
| `PLATFORM_OPERATOR_NAME` | platform operator display name (Worker secret) |

The workflow:

1. fails immediately when any secret above is missing;
2. calls `scripts/ensure-cloudflare-resources.py` — create-if-missing for the
   KV namespaces `chiga-passports` / `chiga-ops`, the R2 bucket `chiga-backups`
   and the queue `chiga-events`; existing resources are reused and the KV ids
   are exported to `GITHUB_ENV` as `PASSPORTS_KV_ID` / `OPS_KV_ID`;
3. renders `src/Chiga.Worker/wrangler.production.jsonc` with those ids into
   `wrangler.production.rendered.jsonc` (`scripts/render-wrangler-production.py
   --strip-build`: the `<render:strip>` block holding `build.command` is
   dropped so Wrangler does not recompile the Worker);
4. gets the bundle from CI — on the `workflow_run` path it downloads the
   `worker-bundle` artifact of that CI run into `src/Chiga.Worker/build/worker`
   (`permissions: actions: read`) and stamps its timestamps so the staleness
   check passes; on `workflow_dispatch` it builds `src/Chiga.Worker/
   Chiga.Worker.csproj -c Release -p:NetWasmOptimization=Oz`;
5. runs `scripts/preflight-deploy.py` against the rendered config and bundle;
6. writes the three platform operator values to `$RUNNER_TEMP/chiga-secrets.json`
   (never the workspace) and runs `npx wrangler deploy --config
   wrangler.production.rendered.jsonc --var CHIGA_FIXTURE_LOAD:false
   --secrets-file "$RUNNER_TEMP/chiga-secrets.json"` — one upload carries the
   code, the static assets and the encrypted operator secrets;
7. verifies `GET /health` → `{"status":"ok"}`, signs in as the platform
   operator at `POST /api/v1/ops/sessions`, and checks `GET /api/v1/ops/health`
   reports the `Worker` check `Healthy`;
8. uploads `deploy-log` as an artifact when the job ends.

The first run creates the Worker; tenant schema migrations apply lazily on the
first request to each tenant's DO (Deploy step 4), and the daily cron starts on
its own schedule.

### Self-hosted runner (fallback, not used since CHIGA-D-116)

GitHub's actions/runner (2.339.1) lives on the operator's Mac, outside the
repository, and runs as a launchd service:

```sh
mkdir -p ~/actions-runner-chiga && cd ~/actions-runner-chiga
curl -sSL -o runner.tar.gz \
  https://github.com/actions/runner/releases/download/v2.339.1/actions-runner-osx-arm64-2.339.1.tar.gz
tar xzf runner.tar.gz
./config.sh --unattended --url https://github.com/duhowise/chiga \
  --token <registration-token> --name chiga-mac-m1 \
  --labels chiga-release --work _work
./svc.sh install && ./svc.sh start && ./svc.sh status
```

`<registration-token>` comes from Settings → Actions → Runners → New
self-hosted runner (or `POST
/repos/duhowise/chiga/actions/runners/registration-token`).
`./svc.sh stop && ./svc.sh uninstall && ./config.sh remove --token
<remove-token>` removes it.

The workflows do not use `actions/setup-python`: `ubuntu-latest` ships
`python3`, and on the self-hosted macOS runner that action hard-codes
`/Users/runner/hostedtoolcache` and fails with `mkdir: /Users/runner:
Permission denied`. `actions/setup-node` and `actions/setup-dotnet` work as
usual on both.

## Authenticate

1. Interactive local deploys: `npx wrangler login`.
2. CI/CD: export `CLOUDFLARE_API_TOKEN` and `CLOUDFLARE_ACCOUNT_ID`. The token
   needs **Account → Workers Scripts: Edit**, plus **Workers KV Storage: Edit**,
   **Workers R2 Storage: Edit** and **Queues: Edit** to provision the bindings
   below. Workers Free includes Queues (10,000 operations/day), SQLite-backed
   Durable Objects, 5 cron triggers per account, 100,000 requests/day and a
   64 MiB uncompressed Worker size limit with no compressed limit (Workers
   Paid is also 64 MiB uncompressed, with no compressed limit — Cloudflare
   Workers limits, 2026-12-17). What Workers Free does not cover is CPU time:
   10 ms per request (Paid: 5 min, default 30 s), which the PBKDF2 password
   paths do not fit (`CHIGA-D-113`). Access therefore also accepts a
   browser-stretched prehash (`CHIGA-D-114`): the PWA derives PBKDF2-SHA256 at
   600,000 iterations with WebCrypto and the Worker stores
   `prehash-sha256$salt$hash` verified by one salted SHA-256, so prehash
   sign-ins run no KDF in the Worker; legacy `pbkdf2-sha256$…` rows still
   verify through PBKDF2 and upgrade when a sign-in carries both credentials.
   The account also needs a **workers.dev subdomain** (Dashboard → Workers
   onboarding); `wrangler deploy` fails with `You need to register a
   workers.dev subdomain before publishing to workers.dev` until one exists
   (account `duhowise` registered `duhowise`, 2026-12-21).

   The same 10 ms budget limits what one invocation may do: a tenant DO call
   or a fan-out across tenant DOs can tip over it and Cloudflare answers
   `error code: 1102` (HTTP 503, `text/plain`, no `x-request-id`). Platform
   views therefore do not fan out to tenant DOs (`CHIGA-D-151`):
   `GET /api/v1/ops/telemetry` aggregates the R2 snapshots each tenant DO
   writes at `ops/telemetry/<tenant>.json` after an ingest (throttled by
   `CHIGA_TELEMETRY_SNAPSHOT_SECONDS`, default 60 s, local 0), and
   `GET /api/v1/ops/tenants[/:tenant]` reads the `ops:tenant:<tenant>`
   `TenantRegistryRecord` in `OPS` KV — press `Refresh tenant` (or
   `POST /api/v1/ops/tenants/:tenant/refresh`) to pull the admin row from the
   DO again, or `Refresh all` (`POST /api/v1/ops/tenants/refresh-all`) to
   re-read up to 12 registered tenants in one call (press again for the rest).
   Platform `Edit tenant`, `Suspend` and `Resume` write the registry record in
   the Worker and queue the tenant DO sync (`tenant.admin.sync`), so they
   answer without a tenant DO call; the shop sees a suspend or resume once
   that sync lands, usually a second or two. A tenant with a sync still
   pending is pushed by `Refresh tenant` or `Refresh all` before its store is
   read. The `Errors`, `Alerts`, `Health` and `Backup` platform views still
   call tenant DOs and can still answer `1102` on Free.

## Provisioning (first deploy)

The deploy workflow provisions the account resources itself — nothing has to
be created by hand for a CI release. `scripts/ensure-cloudflare-resources.py`
calls the Cloudflare API with the same token and creates whatever is missing
(idempotent: existing resources are found by title/name and reused):

1. KV namespace `chiga-passports` (binding `PASSPORTS`) and `chiga-ops`
   (binding `OPS`) — the script exports their ids as `PASSPORTS_KV_ID` /
   `OPS_KV_ID` to `GITHUB_ENV` for the renderer.
2. R2 bucket `chiga-backups` (binding `BACKUPS`).
3. Queue `chiga-events` (binding `EVENTS`).
4. `PLATFORM_OPERATOR_LOGIN`, `PLATFORM_OPERATOR_PASSWORD`,
   `PLATFORM_OPERATOR_NAME` — stored as GitHub secrets and pushed as Worker
   secrets by the deploy workflow; for a local deploy use
   `npx wrangler secret put <NAME>` (values are never committed and never
   logged).
5. `src/Chiga.Worker/wrangler.production.jsonc` is the production template: a
   copy of `wrangler.jsonc` with the local `vars` block and `watch_dir`
   removed and the two KV ids left as placeholders (`__PASSPORTS_KV_ID__`,
   `__OPS_KV_ID__`). `scripts/render-wrangler-production.py` substitutes the
   ids into `wrangler.production.rendered.jsonc` (gitignored); on a workstation
   run `eval "$(python3 scripts/ensure-cloudflare-resources.py --export)"`
   first so the two ids come from the account. Do not deploy the local
   `wrangler.jsonc` unchanged: its `CHIGA_FIXTURE_LOAD: "true"` enables the
   demo fixture routes (`/fixture/load`, `/dispatch/summary`,
   `/settlement/trips`).

## Preflight

Render the production config from the KV ids first:

```sh
PASSPORTS_KV_ID=<32-hex> OPS_KV_ID=<32-hex> \
  python3 scripts/render-wrangler-production.py
```

`python3 scripts/preflight-deploy.py --config
src/Chiga.Worker/wrangler.production.rendered.jsonc` checks the production
config (real 32-hex KV ids, fixture flag absent, bindings present) and the
bundle (raw size against `--limit-mb`, default 64). It exits non-zero on any
blocker; never deploy while it reports one. The 64 MiB limit is measured
uncompressed and is the same on Workers Free and Workers Paid; there is no
compressed limit (Cloudflare Workers limits, 2026-12-17). Preflight checks
`Chiga.Worker.wasm` alone — a lower bound on the upload (latest measured:
40.9 MiB raw / 3.99 MiB gzip) — so inspect the exact payload with `npx
wrangler deploy --config
src/Chiga.Worker/wrangler.production.rendered.jsonc --dry-run --outdir dist`
before the first upload. A `--dry-run` with test KV ids and dummy operator
secrets measured `Total Upload: 42032.02 KiB / gzip: 4221.85 KiB` (10 static
asset files plus the wasm; the three secrets and the fixture flag are hidden
bindings) — 41.05 MiB uncompressed, inside the 64 MiB limit on both plans.
GitHub Actions runs the render and preflight for every deploy.

## Deploy

1. Build the Worker from a clean checkout with the pinned toolchain:
   `dotnet build src/Chiga.Worker/Chiga.Worker.csproj -c Release`. The PWA shell
   is static files under `src/Chiga.Worker/public/` — there is no client build
   step.
2. Run `sh scripts/ci.sh all` and `python3 scripts/preflight-deploy.py --config
   src/Chiga.Worker/wrangler.production.rendered.jsonc`; inspect the payload
   with `npx wrangler deploy --config
   src/Chiga.Worker/wrangler.production.rendered.jsonc --dry-run --outdir dist`.
3. Deploy the rendered production config with `npx wrangler deploy --config
   wrangler.production.rendered.jsonc --var CHIGA_FIXTURE_LOAD:false
   --secrets-file <secrets.json>` (from `src/Chiga.Worker`). Without
   `--strip-build` the rendered config keeps `build.command` (`dotnet build
   Chiga.Worker.csproj -c Release`), so Wrangler compiles the bundle with
   `WRANGLER_COMMAND=deploy`; SharpFlare.Sdk then compiles in Release
   (`wasm-opt -Oz`) and bundles `build/worker/shim.mjs` + `Chiga.Worker.wasm`.
   The GitHub workflow renders with `--strip-build` and deploys the bundle CI
   already built (see Deploy from GitHub Actions).
   The explicit `-c Release` also keeps `wrangler dev` on the Release profile
   because the Debug NetWasm profile exceeds the 2 GiB buffer (CHIGA-D-096),
   instead of the SDK's faster Debug default for dev. `--secrets-file` takes a
   JSON object (`{"PLATFORM_OPERATOR_LOGIN":"…",…}`) and attaches those
   values as encrypted `secret_text` bindings in the same upload — `wrangler
   secret put` alone only creates a Worker version and does not deploy it.
   The deployment plan is: build → upload Worker → verify `/health` → sign in
   as platform operator → check `GET /api/v1/ops/health` and
   `GET /api/v1/ops/alerts`. `.github/workflows/deploy.yml` runs this plan
   after CI is green on `main` (see Deploy from GitHub Actions).
4. Apply tenant schema migrations by opening the Worker once for each tenant
   (`TenantMigrations.ApplyPending` runs on the first durable-object request).
   Schema 29 owns 97 tables; verify `/api/v1/tenants/:tenant/health` reports
   `Schema.Current = true`, `Pending = 0` and `Tables = 97`.
5. Record the deployed version and the backup key from `GET /api/v1/ops/backup`
   before announcing the release.

## Scheduled backup

The daily 06:00 UTC cron fans one reminder queue message per registered tenant
and calls each tenant's own Durable Object `POST /internal/ops/backup`; the DO
writes the full format 2 package to R2 (`tenants/<tenant>/backup.json`) and
records the backup check. Verify with `GET /api/v1/ops/backup` after the first
cron day — the row's backup label ends `· format 2`. No ledger row is written
by the cron.

## Secrets

- Production values are set only through Worker secrets / environment
  bindings (`PLATFORM_OPERATOR_LOGIN`, `PLATFORM_OPERATOR_PASSWORD`,
  `PLATFORM_OPERATOR_NAME`, D1/KV/R2 bindings); never commit a `.env`, a
  cookie jar, a connection string or a session token. In GitHub Actions the
  three `PLATFORM_OPERATOR_*` values come from repository secrets and are
  written to a temporary `chiga-secrets.json` in `$RUNNER_TEMP` (never the
  workspace) for `wrangler deploy --secrets-file`.
- Passwords are stored in `access_users` as `prehash-sha256$salt$hash` rows
  (a browser-stretched 64-hex prehash behind one salted SHA-256) or legacy
  `pbkdf2-sha256$iterations$salt$hash` rows; session tokens and
  CSRF tokens are stored hashed and are never logged. Sign-in failures log only
  the normalized login lockout key; responses are identical for unknown users
  and wrong passwords (`429 Credentials · locked` once locked).
- Platform operators (CHIGA-D-138): the platform `Settings` screen manages
  named operators stored in OPS KV (`platform:operator:<login>`). Add one
  (`Add operator` — login, name, initial password), sign in as the named
  operator and confirm, then disable the old one; the deploy-secret
  `PLATFORM_OPERATOR_*` account stays a break-glass fallback until removed.
  Passwords are sent as the browser-stretched prehash
  (`chiga-platform-prehash:v1:<login>`) and stored as `prehash-sha256$…`; a
  plain password never signs in a named operator. Disabling an operator or
  resetting their password revokes their sessions; `Sign out all sessions`
  (`POST /api/v1/ops/sessions/sign-out-all`) signs every operator out at
  once. Rotating the env secret still needs a redeploy.
- Operator roles, approvals and shop states (CHIGA-D-156): every operator
  carries a role — `owner` (everything), `billing` (plan edit, grace,
  restrict, shop bills), `engineer` (health, telemetry, backup) or `support`
  (directory reads, setup follow-up) — set on the platform `Settings` →
  Operators screen (`Add operator` / `Set role`); records without a role and
  the break-glass env operator read `owner`. A route outside the role answers
  `403 Access · not permitted`; disabling or demoting the last active owner
  answers `422 Operator · last owner`, and a role change revokes that
  operator's sessions. Suspending or canceling a shop needs two operators:
  one requests (`POST /api/v1/ops/approvals`, valid 30 minutes, one use), a
  second owner approves or declines (`…/approvals/:no/decide`, same login
  `422 Approval · self approval`), and the move carries `approvalNo`. Shop
  states (`active`, `grace`, `restricted`, `suspended`, `canceled`, `closed`)
  are moved from the platform `Shops` screen: `grace` and `restrict` by
  owner/billing, `suspend`/`cancel`/`resume`/`close` by an owner only.
  `restricted`, `suspended` and `canceled` refuse shop writes with `403 Shop ·
  restricted` / `Shop · suspended` / `Shop · canceled` while reads, the
  backup export, the status strip (`GET /api/v1/tenants/:tenant/status`) and
  the public passport stay open; `closed` turns the tenant API off. Each move
  writes the shop `audit_trail` (`Platform admin · Shop state`) and the
  platform audit ledger (`GET /api/v1/ops/audit`, `PLATFORM` DO
  `platform_audit` / `platform_approvals` / `platform_lifecycle_events`;
  migration `v2` creates the `PlatformDurableObject` class).
- Access mail (CHIGA-D-132 · CHIGA-D-136): the platform operator configures
  delivery from the platform `Mail` screen — sender (`from`) and the Resend
  provider key (`PUT /api/v1/ops/mail`, stored in OPS KV `ops:mail:settings`;
  the key is write-only and never returned; `DELETE` clears it and
  `POST /api/v1/ops/mail/test` sends a test message). A saved key takes
  priority over the deploy variables; repository secrets `RESEND_API_KEY`
  and `MAIL_FROM` (a sender on a domain verified in Resend) still work as a
  fallback and the deploy script adds them to the Worker secrets file when
  present. Every provider call stores its outcome in OPS KV `ops:mail:last`
  and the Mail screen shows it as `Last send` (`Sent` / `Failed` with the
  time) plus `Provider reply` — the provider's own message, never the key —
  so a refused sender or key is visible without the Resend dashboard
  (CHIGA-D-150). Without a saved key or `RESEND_API_KEY` the send routes answer
  `503 Mail · not available` and the dev sink stays off; local `wrangler.jsonc` sets `CHIGA_MAIL_SINK=true` so
  `GET /api/v1/public/mail-sink` returns recent mails for smoke runs — the
  route is `404` in production. Codes live hashed in `tenant_meta`
  (`access.email.<userId>`, `access.reset.<sha256(login)>`) and the forgot
  throttle window in `access.reset_window.<sha256(login)>`, 6 digits,
  15 minutes, 5 attempts, 3 requests an hour. Every email is a branded HTML
  template (`AccessMail`, CHIGA-D-139) with a plain-text fallback and no
  links, images or buttons; the code stays in the body, never the subject.
- Sign-up email confirmation (CHIGA-D-140): the Setup wizard calls
  `POST /api/v1/public/onboarding/email` and a shop opens only with the mailed
  6-digit code, so outbound mail must be configured before new shops can sign
  up — with mail off the code route answers `503 Mail · not available` and the
  owner cannot finish setup. Pending sign-up codes live in OPS KV
  `onboarding:email:<sha256(email)>` (hash only, 15 minutes, 5 attempts, 3
  sends an hour per address); the code is handed back automatically when the
  shop creation itself is refused (for example a duplicate shop code), and
  the confirmed address is stored verified on the new owner.

## Platform settings

The platform `Settings` screen (`GET`/`PUT /api/v1/ops/settings`, OPS KV
`ops:platform:settings`) holds the operator-editable platform policy:

- **Onboarding policy** — `open` (anyone may create a shop), `invite` (setup
  requires the saved `Invite code`, case-insensitive) or `closed` (new-shop
  setup answers `403 Shop · onboarding closed`), plus the `Plans` list and
  the `Default plan` applied to each new shop. Public
  `GET /api/v1/public/onboarding-policy` drives the Setup wizard.
- **Monitoring certificate** — `TLS host` and `Certificate expires` override
  the deploy `WATCHDOG_TLS_HOST` / `WATCHDOG_TLS_EXPIRES_ON` variables for the
  `SSL certificate` watchdog check when set; clearing both hands back to the
  variables.
- **Maintenance and notice** — switching `Maintenance` on refuses every
  non-read request under `/api/v1/tenants/*` and new-shop setup with
  `503 Platform · maintenance`, while reads, the public policy/notice routes
  and the platform ops routes stay open. `Maintenance notice` (one line) and
  `Announcement` show a banner strip at the top of every shell
  (`GET /api/v1/public/platform-notice`). Lift maintenance before ending the
  change window.
- To lock the platform out in a hurry: `Sign out all sessions`.

## Account recovery

1. The owner (or any user) opens **Roles → Email**, enters the address and
   clicks **Send code**; the code from the email verifies it. Only a verified
   address receives reset codes.
2. On the sign-in card, **Forgot password?** → enter the login → **Send code**.
   The route answers `200 accepted` for an unknown login, an account without a
   verified address and a sent code alike, so it never confirms a login. A
   fourth request for the same login within the hour answers
   `429 Reset · too many codes` (unknown logins throttle on the same count).
   A code the mail provider refused answers `502 Mail · not sent` instead of
   pretending the mail is on its way. Enter the emailed code with the new
   password on the next step: the password changes through the same hashing
   path as sign-in, every session for that user is signed out, the login
   lockout clears and an `access_reset` audit row is written.
3. When the mail provider refuses a send, open the platform **Mail** screen
   (`GET /api/v1/ops/mail`): `Last send` shows `Failed` with the time, and
   `Provider reply` repeats the provider's message (for example an unverified
   sender domain or a rejected key). `Send test email` exercises the same
   settings. Fix the sender or key there — a Resend sender must be on a domain
   verified in Resend, and `onboarding@resend.dev` only delivers to the Resend
   account's own mailbox — then send a new code.
4. If the owner has no verified email or the mailbox is unreachable, there is
   no platform-side password override; the shop's remaining route is a
   restore into an empty tenant from the last verified backup or a user
   re-created by another signed-in owner.

## Abandoned setup attempts

The Setup wizard's `Send code` step writes a setup attempt (OPS KV
`signup:attempt:<sha256(email)>`, kept 30 days) before any shop exists. The
platform `Tenants` screen lists what never opened a shop in the `Setup
attempts` panel: masked email, trading name, code sent date, codes sent,
state (`Waiting` while the code is still valid, `Expired` afterwards) and the
last follow-up (the screen label becomes `Shops` in BO-02, CHIGA-D-144).

- `Send follow-up` mails one branded `Chiga · Finish setup` message to the
  stored address through the platform mail settings (no link, image or
  button). A second follow-up for the same attempt is refused `Attempt ·
  followed up` for 24 hours.
- Opening the shop clears the attempt on the spot; attempts that stay open
  expire after 30 days.
- The panel answers `Attempts · unreadable` when `OPS` KV cannot be read; the
  tenant registry above it still loads.
- Follow-up mail needs platform mail configured (`Mail · not available`
  otherwise). The raw address never appears in the list.

## Rollback

1. Client and Worker rollback: redeploy the previous uploaded Worker version
   and matching static bundle. No schema migration is destructive; the tenant
   schema is append-only through migration 29.
2. Data rollback: use the last verified format 2 package.
   `POST /api/v1/tenants/:tenant/restore` validates tenant, schema, table set,
   columns, rows and checksum before replacing owned tables in place; preserve
   the resulting backup check record. If validation fails, stop and do not
   drop tables.
3. Confirm rollback with `GET /api/v1/tenants/:tenant/health`,
   `GET /api/v1/ops/backup` (`Verified`) and the day-close/trial-balance checks.

## Monitoring

- `GET /api/v1/ops/health` must report `Worker:Healthy`, `Cron:Current`,
  `Health check:Passing`, `SSL certificate:Valid`, and the `fleet` checks
  `Backup`, `Sweep`, `Schema`, `Verification` `Passing`; `GET /api/v1/ops/alerts`
  lists bill-due, recall follow-up, revocation expiry, verification, stale
  backup/sweep, pending schema, health and TLS rows. The SSL check reads the
  platform `Settings` `TLS host` / `Certificate expires` values first and
  falls back to `WATCHDOG_TLS_HOST` / `WATCHDOG_TLS_EXPIRES_ON`.
- `GET /api/v1/ops/errors` (platform `Errors` screen) shows refused and failed
  request counts by tenant, route class and status for the last 7 days,
  including `client:` beacons from the PWA and rider handset — counts only, no
  body or person. Each response carries `x-request-id`; Workers Logs
  (`observability.enabled`) hold the matching exception/console telemetry in
  the Cloudflare dashboard.
- The daily cron runs the day-verification drill on yesterday's books per
  tenant; a failed drill appears as an open `verification` alert and on the
  platform `Verification` screen (`Live books`).
- `GET /api/v1/tenants/:tenant/ops/alerts` is the shop-level list; the cron
  sweep must leave each raised alert unchanged on replay and clear it only by
  the documented resolution action.
- Telemetry: `GET /api/v1/ops/telemetry` and per-tenant telemetry expose
  accepted/duplicate counts and derivations; no money or customer token is
  emitted by alerts or telemetry. The platform read aggregates the tenant
  snapshot `ops/telemetry/<tenant>.json` in the backups bucket (written by the
  tenant DO after an ingest, `CHIGA_TELEMETRY_SNAPSHOT_SECONDS`, default 60 s)
  — a tenant that has never ingested since `CHIGA-D-151` shows no rows there
  until its next event.
- Backup: `/api/v1/ops/backup` shows the last package label, restore label and
  identity checks. Escalate when a tenant row is `blocked`, when `backup_stale`
  or `sweep_missed` appears on `GET /api/v1/ops/alerts`, or when the cron
  heartbeat is stale.
