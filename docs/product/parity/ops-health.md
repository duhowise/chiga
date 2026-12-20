# Ops · health — parity with `Ops · health` (frame 16627) and `Ops · health · degraded` (frame 16712)

**Frames:** `Ops · health` (frame 16627; `designs/renders/ops-health.png`) · `Ops · health · degraded` (frame 16712; `designs/renders/ops-health-degraded.png`)

**Project:** Chiga · **Slice:** W6-02 · **Scope:** design-slice plus the external
watchdog Worker contract; the platform React screen lands with the operations UI
slice.

**Frame evidence:** per-frame `design.audit` + `design.assert --failOn high` on
ids 13928, 14013 — score 100, 0 findings; PNGs
`designs/renders/ops-health.png` (2896 × 1272, scale 2) and
`designs/renders/ops-health-degraded.png` (2896 × 1272, scale 2) exported and
inspected 2026-12-18.
**Source:** `designs/build.py` → `build.json` → `figcraft-cli run --out
designs/nsuosika.figcraft`; page `07 Platform`.
**Worker evidence:** `GET /api/v1/ops/health` on local `workerd` through
`node scripts/smoke-ops.mjs`; `GET /api/v1/ops/alerts` maps the same checks into
the platform alert rows; thresholds and labels live in
`src/Chiga.Core/OpsWatchdog.cs` with unit coverage in
`tests/Chiga.Tests/OpsReminderTests.cs`.

## Frame sections and labels

| Section | `Ops · health` (13928) | `Ops · health · degraded` (14013) |
| --- | --- | --- |
| Title | `Ops health` | `Ops health` |
| Subtitle | `Worker · cron · health check · SSL certificate` | same |
| Chip | `As of 15 Dec 2026 · 1 healthy` | `As of 15 Dec 2026 · 1 degraded` |
| Rail | Platform: `Tenants`, `Tenant health`, `Alerts`, `Health`, `Telemetry`, `Backup` · `Not in this role · shop ledgers · shop users` | same |
| Table | Columns `Check`, `Target`, `Observed`, `State`; rows `Worker` · `chiga-worker` · `15 Dec 06:00` · `Healthy`; `Cron` · `0 6 * * *` · `15 Dec 06:00` · `Current`; `Health check` · `tenant:ashaiman` · `200` · `Passing`; `SSL certificate` · `ashaiman.example.test` · `14 Mar 2027 · 89 days` · `Valid`; foot `4 checks` · `4 current` | Rows `Worker` · `Healthy`; `Cron` · `14 Dec 06:00 · 26 h` · `Stale`; `Health check` · `503` · `Failing`; `SSL certificate` · `14 Jan 2027 · 21 days` · `Expiring`; foot `4 checks` · `3 failing` |
| Watchdog card | `Watchdog` — `Checked` `15 Dec 06:00`; `Schedule` `0 6 * * *`; `Tenants` `1`; `Last sweep` `15 Dec 06:00 · 3 open` | `Watchdog` — same `Checked`, `Schedule`, `Tenants`; `State` `Degraded` |
| Footer note | `External watchdog · health and SSL checks · no ledger writes` | `External watchdog · stale cron · failing health · expiring SSL` |

## Verdict

| Section / column / state | Frame | Worker surface | Verdict |
| --- | --- | --- | --- |
| Title, subtitle, chip | yes | `State`/`StateLabel` (`Healthy`/`Degraded`), `CheckedAtLabel`, `TenantsHealthy`; no screen component in W6-02 | present (contract) |
| Rail `Health` item and withheld note | yes | `Health` added to the Platform rail; no shop ledger or user surface | present (design) |
| `Worker` row | yes | `Checks[0]` = `Worker` · `chiga-worker` · `d MMM HH:mm` · `Healthy` | present |
| `Cron` row | yes | `Checks[1]` = `Cron` · `0 6 * * *` · last run `d MMM HH:mm` or `d MMM HH:mm · {h} h` · `Current` / `Stale`; stale after 26 h (`CronStaleMinutes`) | present |
| `Health check` row | yes | `Checks[2]` = `Health check` · `tenant:{tenant}` (or `{n} tenants`) · `200` / `503` / `—` · `Passing` / `Failing`; every registered tenant DO must report `Healthy`, and an unreadable `OPS` registry returns `503`/`Failing` rather than passing on zero tenants | present |
| `SSL certificate` row | yes | `Checks[3]` = `SSL certificate` · configured host · `d MMM yyyy · {n} days` · `Valid` (`> 30` days), `Expiring` (`0–30`), `Expired` (`< 0`), `Unknown` (unset) | present |
| Foot count and state | yes | `Checks` length 4; `Ok` flags drive `4 current` vs `3 failing`; state word always accompanies colour | present |
| `Watchdog` card | yes | `CheckedAt`/`CheckedAtLabel`, `Cron.Schedule`, `Tenants`, `OpenAlerts`; degraded `StateLabel` | present (contract) |
| Footer note | yes | `Note` = `External watchdog · health and SSL checks · no ledger writes` | present |
| Degraded state | yes | stale cron, failing tenant health, expiring/expired/unknown SSL and a missing cron heartbeat all return `State: degraded` / `StateLabel: Degraded`; `09 States` draws the `Degraded` card | present |

- **Missing:** none at W6-02 scope (design frames + Worker contract). The
  platform React screen is not built in this slice.
- **Invented:** none. API-only fields `cron.lastRunAt`, `cron.ageMinutes`,
  `ssl.expiresOn`, `ssl.expiresOnLabel`, `ssl.daysLeft`, `ssl.host`,
  `checkedAt`, `healthTarget`, `tenants`, `tenantsHealthy`, `openAlerts` and
  the per-check `ok` flag are contract metadata; none is drawn as a new column.

## Rework this forced

- The SSL window cannot be observed from workerd itself; the watchdog reads
  `WATCHDOG_TLS_HOST` and `WATCHDOG_TLS_EXPIRES_ON` (`yyyy-MM-dd`) from Worker
  vars. When unset the check is honestly `Unknown` and the overall state is
  `Degraded`, never faked `Valid`; the smoke sets both vars to prove `Valid`.
- The cron stale threshold was set to **26 hours** — one missed daily run plus
  a two-hour grace — because a 24-hour threshold would flag a run that fires a
  few minutes late. Unit tests cover current, stale at 26 h and never-run.
- Health aggregation reads every tenant registered in the `OPS` KV namespace;
  the registry is written on onboarding. An unreachable tenant counts as
  unhealthy and contributes no alerts; the platform smoke asserts one tenant is
  healthy and the platform alert row reads `200 · d MMM HH:mm`.
- `Ops · health · degraded` was drawn alongside the healthy frame so the
  `Stale`, `Failing` and `Expiring` state words have a frame to match; the
  `09 States` `Degraded` card opens it.

## W6-04 alignment

- Frame ids moved to **13928** and **14013** when the Platform rail gained
  `Telemetry` and `Backup`; both renders were re-exported after the rail change and inspected
  2026-12-18 (unchanged 1448 × 636 frames).
