# Ops · telemetry — parity with `Ops · telemetry` (frame 16296)

**Frames:** `Ops · telemetry` (frame 16296; `designs/renders/ops-telemetry.png`)

**Project:** Chiga · **Slice:** W6-03 · **Scope:** design-slice plus the Worker
contract — the platform telemetry read is served from the tenant DOs; the
platform React screen lands with the operations UI slice.

**Frame evidence:** per-frame `design.audit` + `design.assert --failOn high` on
id 16296 — score 100, 0 findings; PNG `designs/renders/ops-telemetry.png`
(2896 × 1528, scale 2) exported and inspected 2026-12-18 (re-exported after the W6-04 column-width fix).
**Source:** `designs/build.py` → `build.json` → `figcraft-cli run --out
designs/nsuosika.figcraft`; page `07 Platform`.
**Worker evidence:** WebSocket `/api/v1/tenants/:tenant/telemetry/connect`,
queue route `POST /api/v1/tenants/:tenant/telemetry/events`, tenant read
`GET /api/v1/tenants/:tenant/telemetry` and platform read
`GET /api/v1/ops/telemetry` on local `workerd` through
`node scripts/smoke-telemetry.mjs`; rules in `src/Chiga.Core/TelemetryStore.cs`
and unit coverage in `tests/Chiga.Tests/TelemetryTests.cs`.

## Frame sections and labels

| Section | Frame's own words |
| --- | --- |
| Title | `Ops telemetry` |
| Subtitle | `Sealing counts · film kg · water pulses · ECG pulses` |
| Chip | `As of 15 Dec 2026 · 5 events` |
| Rail | Platform: `Tenants`, `Tenant health`, `Alerts`, `Health`, `Telemetry`, `Backup` · `Not in this role · shop ledgers · shop users` |
| Streams table | Columns `Tenant`, `Machine`, `Channel`, `Sequence`, `Reading`, `State`; rows `tenant:ashaiman` · `M-01` · `Sealing count` · `42` · `495 bags` · `Accepted`; `tenant:ashaiman` · `M-01` · `Film` · `43` · `30.5 kg` · `Accepted`; `tenant:ashaiman` · `M-01` · `Water pulse` · `118` · `12,450 pulses` · `Accepted`; `tenant:ashaiman` · `M-01` · `ECG pulse` · `119` · `8,920 pulses` · `Accepted`; `tenant:ashaiman` · `M-01` · `Sealing count` · `42` · `495 bags` · `Duplicate`; foot `5 events` · `4 accepted` · `1 duplicate` |
| Derivation card | `Derivation` — `Run` `R-0411 · B-0412-A`; `Sealing bags` `495`; `Film` `30.5 kg`; `Film · g/bag` `61.62`; `Norm · g/bag` `60.00`; `Deviation` `+2.70%`; `Norm state` `Flagged` |
| Footer note | `Append-only events · duplicate stream rejected` |

## Verdict

| Section / column / state | Frame | Worker surface | Verdict |
| --- | --- | --- | --- |
| Title, subtitle, chip | yes | `AsOfLabel`, `AcceptedCount`, `DuplicateCount` derived on read; no telemetry screen component in W6-03 | present (contract) |
| Rail `Telemetry` item and withheld note | yes | `Telemetry` added to the Platform rail; no shop ledger or user surface | present (design) |
| `Tenant` | yes | platform rows carry `tenant:{tenant}` from the `OPS` registry aggregation; tenant read omits the column | present |
| `Machine` | yes | machine canonical upper-case (`M-01`) from the event, validated against the production run's machine | present |
| `Channel` | yes | `channelLabel`: `Sealing count` (`sealer_count`), `Film` (`film_kg`), `Water pulse` (`water_pulse`), `ECG pulse` (`ecg_pulse`) | present |
| `Sequence` | yes | positive `sequence` per machine and channel; stream key `(machine, channel, sequence)` is unique | present |
| `Reading` | yes | server-formatted `readingLabel`: `495 bags`, `30.5 kg`, `12,450 pulses`, `8,920 pulses`; counts are whole numbers | present |
| `State` | yes | `Accepted` for appended events, `Duplicate` for rejected duplicate attempts; state word always accompanies colour | present |
| Foot counts and check | yes | `AcceptedCount`, `DuplicateCount`, `Checks[0]` = `Check · {accepted} accepted + {duplicate} duplicate = {total} events` | present |
| Derivation card | yes | `Runs[]` carries `runNo`, `batchCode`, `machine`, `bags`, `filmKg`, `filmGramsPerBag` (2 dp), `filmNormGramsPerBag`, `tolerancePercent`, `deviationPercent`, `normState`/`normStateLabel` (`Flagged`/`In norm`/`No norm`/`No reading`), `waterPulses`, `ecgPulses`, `acceptedEvents`; platform wraps each run with its tenant | present (contract) |
| Film identity check | yes | `Checks[1]` = `Check · 30.5 kg × 1000 ÷ 495 bags = 61.62 g/bag` when bags and film are positive | present |
| Footer note | yes | `TelemetryStore.Note` = `Append-only events · duplicate stream rejected` | present |
| Empty state | — | empty tenant read returns `acceptedCount:0`, `duplicateCount:0`, `rows:[]`, `runs:[]` and holding `Check · 0 accepted + 0 duplicate = 0 events`; no empty frame is drawn in W6-03 | present (contract) |
| Ingestion | — | WebSocket `/api/v1/tenants/:tenant/telemetry/connect` (session `Production.Runs.Write`) replies per frame with the ingest result; `POST /api/v1/tenants/:tenant/telemetry/events` (session + CSRF, `Production.Runs.Write`) queues a `production.telemetry` envelope, the Worker routes it to the tenant DO `POST /internal/telemetry/events`, and the DO appends to `production_telemetry_events` or logs a duplicate in `production_telemetry_rejections`; both tables are append-only | present |

- **Missing:** none at W6-03 scope (design frame + Worker contract). The
  platform React screen and an empty-telemetry frame are not part of this
  slice.
- **Invented:** none on the frame. API-only fields `eventId`, `channel`,
  `reading`, `unit`, `runNo`, `recordedAt`, `recordedLabel`, `tolerancePercent`
  and `acceptedEvents` are contract metadata; none is drawn as a new column.

## Rework this forced

- The first frame draft put `Water pulse` and `ECG pulse` on `M-02` while the
  derivation card drew run `R-0411` on `M-01`. The event contract validates the
  machine against the run's machine (a telemetry frame from another machine is
  refused `422 Telemetry · machine mismatch`), so the frame rows were moved to
  `M-01` so one run's derivation includes its water and ECG pulses.
- The platform aggregate first ordered rows alphabetically by channel, which
  put `ECG pulse` first; the smoke caught the mismatch with the frame order.
  The platform read now orders by channel frame order (`sealer_count`,
  `film_kg`, `water_pulse`, `ecg_pulse`) with duplicates after accepted rows.
- The smoke needed the WebSocket upgrade to carry the supervisor session
  cookie; a raw RFC 6455 client in `scripts/smoke-telemetry.mjs` proves the
  upgrade (anonymous `401`, rider `403`, supervisor `101`), an accepted event,
  a synchronous `Telemetry · duplicate` refusal, a `Telemetry · channel
  invalid` refusal and the film event lifting `filmGramsPerBag` from null to
  `61.62`.
- Duplicate attempts are rejected from the event table and recorded once in
  `production_telemetry_rejections` (append-only); a queue replay is accepted
  for delivery and rejected in the DO, so the smoke polls the tenant read until
  `4 accepted + 2 duplicate = 6 events` before checking the derivation.
- `Ops · tenant health` (frame 13687) was aligned to migration `0028 ·
  production telemetry`, `28 applied · 0 pending`, `1156 KB · 96 tables`;
  `106 Tenants` grew to `444` for the fifth platform rail item.

## W6-04 alignment

- The frame id moved to **14098** and the Platform rail gained `Backup`; no
  telemetry column, row or note changed.
- The W6-04 width pass narrowed the six telemetry columns (which previously
  overflowed the table frame) and the frame was re-exported and inspected on
  2026-12-18.
