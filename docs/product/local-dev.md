# Run locally on the host (dotnet + Wrangler)

The Worker is C# compiled ahead-of-time to WebAssembly by the SharpFlare SDK.
`dotnet` builds the bundle; Wrangler/workerd (Cloudflare's local runtime)
hosts it. There is no Kestrel/ASP.NET process, and `dotnet run` is not the run
path — NetWasm's `dotnet run` expects a browser page with an `index.html` and
exits with `NWSDK052` for this worker.

## Start

```sh
./scripts/dev.sh
```

The script:

1. runs `dotnet build src/Chiga.Worker/Chiga.Worker.csproj` when
   `src/Chiga.Worker/build/worker/Chiga.Worker.wasm` is missing or older than
   the C# sources;
2. runs `npx --yes wrangler dev` in `src/Chiga.Worker` against `wrangler.jsonc`
   on `http://127.0.0.1:8787`, with local state under
   `src/Chiga.Worker/.wrangler/state`;
3. runs [`scripts/seed-local.mjs`](../../scripts/seed-local.mjs) once
   `/health` answers: loads the Ashaiman Tuesday fixture, stores
   `business_date`, bootstraps the owner, creates the supervisor/QA/accountant
   demo accounts and copies the 21 fixture customers.

Stop with Ctrl+C.

## Equivalent raw commands

```sh
dotnet build src/Chiga.Worker/Chiga.Worker.csproj -c Release
cd src/Chiga.Worker && npx wrangler dev
```

Or through the SharpFlare MSBuild wrapper:

```sh
dotnet build src/Chiga.Worker/Chiga.Worker.csproj -t:WranglerDev
```

`wrangler.jsonc` carries `build.command: "sh ../../scripts/worker-build.sh"`
(the Release build, `dotnet build Chiga.Worker.csproj -c Release`, then
`scripts/wasm-postopt.sh` — one more Binaryen pass over the bundle,
CHIGA-D-153), so
`wrangler dev` builds the worker itself on startup — unless the bundle is
marked prebuilt from the CI build cache (CHIGA-D-145/147). `Chiga.Worker.csproj` pins
NetWasm.Sdk 0.17.1 ahead of the SharpFlare 0.2.1 default (0.16.1) — see decision
CHIGA-D-096. `build.watch_dir`
covers `Worker.cs`, `TenantDurableObject.cs`, `SharpFlareTenantDatabase.cs`
and `Chiga.Worker.csproj`; a change to those files rebuilds the wasm and
restarts workerd (about 10–20 s, silent at `--log-level info`). `Chiga.Core`
is not in `watch_dir` (watching the directory would also watch its `obj/` and
`bin/` build outputs and loop); after editing `Chiga.Core`, stop `dev.sh`,
run `dotnet build src/Chiga.Worker/Chiga.Worker.csproj -c Release` and start `dev.sh`
again, or touch one of the watched worker files. `public/` assets are served
straight from disk, so UI changes appear on reload without a rebuild.

## What runs where

- `Chiga.Worker.csproj` (`net10.0-netwasm`, `SharpFlare.Sdk/0.2.1`) compiles
  through NetWasm into `src/Chiga.Worker/build/worker/` — `Chiga.Worker.wasm`,
  `shim.mjs`, `Chiga.Worker.raw-adapter.mjs`, `sharpflare-host.mjs`,
  `interop.json`, `netwasm/` runtime JS and `sharpflare-manifest.json`.
- `wrangler.jsonc` declares the `TENANTS` Durable Object (SQLite class
  `TenantDurableObject`), `BACKUPS` R2, `PASSPORTS`/`OPS` KV, the `EVENTS`
  queue and the `0 6 * * *` cron. workerd/Miniflare emulates those bindings on
  local disk under `.wrangler/state`.
- `dotnet test` is separate: `tests/Chiga.Tests` targets `net10.0`, references
  `Chiga.Core` and runs the domain in-process with `Microsoft.Data.Sqlite`.
  Worker/wrangler behaviour is covered by the node smokes
  (`scripts/smoke-*.mjs`), which each spawn their own temporary `wrangler dev`
  on a free port. The client screens are covered without a browser by
  `scripts/ui-contract.py` and `tests/ui` (jsdom) — a local dev gate
  (CHIGA-D-146): `npm ci --prefix tests/ui` once, then `sh scripts/ci.sh ui`;
  it is not part of `ci.sh all`.

## Sign in

The startup seed bootstraps the owner and creates the role accounts on first
start:

| Account | Login | Password | Role |
| --- | --- | --- | --- |
| Owner | `owner@chiga.local` | `Chiga2026!` | Owner |
| Accountant | `accountant@chiga.local` | `Chiga2026!` | Accountant |
| Supervisor | `supervisor@chiga.local` | `Chiga2026!` | Supervisor |
| QA | `qa@chiga.local` | `Chiga2026!` | QA |
| Platform operator | `platform@chiga.local` | `platform-local-2026` | Platform (`/platform`) |

Open <http://127.0.0.1:8787/>. The seeded fixture day is **1 December 2026**;
the UI reads it from the tenant `business_date` meta. The design-review shell
previews remain at `/?role=owner`, `/?role=supervisor`, `/?role=qa`,
`/?role=accountant`, `/?role=platform`, and `/?role=rider&tenant=ashaiman`.

The platform rail carries `Mail` and `Settings` (CHIGA-D-136 · CHIGA-D-138). In
local dev the env operator (`platform@chiga.local` / `platform-local-2026`)
signs in with the plain password as the break-glass fallback; named operators
added on `Settings` sign in with the browser-stretched prehash. `Settings` also
holds the onboarding policy (`open` / `invite` / `closed`), the default plan,
the monitoring certificate override, maintenance and the announcement; the
values live in the `OPS` KV namespace under `CHIGA_STATE_DIR` (remove the state
directory to reset them).

New-shop setup confirms the owner's email with a 6-digit code mailed by
`POST /api/v1/public/onboarding/email`; with `CHIGA_MAIL_SINK=true` the message
lands in `GET /api/v1/public/mail-sink` (the Setup wizard shows
`Code sent · check o***@domain` and the smoke helper `scripts/smoke-signup.mjs`
reads the code from the sink).

An existing `CHIGA_STATE_DIR` created before CHIGA-D-133 keeps the accounts
seeded then (bootstrap runs once); remove the state directory and restart to
seed the accounts above.

## Configuration

| Setting | Default | Purpose |
| --- | --- | --- |
| `CHIGA_PORT` (host) | `8787` | Port Wrangler listens on |
| `CHIGA_HOST` | `127.0.0.1` | Bind address |
| `CHIGA_LOAD_FIXTURE` | `1` | `0` disables the startup seed |
| `CHIGA_TENANT` | `ashaiman` | Tenant the seed targets |
| `CHIGA_STATE_DIR` | `src/Chiga.Worker/.wrangler/state` | Local Durable Object/KV/R2/queue state directory |
| `CHIGA_OWNER_LOGIN` / `CHIGA_OWNER_PASSWORD` | `owner@chiga.local` / `Chiga2026!` | Owner seeded by bootstrap |
| `CHIGA_DEMO_PASSWORD` | `Chiga2026!` | Password for the seeded supervisor/QA/accountant users |
| `PLATFORM_OPERATOR_LOGIN` | `platform@chiga.local` | Platform operator sign-in for `/platform` and `/api/v1/ops/*` |
| `PLATFORM_OPERATOR_PASSWORD` | `platform-local-2026` | Platform operator password (override in production) |
| `PLATFORM_OPERATOR_NAME` | `Platform Operator` | Display name on the platform session |
| `CHIGA_FIXTURE` | repo fixture path | Fixture JSON override |
| `CHIGA_LOG_LEVEL` | `info` | Wrangler log level |

Example on a busy port with a temporary state directory:

```sh
CHIGA_PORT=8799 CHIGA_STATE_DIR=/tmp/chiga-state ./scripts/dev.sh
```

## Reset

Local state lives in `src/Chiga.Worker/.wrangler/state` (gitignored). To start
from an empty tenant store:

```sh
rm -rf src/Chiga.Worker/.wrangler/state
./scripts/dev.sh
```

The seed is idempotent, so restarting `./scripts/dev.sh` against an existing
state directory keeps the tenant data and re-applies the fixture day in place.

## Verify

```sh
curl http://127.0.0.1:8787/health
python3 scripts/assert-day.py --acceptance \
  --base-url http://127.0.0.1:8787 --tenant ashaiman
# 35 checked · 0 failed · 0 not evaluable
```

The gate suite (`sh scripts/ci.sh all`) builds the worker and runs the xUnit and
format gates; the pre-push list (`sh scripts/ci.sh local`) adds copy,
acceptance, the ui gate and every smoke. Both use their own temporary
`wrangler dev` instances on free ports, so they can run while `./scripts/dev.sh`
holds 8787.

## Local check list

Before pushing, the pre-push gates — everything that exercises the built
Worker, which CI no longer runs (CHIGA-D-119, CHIGA-D-146, CHIGA-D-148,
CHIGA-D-149):

```sh
sh scripts/install-git-hooks.sh   # once per clone: every git push runs the list below
npm ci --prefix tests/ui          # once: jsdom for the screen tests
dotnet build src/Chiga.Worker/Chiga.Worker.csproj -c Release   # after C# changes
sh scripts/ci.sh local            # ui · copy · acceptance · the 33 runtime smokes (in parallel)
sh scripts/ci.sh format           # optional quick checks; CI runs these too
sh scripts/ci.sh test
```

Once the hook is installed, `git push` runs `sh scripts/ci.sh local` and
aborts the push unless every gate passes (`git push --no-verify` or
`CHIGA_PREPUSH_SKIP=1 git push` bypasses it once).

`sh scripts/ci.sh local` (36 gates) runs the screen gate (contract audit
`scripts/ui-contract.py` + 39 jsdom tests), the operator copy lint, the
Ashaiman fixture day (`ACCEPTANCE PASS — 35 checks`) and the 33 runtime smokes
against the built bundle, one gate after another (concurrent `wrangler dev`
instances proved unreliable on one machine — CHIGA-D-149). `wrangler dev` runs
`scripts/worker-build.sh`, which skips the compile when the bundle is up to
date (no `dotnet build` at all) and compiles otherwise (~29 min after a C#
change; a commit alone no longer invalidates the build, CHIGA-D-149). Any gate
runs by name (`sh scripts/ci.sh ui`, `copy`, `acceptance`, `close`, `ops`, …).
`sh scripts/ci.sh all` runs what CI runs on every push (format, xUnit, build)
— see `ci-gates.md` § "Which gates run where".
