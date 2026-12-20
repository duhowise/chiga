# Ops · alerts — parity with `Ops · alerts` (frame 14120) and `Ops · alerts · empty` (frame 14211)

**Frames:** `Ops · alerts` (frame 14120; `designs/renders/ops-alerts.png`) · `Ops · alerts · empty` (frame 14211; `designs/renders/ops-alerts-empty.png`)

**Project:** Chiga · **Slice:** W6-02 · **Scope:** design-slice plus the Worker
contract — the platform ops inbox is served by the tenant DO and the platform
aggregate; the platform React screen lands with the operations UI slice.

**Frame evidence:** per-frame `design.audit` + `design.assert --failOn high` on
ids 13776, 13867 — score 100, 0 findings; PNGs
`designs/renders/ops-alerts.png` (2896 × 1360, scale 2) and
`designs/renders/ops-alerts-empty.png` (2896 × 976, scale 2) re-exported and
inspected 2026-12-18 after the W6-04 rail height pin (1448 × 488).
**Source:** `designs/build.py` → `build.json` → `figcraft-cli run --out
designs/nsuosika.figcraft`; page `07 Platform`.
**Worker evidence:** `GET /api/v1/tenants/:tenant/ops/alerts` and
`GET /api/v1/ops/alerts` on local `workerd` through
`node scripts/smoke-ops.mjs`; the reminder sweep runs in the tenant DO from
`ops.reminder.sweep` queue messages fanned by the `0 6 * * *` cron; rules live
in `src/Chiga.Core/OpsStore.cs` and `src/Chiga.Core/OpsWatchdog.cs`.

## Frame sections and labels

| Section | `Ops · alerts` (13776) | `Ops · alerts · empty` (13867) |
| --- | --- | --- |
| Title | `Alerts` | `Alerts` |
| Subtitle | `Reminders · due bills · recall follow-ups · revocation expiry` | same |
| Chip | `As of 15 Dec 2026 · 3 open` | `As of 15 Dec 2026 · 0 open` |
| Rail | Platform: `Tenants`, `Tenant health`, `Alerts`, `Health`, `Telemetry`, `Backup` · `Not in this role · shop ledgers · shop users` | same |
| Table | Columns `Kind`, `Subject`, `Basis`, `State`; rows `Bill due` · `FB-8841 · PLASTIC` · `Due 10 Jan 2027` · `Open`; `Recall follow-up` · `RC-0001 · B-0412-A` · `2 stops pending` · `Open`; `Revocation expiry` · `dev-musah-01` · `Wipe pending · 1 Dec 2026` · `Open`; `Health check` · `tenant:ashaiman` · `200 · 15 Dec 06:00` · `Clear`; `SSL expiry` · `ashaiman.example.test` · `14 Mar 2027 · 89 days` · `Clear`; foot `5 alerts` · `3 open` | Columns `Kind`, `Subject`, `Basis`, `State`; no rows; foot `0 alerts` · `0 open` |
| Sweep card | `Sweep` — `Schedule` `0 6 * * *`; `Last sweep` `15 Dec 06:00`; `Next sweep` `16 Dec 06:00`; `Notifications` `3 open · 2 clear` | `Sweep` — same schedule, `Notifications` `0 open` |
| Footer note | `Queue · EVENTS · no ledger writes from cron` | same |

## Verdict

| Section / column / state | Frame | Worker surface | Verdict |
| --- | --- | --- | --- |
| Title, subtitle, chip | yes | `AsOfLabel` + `OpenCount` derived on read; no screen component in W6-02 | present (contract) |
| Rail `Alerts` item and withheld note | yes | `Alerts` added to the Platform rail; no shop ledger or user surface | present (design) |
| `Kind` | yes | `kindLabel`: `Bill due`, `Recall follow-up`, `Revocation expiry`, `Health check`, `SSL expiry` | present |
| `Subject` | yes | bill: `{docNo} · {supplierCode}`; recall: `{recallNo} · {batchCode}`; revocation: `{deviceId}`; health: `tenant:{tenant}`; SSL: configured host | present |
| `Basis` | yes | bill: `Due {d MMM yyyy}` or `Overdue · {d MMM yyyy}`; recall: `{n} stop(s) pending`; revocation: `Wipe pending · {d MMM yyyy}`; health: `{status} · {d MMM HH:mm}`; SSL: `{d MMM yyyy} · {n} days` | present |
| `State` | yes | `Open` / `Clear` on `state` `open` / `resolved`; state word always accompanies colour | present |
| Foot count and check | yes | `OpenCount`, `ClearCount`, `Checks[0]` = `Check · {open} open + {clear} clear = {total} alerts` | present |
| `Sweep` card | yes | tenant list returns `asOf`/`asOfLabel`; platform list returns `Schedule`, `LastSweepAt`/`LastSweepLabel`, `NextSweepLabel`, `Notifications` counts | present (contract) |
| Footer note | yes | `Note` = `Queue · EVENTS · no ledger writes from cron` | present |
| Empty state | yes | empty tenant list returns `openCount:0`, `clearCount:0`, `rows:[]`, holding check; `Ops · alerts · empty` frame draws the same table with `0 alerts` / `0 open` | present |

- **Missing:** none at W6-02 scope (design frames + Worker contract). The
  platform React screen is not built in this slice; `GET /api/v1/ops/alerts`
  and `GET /api/v1/ops/health` remain operator-scoped reads without a shop
  session, recorded as a scope note in `docs/product/worker-contract.md`.
- **Invented:** none on the frame. API-only fields `alertKey`, `dueOn`, `state`,
  `raisedAt`, `raisedLabel`, `resolvedAt`, `resolvedBy` carry no screen label
  and never appear as columns.

## Rework this forced

- The first draft swept bills due in 7 days; the `Ops · alerts` frame draws
  `FB-8841 · PLASTIC` due 10 Jan 2027 against an as-of 15 Dec 2026. The lead
  window was widened to **30 days** (`OpsStore.BillLeadDays`) so the frame's
  row is a real candidate; the smoke proves a bill due in 45 days stays out.
- The reminder queue envelope first carried the scheduled timestamp as its
  payload, which made the sweep report the timestamp as the schedule. The
  envelope now carries `0 6 * * *` and the sweep returns that schedule.
- Platform alerts first reused the health footer note; the endpoint now returns
  the frame's own `Queue · EVENTS · no ledger writes from cron` note, while
  `GET /api/v1/ops/health` keeps the watchdog note.
- The empty state was drawn as its own frame after the sweep's empty read was
  designed; `09 States` gained the `No alerts` card pointing at
  `Ops · alerts · empty`, and `106 Tenants` grew for the two new rail items.
- The sweep writes only `ops_alerts` (migration 0027) — a replay reports
  `Existing`, keeps `raisedAt` and posts no ledger row; the smoke compares the
  payables register, batch trace and device list before and after the cron.

## W6-04 alignment

- Frame ids moved to **13776** and **13867** when the Platform rail gained
  `Telemetry` and `Backup`; the empty frame grew from 456 to 484 to keep the
  sixth rail item inside the frame. Both frames were re-audited; the empty PNG
  was re-exported and inspected on 2026-12-18.
