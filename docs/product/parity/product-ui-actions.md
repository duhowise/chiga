# Product UI actions — interactive form parity (frames 02–116)

**Frames:** `12 Load-out` (frame 4397; `designs/renders/12.png`) · `28 Batch · B-0412-B` (frame 6331; `designs/renders/28.png`) · `33 Tax rates` (frame 2490; `designs/renders/33.png`) · `37 Release checklist · B-0412-A` (frame 11208; `designs/renders/37.png`) · `38 Load-out · approved` (frame 4597; `designs/renders/38.png`) · `44 Stock count · SC-0002` (frame 10680; `designs/renders/44.png`) · `47 Reconcile wallet · MTN 0244000001` (frame 10939; `designs/renders/47.png`) · `49 Release checklist · held` (frame 11430; `designs/renders/49.png`) · `50 Stock count · SC-0002 · variance` (frame 10770; `designs/renders/50.png`) · `53 Recall · RC-0001` (frame 11796; `designs/renders/53.png`) · `54 Recall · RC-0002` (frame 11874; `designs/renders/54.png`) · `61 Recall · notices` (frame 11948; `designs/renders/61.png`) · `62 Recall · RC-0001 · closed` (frame 12010; `designs/renders/62.png`) · `75 Post a transfer` (frame 12962; `designs/renders/75.png`) · `76 Post a stock transfer` (frame 13027; `designs/renders/76.png`) · `77 Recall · RC-0001 · credited` (frame 12096; `designs/renders/77.png`) · `78 Reconcile wallet · MTN 0244000001 · difference` (frame 11032; `designs/renders/78.png`) · `79 Record a production run` (frame 13096; `designs/renders/79.png`) · `80 Issue material to a run` (frame 13201; `designs/renders/80.png`) · `81 Advance a production run` (frame 13322; `designs/renders/81.png`) · `82 Add a run cost line` (frame 13390; `designs/renders/82.png`) · `84 Record goods received` (frame 13511; `designs/renders/84.png`) · `85 Record a supplier bill` (frame 13623; `designs/renders/85.png`) · `86 Record a supplier` (frame 13761; `designs/renders/86.png`) · `89 Open a money account` (frame 13935; `designs/renders/89.png`) · `90 Post a money movement` (frame 13981; `designs/renders/90.png`) · `92 Record a QC spec` (frame 14084; `designs/renders/92.png`) · `93 Correct a QC spec` (frame 14168; `designs/renders/93.png`) · `99 Record a tax rate` (frame 14528; `designs/renders/99.png`) · `110 Reconcile wallet · MTN 0244000001 · open` (frame 11114; `designs/renders/110.png`) · `02 Debtors` (frame 1539; `designs/renders/02.png`) · `03 Trip settlement` (frame 4911; `designs/renders/03.png`) · `04 Day close` (frame 7798; `designs/renders/04.png`) · `27 Settlement · T-1201-A` (frame 5149; `designs/renders/27.png`) · `40 Day close · closed` (frame 8204; `designs/renders/40.png`) · `43 Set a credit limit` (frame 10585; `designs/renders/43.png`) · `45 Credit note · CN-0001` (frame 10063; `designs/renders/45.png`) · `48 Routes` (frame 2860; `designs/renders/48.png`) · `56 Utilities · bills` (frame 7008; `designs/renders/56.png`) · `57 Roles · permission bundles` (frame 3455; `designs/renders/57.png`) · `64 Riders · roster` (frame 3076; `designs/renders/64.png`) · `83 Reject reasons` (frame 13464; `designs/renders/83.png`) · `87 Record a utility schedule` (frame 13798; `designs/renders/87.png`) · `94 Record a vehicle` (frame 14264; `designs/renders/94.png`) · `95 Record a route` (frame 14300; `designs/renders/95.png`) · `114 Utilities · November 2026 · accrued` (frame 7147; `designs/renders/114.png`) · `115 Utilities · November 2026 · bill arrived` (frame 7360; `designs/renders/115.png`) · `116 Utilities · November 2026 · missing` (frame 7613; `designs/renders/116.png`) · `13 Reports` (frame 1958; `designs/renders/13.png`) · `15 Trial balance` (frame 8679; `designs/renders/15.png`) · `31 Product lines` (frame 2104; `designs/renders/31.png`) · `60 Retention · record classes` (frame 3202; `designs/renders/60.png`) · `70 Trial balance · December 2026` (frame 12849; `designs/renders/70.png`) · `97 Change a product line` (frame 14430; `designs/renders/97.png`)

**Project:** Chiga · **Slice:** R-01–R-18 (`docs/product/build-plan.md`) ·
**Scope:** interactive forms and actions in `src/Chiga.Worker/public/screens.js`
for the endpoints already gated by the worker contract. No contract, schema or
ledger rule changed in this slice.

**Frame evidence:** the named PNGs were rendered and inspected during their
original slices (see each frame's own record; renders referenced above);
`designs/renders/79.png`–`82.png`, `37.png`, `49.png`, `12.png`, `61.png` and
`99.png` were re-read on 2026-12-18 to pick the form words
(`Record a production run`, `Issue material`, `Mark treated`,
`Release 49 bags`, `Hold · choose a reason`, `Record notice`,
`Record a tax rate`).
**Worker evidence:** the existing routes in `src/Chiga.Worker/TenantDurableObject.cs`
(POST `/production/runs`, `/issues`, stage routes, `/cost-lines`,
`/cost-lines/from-issues`, `/release|hold|reject`, `/qc-specs`,
`/batches/:code/recalls`, `/recalls/:no/notices|close|credit`,
`/dispatch/load-outs`, `/configuration/tax-rates`, `/stock/goods-received`,
`/stock/counts`, `/stock/transfers`, `/money/accounts|movements|transfers|reconciliations`,
`/payables/suppliers|bills|payouts`).
**UI evidence:** `tests/e2e/specs/product-ui-actions.spec.mjs` now has 18
Playwright tests, one per row, and runs in `sh scripts/ci.sh pwa`. The
R-09–R-18 frames (`02`, `03`, `04`, `13`, `15`, `27`, `31`, `40`, `43`, `45`,
`48`, `56`, `57`, `60`, `64`, `70`, `83`, `87`, `94`, `95`, `97`, `114`–`116`)
were read as rendered PNGs for their words and states (see the renders
above).

## Verdict

| Row / action | Frame | Worker contract | Verdict |
| --- | --- | --- | --- |
| Record a production run, issue material, advance stage, add cost line | 79–82 | `POST /production/runs`, `/issues`, `/{treated,filled,sealed,packed,submit}`, `/cost-lines`, `/cost-lines/from-issues` | present (R-01) |
| Release checklist, hold, reject and QC spec record/correct | 37, 49, 92, 93 | `POST /production/runs/:runNo/release|hold|reject`, `POST /production/qc-specs`, `/:id/corrections` | present (R-02) |
| Record a load-out from a route and confirm it | 12, 38 | `POST /dispatch/load-outs`, `POST /dispatch/load-outs/:tripNo/confirm` | present (R-03) |
| Start recall, record notices, close and credit | 28, 53, 54, 61, 62, 77 | `POST /production/batches/:batchCode/recalls`, `/recalls/:no/notices`, `/close`, `/credit` | present (R-04) |
| Record a tax rate with ordered parts and close it | 33, 99 | `POST /configuration/tax-rates`, `POST /configuration/tax-rates/:id/close` | present (R-05) |
| Record goods received, count the store, transfer stock | 44, 50, 75, 76, 84 | `POST /stock/goods-received`, `/stock/counts`, `/stock/transfers` | present (R-06) |
| Open a money account, post movement, transfer, reconcile and lock | 47, 78, 89, 90, 110 | `POST /money/accounts`, `/movements`, `/transfers`, `/reconciliations`, `/reconciliations/:no/lock` | present (R-07) |
| Record a supplier, a supplier bill and a payout | 85, 86 | `POST /payables/suppliers`, `/payables/bills`, `/payables/payouts` | present (R-08) |
| Post a live settlement and record batch allocations | 03, 27 | `GET /dispatch/load-outs`, `GET /settlement/trips/:tripNo`, `POST /settlement/trips/:tripNo/post`, `POST /production/batches/:batchCode/allocations` | present (R-09) |
| Day-close sign-off prepare and approve | 04, 40 | `GET /close/day-close/:date/signatures`, `POST .../signatures/prepare|approve` | present (R-10) |
| Record utility schedule and accrual; bill service period | 56, 87, 114–116 | `GET/POST /utilities/schedules`, `GET/POST /utilities/accruals`, `POST /payables/bills` | present (R-11) |
| Record vehicle, route, route version; rider lifecycle | 48, 64, 94, 95 | `POST /dispatch/vehicles`, `POST /dispatch/routes`, `POST /dispatch/routes/:name/versions`, `PUT /dispatch/riders/:code`, `/account`, `POST /dispatch/riders/:code/active` | present (R-12) |
| Set a credit limit; post a credit note and write-off | 02, 43, 45 | `GET/POST /configuration/credit-terms`, `POST /credit-notes`, `POST /receivables/write-offs` | present (R-13) |
| Record rate card; relabel reject reason | 83 | `GET/POST /configuration/rate-cards`, `PUT /production/reject-reasons/:code` | present (R-14) |
| Create custom role, toggle grants and manage members | 57 | `POST /access/roles`, `PUT/DELETE /access/roles/:role/grants/:permission`, `PUT/DELETE /access/roles/:role/members/:user` | present (R-15) |
| Trial-balance and period sign-off prepare/approve | 13, 15, 70 | `GET /close/signatures?kind=trial_balance&month=`, `POST /close/signatures/prepare|approve` | present (R-16) |
| Change a product line and a product | 31, 97 | `PUT /configuration/product-lines/:code`, `PUT /configuration/products/:sku` | present (R-17) |
| Retention purge gate and tenant backup export | 60 | `POST /retention/purge`, `GET /backup/export` | present (R-18) |
| Form layout | all | shared collapsible inline form grammar | divergence (recorded) — the forms use the shared inline form drawer with every frame field, not the frame's full-page draft sheet |

- **Missing:** none at this slice; actions not in this row list (for example
  operator backup trigger/restore/import — deliberately CLI/API only because
  those routes have no session permission gate) stay off the shop browser
  and are reachable through their contract routes.
- **Invented:** none. Every form submits an existing worker route or field;
  no client-side money or stock arithmetic is performed (the form sends raw
  quantities/rates and re-reads the server result). The R-09–R-18 frames are
  full-page draft compositions; their actions live in the same shared inline
  form/action-row grammar (recorded divergence), Day-close sign-off sits on
  the Day-close screen, and trial-balance sign-off sits on both the Trial
  balance and Reports screens so the owner (who lacks TrialBalance.Read) can
  approve the accountant's preparation.
- **Rework this forced:** `fieldControl` now binds each label to its control
  with `for`/`id` (the wrapping-label select read option text as part of the
  label); `table()` wraps are focusable (`tabindex="0"`) so scrollable tables
  pass axe; the cashed-in `product-ui.spec.mjs` check selector was scoped to
  the Cash book checks panel because the screen now also carries transfer and
  reconciliation checks.
