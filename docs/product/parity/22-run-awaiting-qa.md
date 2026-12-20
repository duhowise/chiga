# 22 Run · awaiting QA — parity with `22 Run · awaiting QA` (frame 3623)

**Frames:** `22 Run · awaiting QA` (frame 3623; `designs/renders/22.png`)

**Project:** Chiga · **Slice:** W2-01, extended in W2-02 and W2-03 · **Scope:**
design-slice plus the production-run stage, typed cost-line, reject-reason,
cost-per-good-bag and QA release/hold contract. QA submission and release are
present; culture reading and recall remain W2-04.

**Frame evidence:** per-frame `design.audit` + `design.assert --failOn high` on
id 3623 — score 100, 0 findings; PNG `designs/renders/22.png` (2896 × 1968,
scale 2) re-exported and inspected 2026-12-17.
**Source:** `designs/build.py` → `build.json` → `figcraft-cli run --out
designs/nsuosika.figcraft`; page `02 Supervisor`.
**Worker evidence:** `GET`/`POST /api/v1/tenants/:tenant/production/runs`,
`GET /api/v1/tenants/:tenant/production/runs/:runNo`,
`POST /api/v1/tenants/:tenant/production/runs/:runNo/issues`,
`POST /api/v1/tenants/:tenant/production/runs/:runNo/cost-lines`,
`POST /api/v1/tenants/:tenant/production/runs/:runNo/cost-lines/from-issues`,
`GET`/`PUT /api/v1/tenants/:tenant/production/reject-reasons[/:code]` and the
`{treated,filled,sealed,packed,submit}` transitions in
`src/Chiga.Worker/TenantDurableObject.cs` → `src/Chiga.Core/ProductionStore.cs`;
smokes `node scripts/smoke-production.mjs` and `node scripts/smoke-costing.mjs`;
unit tests `ProductionRunTests` and `ProductionCostingTests`; copy audit
`python3 scripts/copy-audit.py`.

## Frame sections and labels

| Section | Frame's own words |
| --- | --- |
| Page head | `Run R-0411 · batch B-0412-A` · `Machine M-01 · shift A · operator Yaw Mensah` · chip `Packed · not submitted` |
| Inputs card | `Issued to this run · GH¢`: `Film FL-2026-118 30.5 kg 30.5 kg 2,196.00`, `Salt SALT-2026-11 30.0 kg 30.0 kg 15.00`; foot `Consumed 2,211.00` |
| Inputs notes | `Returned 0.0 kg · work in progress 0.0 kg`; `Lab crew 4 person-days`; `Water · borehole flow unmetered` |
| Cost lines | `Materials · from the issues 2,211.00`, `Electricity 21.00`, `Generator diesel 32.80`, `Labour 160.00`, `Borehole pumping 30.00`, `Transport 60.00`, `Spares 20.00`, `Periodic fees 14.60`; `Total run cost 2,738.40` |
| Output card | `Bags produced 495`, `Rejected · seal leak 6`, `Good bags 489`, `Film g/bag 61.62`, `norm 60.0 · flagged`, `2.7% above norm · tolerance 2%` |
| Cost per good bag card | `GH¢5.60`, `2,738.40 ÷ 489 good bags`, `R-0412 · B-0412-B · GH¢5.80 per bag` |
| On submit card | `489 good bags · to quarantine`, `Blocked by · QA release`, `Append-only · correction is a new line` |
| Actions | `Add a cost line`, `Submit for QA · 489 bags` |

## Verdict

| Section / row / field | Frame | Worker contract | Verdict |
| --- | --- | --- | --- |
| Page head and `Packed · not submitted` chip | yes | `status` is derived from the append-only transitions (`planned`, `treated`, `filled`, `sealed`, `packed`, `qa_hold`); `packed` is reachable before `submit`; `submittedAt` stays null until submit | present |
| Inputs table and consumed foot | yes | `MaterialIssueResponse` lines and totals return film/salt lot, issued/consumed/returned/WIP and values; the frame's `2,211.00` is `221,100` minor for R-0411 | present |
| Notes: returned/WIP, lab crew, water | yes | returned/WIP are derived; water source and optional water drawn are stored on the run; lab crew is a `labour` cost line (rate card `PACKER-DAY`, 4 `person_day` × 4,000 = `16,000` minor; frame shows 4 days at 40.00) | present |
| Cost lines and total | yes | `costLines` carries materials from issues plus typed rate-card and allocation lines; R-0411's nine lines total `273,840` minor (`2,738.40`), recomputed on every read from explicit cost lines plus unpriced issue values | present |
| Output: `495`, `6`, `489` | yes | `bagsProduced`, `bagsRejected`, `goodBags = produced − rejected` are returned and checked; the six rejected bags are reason-coded `seal_leak` with snapshotted label `Seal leak` | present |
| `Film g/bag 61.62` | yes | `filmConsumedKg 30.5 × 1000 / 495 = 61.616` rounded to 3 places; UI displays 61.62 | present |
| `norm 60.0` / `tolerance 2%` / `2.7% above norm` / flagged | yes | norm and tolerance read from effective-dated settings at the run date; deviation `(61.616 − 60) × 100 / 60 = 2.69` rounded to 2.7; absolute value > 2 flags the run | present |
| `Cost per good bag` and denominator | yes | `costPerGoodBagMinor = totalCostMinor / goodBags` on read (`273,840 ÷ 489 = 560`, frame `GH¢5.60`); `null` when good bags are zero or no cost basis exists; denominator is returned as `goodBags` | present |
| `Append-only · correction is a new line` | yes | state transitions and cost lines are appended; after `qa_hold`, issues, cost lines and `cost-lines/from-issues` are refused `422 Run · submitted`; no edit/delete route exists | present |
| `Add a cost line` | yes | link target is drawn to `82 Add a run cost line`; `POST /production/runs/:runNo/cost-lines` appends a typed or allocation line (`Production.Runs.Write` + CSRF) | present (contract); UI deferred |
| `Submit for QA · 489 bags` | yes | `POST /production/runs/:runNo/submit` requires `Production.Runs.Submit` + CSRF; only `packed → qa_hold` is accepted; sets `submittedAt`; any other move is `422 Run · stage transition invalid` | present (contract); UI deferred |
| On submit card: `489 good bags · to quarantine`, `Blocked by · QA release` | yes | submit moves the run to `qa_hold`; release requires the QA-only `Production.Releases.Manage` route with a passing gate checklist, sample and expiry stamp; `qa_hold`/`held` are lawful pre-states; QA cannot post production runs or stages | present (contract); UI deferred |
| Permissions, CSRF and refusals | yes | `Production.Runs.Read` for reads, `Production.Runs.Write` for issue/stage moves, `Production.Runs.Submit` for submit, `Production.Releases.Manage` for QA release/hold/reject; anonymous `401 Session · signed out`; missing CSRF `403 Access · not permitted` | present |

- **Missing (recorded, owning slice):** culture reading and recall (W2-04);
  stock transfer of released bags (W2-06/W2-07). The interactive run screen is
  deferred to the UI slice.
- **Invented:** none. `CostPerGoodBagMinor` is nullable on zero good bags and
  no-cost runs rather than printing a misleading zero; `submittedAt` is the
  record behind the pending-QA state; `source` on a cost line distinguishes
  issue, rate-card and allocation prices.

## Rework this forced

- `ProductionStore.AdvanceRun` enforces the linear path
  `planned → treated → filled → sealed → packed → qa_hold`; a jump or repeated
  move is refused, the move appends a transition row, and `qa_hold` sets
  `submittedAt` and locks further material issues.
- CPGB is computed on read from the run's cost basis and its good-bag
  denominator; the response always carries `goodBags` and `totalCostMinor`, so
  a zero or empty denominator can never masquerade as a free bag.
- W2-01 added 22 design identities (384 total), including the R-0411 good-bag
  and CPGB denominator checks, 61.62 g/bag, 2.7% deviation, the eight cost
  kinds and the `Add a cost line`/`Submit for QA · 489 bags` actions; frame
  geometry and text did not change and `22.png` was re-exported at scale 2 and
  inspected 2026-12-17.
- W2-02 added 11 design identities (395 total) for the two new frames and cost
  cards; `ProductionStore` now returns cost lines and reject reason labels,
  resolves rate cards by the run business date, and recomputes total cost and
  CPGB to `560` (R-0411) and `580` (R-0412). The costing smoke proves the
  post-submit refusal and `22.png` was re-exported at scale 2 and inspected
  2026-12-17.
- W2-03 adds `qa_hold → released | held | rejected` QA-only decisions with
  checklist snapshots, hold reasons and expiry stamping; `22.png` was
  re-exported at scale 2 and inspected 2026-12-17.
- W2-04 creates the batch row at release and serves its trace at
  `GET /production/batches/:batchCode`; removing a queued micro failure and
  closing/crediting a recall remain W2-04/W2-05.
