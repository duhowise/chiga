# Local container (Podman Compose)

Runs the Worker, PWA shell and local Durable Object SQLite state in one
container, with Wrangler/workerd listening on port `8787`.

For running the same stack directly on the host with `dotnet` + Wrangler (no
container), see [`local-dev.md`](local-dev.md) and `./scripts/dev.sh`.

The runtime image is Node 22 + Wrangler 4.176.0 and serves the prebuilt
SharpFlare WASM worker bundle (`src/Chiga.Worker/build/worker`). The bundle is
compiled on the host with `dotnet build` because the NetWasm compiler needs more
memory than a default Podman machine gives a container build (an 8 GB default
Podman machine gets `nwc` OOM-killed at code 137 during `dotnet build`).
`scripts/podman-up.sh` builds the host bundle when it is missing or stale, then
starts Compose; the container itself still runs the complete worker, Durable
Object, R2/KV/queue state and PWA assets locally.

## Start

```sh
./scripts/podman-up.sh
```

`podman-up.sh` runs `dotnet build src/Chiga.Worker/Chiga.Worker.csproj` when
`src/Chiga.Worker/build/worker/Chiga.Worker.wasm` is missing or older than the
C# sources, then runs `podman compose up -d --build`.

Equivalent manual sequence after a host build:

```sh
dotnet build src/Chiga.Worker/Chiga.Worker.csproj
podman compose up -d --build
```

Open <http://127.0.0.1:8787/> and sign in with a seeded demo account (the
startup seed bootstraps the owner and creates the role users on first start):

| Account | Login | Password | Role |
| --- | --- | --- | --- |
| Owner | `owner@nsuosika.local` | `NsuoSika2026!` | Owner |
| Accountant | `accountant@nsuosika.local` | `NsuoSika2026!` | Accountant |
| Supervisor | `supervisor@nsuosika.local` | `NsuoSika2026!` | Supervisor |
| QA | `qa@nsuosika.local` | `NsuoSika2026!` | QA |

The login screen is `/login` (or `/` when signed out); `New shop · Set up`
opens the four-step Setup wizard at `/setup`. After sign-in every rail item
opens an API-backed screen — `Overview`, `Approvals`, `Debtors`, `Cash book`,
`Day close`, `Reports`, `Production`, `Batches`, `Goods received`, `Load-out`,
`Dispatch`, `Settlement`, `Statements`, `Stock`, `Rider variance`, the Setup
group, and the accountant/platform screens. `Sign out` in the rail footer
posts `/access/sign-out` and returns to the login screen.

The seeded fixture day is **1 December 2026**; the seed stores it as the tenant
`business_date` meta and the UI uses it for the date-scoped screens. The static
shell preview pages used by the design review remain available at
`/?role=owner`, `/?role=supervisor`, `/?role=qa`, `/?role=accountant`,
`/?role=platform`, and `/?role=rider&tenant=ashaiman`.

Wait for the container to report healthy and check the seeded tenant:

```sh
podman compose ps
podman inspect chiga-local --format '{{.State.Status}} {{.State.Health.Status}}'
curl http://127.0.0.1:8787/health
curl http://127.0.0.1:8787/api/v1/tenants/ashaiman/health
curl http://127.0.0.1:8787/api/v1/tenants/ashaiman/close/day-close/2026-12-01
```

The entrypoint waits for `/health` and seeds the Ashaiman Tuesday fixture by
default, so the acceptance gate passes immediately:

```sh
python3 scripts/assert-day.py --acceptance \
  --base-url http://127.0.0.1:8787 --tenant ashaiman
# 35 checked · 0 failed · 0 not evaluable
```

Watch the fixture seed and Wrangler ready line:

```sh
podman compose logs -f chiga
```

## Stop and reset

```sh
podman compose down           # stop; keep tenant SQLite state in chiga_chiga-state
podman compose down -v        # stop and wipe the tenant SQLite state volume
```

Tenant SQLite, R2 backup objects, KV and queue state persist under `/data`
inside the container (`--persist-to /data`), backed by the `chiga-state`
volume. `podman-up.sh` / `podman compose up -d` again resumes with the same
state; the fixture seed is idempotent for the same business day.

## Configuration

| Setting | Default | Purpose |
| --- | --- | --- |
| `CHIGA_PORT` (host) | `8787` | Host port mapped to container port `8787` |
| `CHIGA_LOAD_FIXTURE` | `1` | `0` disables the startup fixture seed |
| `CHIGA_TENANT` | `ashaiman` | Tenant id the fixture seed targets |
| `CHIGA_OWNER_LOGIN` / `CHIGA_OWNER_PASSWORD` | `owner@nsuosika.local` / `NsuoSika2026!` | Owner seeded by bootstrap |
| `PLATFORM_OPERATOR_LOGIN` / `PLATFORM_OPERATOR_PASSWORD` | `platform@nsuosika.local` / `platform-local-2026` | Platform operator sign-in for `/platform` and `/api/v1/ops/*` |
| `PLATFORM_OPERATOR_NAME` | `Platform Operator` | Display name on the platform session |
| `CHIGA_DEMO_PASSWORD` | `NsuoSika2026!` | Password for seeded supervisor/QA/accountant users |
| `CHIGA_LOG_LEVEL` | `info` | Wrangler log level |

Example on a busy port without the fixture seed:

```sh
CHIGA_PORT=8799 CHIGA_LOAD_FIXTURE=0 ./scripts/podman-up.sh
```

## Rebuild after source changes

```sh
./scripts/podman-up.sh
```

The script compares the C# sources against the built wasm and rebuilds the
host bundle when stale, then rebuilds the runtime image (layer-cached when the
bundle is unchanged).

## Files

- `Containerfile` — runtime image: Node 22, `ca-certificates`, Wrangler
  4.176.0, the prebuilt `build/worker` bundle (154 MB wasm + JS glue),
  `public/`, the runtime-only Wrangler config, fixture and seed entrypoint.
  No .NET SDK is needed in the runtime container.
- `src/Chiga.Worker/wrangler.container.jsonc` — mirror of `wrangler.jsonc`
  without the `build` command, pointing Wrangler at the prebuilt
  `build/worker/shim.mjs`.
- `compose.yaml` — one `chiga` service, port mapping, health check and named
  `/data` state volume.
- `scripts/podman-up.sh` — host bundle build when missing/stale, then
  `podman compose up -d --build`.
- `scripts/container-entrypoint.sh` — starts the optional seed in the
  background and `exec`s Wrangler so container signals reach it.
- `scripts/container-seed.mjs` — polls `/health`, POSTs
  `docs/product/fixtures/ashaiman-tuesday.json` to
  `/api/v1/tenants/<tenant>/fixture/load`, stores the fixture date in the
  `business_date` meta, bootstraps the owner if the tenant has no users, and
  creates/assigns the demo role accounts. `CHIGA_OWNER_LOGIN`,
  `CHIGA_OWNER_PASSWORD`, `CHIGA_OWNER_NAME` and `CHIGA_DEMO_PASSWORD`
  override the defaults; reruns look up existing accounts and never duplicate
  them. It also copies the fixture customer master (`C-001`…) into
  `dispatch_customers` when absent so the Customers screen and Record payment
  work in the demo.
- `.dockerignore` / `.containerignore` — send only the runtime inputs to
  Podman (excluding `bin/`, `obj/`, `node_modules`, `.wrangler`, `designs/`,
  `tests/`, parity notes and local reports).
