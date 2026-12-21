# Production runbook · deploy · secrets · rollback · monitoring

Flow follows the SharpFlare deploying guide: Wrangler for `dev` and `deploy`
(`cf` may be used for account/resource management), binding ids in
`wrangler.jsonc`, secrets via `wrangler secret put`.

## Authenticate

1. Interactive local deploys: `npx wrangler login`.
2. CI/CD: export `CLOUDFLARE_API_TOKEN` and `CLOUDFLARE_ACCOUNT_ID`. The token
   needs **Account → Workers Scripts: Edit**, plus **Workers KV Storage: Edit**,
   **Workers R2 Storage: Edit** and **Queues: Edit** to provision the bindings
   below (Queues and SQLite Durable Objects require the Workers Paid plan;
   Workers Free is 3 MB gzip per Worker, Paid is 10 MB gzip).

## Provisioning (first deploy)

The config expects these Cloudflare resources (create once, put the real ids in
`wrangler.production.jsonc`; `wrangler.jsonc` keeps local placeholder ids for
`wrangler dev`):

1. `npx wrangler kv namespace create PASSPORTS` and
   `npx wrangler kv namespace create OPS` — copy each 32-hex id into the
   matching `kv_namespaces[].id`.
2. `npx wrangler r2 bucket create chiga-backups`.
3. `npx wrangler queues create chiga-events`.
4. `npx wrangler secret put PLATFORM_OPERATOR_LOGIN`,
   `PLATFORM_OPERATOR_PASSWORD`, `PLATFORM_OPERATOR_NAME` (values are never
   committed and never logged).
5. `wrangler.production.jsonc` is a copy of `wrangler.jsonc` with the local
   `vars` block removed and the real KV ids filled in. Do not deploy the local
   `wrangler.jsonc` unchanged: its `CHIGA_FIXTURE_LOAD: "true"` enables the
   demo fixture routes (`/fixture/load`, `/dispatch/summary`,
   `/settlement/trips`).

## Preflight

`python3 scripts/preflight-deploy.py --config wrangler.production.jsonc`
checks the production config (real 32-hex KV ids, fixture flag absent,
bindings present) and the bundle (raw and gzipped size against `--limit-mb`,
default 10). It exits non-zero on any blocker; never deploy while it reports
one. The `--limit-mb 10` default is the Workers Paid limit; the Workers Free
limit is 3 MB gzip (and free does not cover SQLite Durable Objects or
Queues). Preflight gzips `Chiga.Worker.wasm` alone — a lower bound on the
upload (latest measured: 40.9 MiB raw / 3.99 MiB gzip) — so inspect the exact
compressed payload with `npx wrangler deploy --config
wrangler.production.jsonc --dry-run --outdir dist` before the first upload.

## Deploy

1. Build the Worker from a clean checkout with the pinned toolchain:
   `dotnet build src/Chiga.Worker/Chiga.Worker.csproj -c Release`. The PWA shell
   is static files under `src/Chiga.Worker/public/` — there is no client build
   step.
2. Run `sh scripts/ci.sh all` and `python3 scripts/preflight-deploy.py --config
   wrangler.production.jsonc`; inspect the payload with `npx wrangler deploy
   --config wrangler.production.jsonc --dry-run --outdir dist`.
3. Deploy the production config with `npx wrangler deploy --config
   wrangler.production.jsonc --var CHIGA_FIXTURE_LOAD:false`. Wrangler runs the
   `build.command` (`dotnet build Chiga.Worker.csproj -c Release`) with
   `WRANGLER_COMMAND=deploy`; SharpFlare.Sdk then compiles in Release
   (`wasm-opt -Oz`) and bundles `build/worker/shim.mjs` + `Chiga.Worker.wasm`.
   The explicit `-c Release` also keeps `wrangler dev` on the Release profile
   because the Debug NetWasm profile exceeds the 2 GiB buffer (CHIGA-D-096),
   instead of the SDK's faster Debug default for dev. The deployment plan is:
   build → upload Worker → verify `/health` → sign in as platform operator →
   check `GET /api/v1/ops/health` and `GET /api/v1/ops/alerts`.
4. Apply tenant schema migrations by opening the Worker once for each tenant
   (`TenantMigrations.ApplyPending` runs on the first durable-object request).
   Schema 28 owns 96 tables; verify `/api/v1/tenants/:tenant/health` reports
   `Schema.Current = true`, `Pending = 0` and `Tables = 96`.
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
  cookie jar, a connection string or a session token.
- Passwords are stored as PBKDF2 hashes in `access_users`; session tokens and
  CSRF tokens are stored hashed and are never logged. Sign-in failures log only
  the normalized login lockout key; responses are identical for unknown users
  and wrong passwords (`429 Credentials · locked` once locked).
- Rotate the platform operator credential by updating the secret, redeploying
  and signing out existing platform sessions (`POST /api/v1/ops/sign-out`).

## Rollback

1. Client and Worker rollback: redeploy the previous uploaded Worker version
   and matching static bundle. No schema migration is destructive; the tenant
   schema is append-only through migration 28.
2. Data rollback: use the last verified format 2 package.
   `POST /api/v1/tenants/:tenant/restore` validates tenant, schema, table set,
   columns, rows and checksum before replacing owned tables in place; preserve
   the resulting backup check record. If validation fails, stop and do not
   drop tables.
3. Confirm rollback with `GET /api/v1/tenants/:tenant/health`,
   `GET /api/v1/ops/backup` (`Verified`) and the day-close/trial-balance checks.

## Monitoring

- `GET /api/v1/ops/health` must report `Worker:Healthy`, `Cron:Current`,
  `Health check:Passing`, `SSL certificate:Valid`; `GET /api/v1/ops/alerts`
  lists bill-due, recall follow-up, revocation expiry, health and TLS rows.
- `GET /api/v1/tenants/:tenant/ops/alerts` is the shop-level list; the cron
  sweep must leave each raised alert unchanged on replay and clear it only by
  the documented resolution action.
- Telemetry: `GET /api/v1/ops/telemetry` and per-tenant telemetry expose
  accepted/duplicate counts and derivations; no money or customer token is
  emitted by alerts or telemetry.
- Backup: `/api/v1/ops/backup` shows the last package label, restore label and
  identity checks. Escalate when a tenant row is `blocked` or when the cron
  heartbeat is stale.
