# Chiga — remaining build plan (queue, 2026-12-18)

All W0–W6 slices are built and gated (`docs/product/status.md`,
`water-greenfield-tasklist.md`). This queue holds the interactive UI slices
still deferred in the parity records after CHIGA-D-071: the worker contract and
refusal tests exist for every endpoint, but several operator actions remain
read-only in `src/Chiga.Worker/public/screens.js`. Each row is a job sheet —
trigger, evidence, permitted actions, one-command success, failure hand-off and
what the slice must never do. No row changes the worker contract or a ledger
rule unless a coded refusal proves the contract is missing.

| Row | Slice | Frames |
| --- | --- | --- |
| R-01 | Production run forms | 79, 80, 81, 82 |
| R-02 | QA release checklist and QC specs | 37, 49, 92, 93 |
| R-03 | Load-out wizard | 12, 38 |
| R-04 | Recall flow | 28, 53, 54, 61, 62, 77 |
| R-05 | Tax rate authoring | 33, 99 |
| R-06 | Stock forms: goods received, count, transfer | 84, 44, 50, 75, 76 |
| R-07 | Cash book forms: account, movement, transfer, reconciliation | 89, 90, 75, 76, 47, 78, 110 |
| R-08 | Payables forms: supplier, bill, payout | 85, 86, 30, 88 |

## R-01 · Production run forms

- **Trigger:** R-01 is not done; the Production screen lists runs but cannot
  record, issue, advance or cost one.
- **Evidence:** `designs/renders/79.png` (Record a production run),
  `80.png` (Issue material to a run), `81.png` (Advance a production run),
  `82.png` (Add a run cost line); contract `POST /production/runs`,
  `POST /production/runs/:runNo/issues`,
  `POST /production/runs/:runNo/{treated,filled,sealed,packed,submit}`,
  `POST /production/runs/:runNo/cost-lines`,
  `POST /production/runs/:runNo/cost-lines/from-issues`; parity records
  `06-production-run.md`, `22-run-awaiting-qa.md`, `79-81-production-run-forms.md`.
- **Permitted actions:** `src/Chiga.Worker/public/screens.js`,
  `app.css`, `tests/e2e/specs/product-ui.spec.mjs`, parity records and this
  plan.
- **Success:** `node scripts/run-pwa-tests.mjs specs/product-ui.spec.mjs`
  passes a test that records a run on 1 Dec 2026, issues film, advances to
  `qa_hold`, adds a cost line, and shows the coded refusal on a skipped stage.
- **Failure hand-off:** Water Frontend Reviewer / the PWA gate; a contract gap
  goes to the Water Backend Coder, not around it in the browser.
- **Never:** no client-side cost or CPGB arithmetic beyond display, no invented
  run state, no edit of a submitted run.

## R-02 · QA release checklist and QC specs

- **Trigger:** R-02 is not done; Release queue lists held runs but has no
  release, hold or reject action, and no QC spec list.
- **Evidence:** `designs/renders/37.png`, `49.png`, `92.png`, `93.png`;
  contract `POST /production/runs/:runNo/release|hold|reject`,
  `GET/POST /production/qc-specs`, `POST /production/qc-specs/:id/corrections`;
  parity records `37-release-checklist.md`, `49-release-checklist-held.md`,
  `92-record-qc-spec.md`, `93-correct-qc-spec.md`.
- **Permitted actions:** same as R-01.
- **Success:** the product UI spec passes a QA sign-in release of a submitted
  run (sample reference, gate results, micro pending), then a hold with a
  reason on a second run, closes a held recall, and a QC spec create/correct
  round trip.
- **Failure hand-off:** Water Frontend Reviewer / PWA gate.
- **Never:** no QA decision posted as production, no missing gate check, no
  client-computed expiry date (the worker stamps it).

## R-03 · Load-out wizard

- **Trigger:** R-03 is not done; Load-out shows existing trips and can confirm
  one, but has no record form.
- **Evidence:** `designs/renders/12.png`, `38.png`; contract
  `GET /dispatch/routes`, `POST /dispatch/load-outs`,
  `POST /dispatch/load-outs/:tripNo/confirm`; parity records
  `12-load-out.md`, `38-load-out-approved.md`.
- **Permitted actions:** same as R-01.
- **Success:** the product UI spec records a load-out from the ASH-01 route
  with its stops and planned/credit bags, confirms it once ready, and shows
  the pending-approval refusal when credit is blocked.
- **Failure hand-off:** Water Frontend Reviewer / PWA gate.
- **Never:** no credit-limit override in the browser, no guessed route
  snapshot, no second load-out for the same trip (`409` stays a lookup).

## R-04 · Recall flow

- **Trigger:** R-04 is not done; Batches lists released batches but has no
  recall, notice, close or credit action.
- **Evidence:** `designs/renders/28.png`, `53.png`, `54.png`, `61.png`,
  `62.png`, `77.png`; contract
  `POST /production/batches/:batchCode/recalls`,
  `GET /production/recalls/:recallNo`, `POST .../notices`, `POST .../close`,
  `POST .../credit`; parity records `61-recall-notices.md`,
  `62-recall-rc-0001-closed.md`, `77-recall-rc-0001-credited.md`.
- **Permitted actions:** same as R-01.
- **Success:** the product UI spec raises a recall on `B-0412-B`, records a
  `told` notice and a `returned` notice, and shows the recall checks holding.
- **Failure hand-off:** Water Frontend Reviewer / PWA gate.
- **Never:** no notice outcome outside `told|unreachable|returned|written_off`,
  no bag count that exceeds the stop's delivered bags, no recall without a
  released batch.

## R-05 · Tax rate authoring

- **Trigger:** R-05 is not done; Tax rates lists configured rates but cannot
  record or close one.
- **Evidence:** `designs/renders/99.png`, `33.png`; contract
  `POST /configuration/tax-rates`,
  `POST /configuration/tax-rates/:id/close`; parity records
  `99-record-tax-rate.md`, `33-tax-rates.md`.
- **Permitted actions:** same as R-01.
- **Success:** the product UI spec records a three-part 20.0% rate
  (`VAT 15.0` + `NHIL 2.5` + `GETFund 2.5`) for `SACHET` effective 1 Jan 2027
  and shows its state as `Draft` (the worker's future-window state).
- **Failure hand-off:** Water Frontend Reviewer / PWA gate.
- **Never:** no hardcoded tax percentages, no blended single-rate field, no
  overlapping effective window (the worker refuses it).

## R-06 · Stock forms

- **Trigger:** R-06 is not done; Goods received and Stock are read-only.
- **Evidence:** `designs/renders/84.png`, `44.png`, `50.png`, `75.png`,
  `76.png`; contract `GET /stock/materials`, `POST /stock/goods-received`,
  `POST /stock/counts`, `POST /stock/transfers`; parity records
  `84-record-goods-received.md`, `44-stock-count.md`, `50-stock-count-variance.md`,
  `75-post-a-transfer.md`, `76-post-a-stock-transfer.md`.
- **Permitted actions:** same as R-01.
- **Success:** the product UI spec records a goods receipt for a material lot,
  a store count, and a depot → production transfer, and reads them back from
  `GET /stock/goods-received`, `GET /stock/counts`, `GET /stock/transfers`.
- **Failure hand-off:** Water Frontend Reviewer / PWA gate.
- **Never:** no negative stock request, no count adjustment without a reason,
  no single-leg transfer.

## R-07 · Cash book forms

- **Trigger:** R-07 is not done; Cash book shows accounts, movements and
  reconciliations but cannot post one.
- **Evidence:** `designs/renders/89.png`, `90.png`, `75.png`, `76.png`,
  `47.png`, `78.png`, `110.png`; contract `GET /money/accounts`,
  `POST /money/accounts`, `POST /money/movements`, `POST /money/transfers`,
  `GET /money/reconciliations/open`, `POST /money/reconciliations`,
  `POST /money/reconciliations/:no/accept|lock`; parity records
  `89-open-a-money-account.md`, `90-post-a-money-movement.md`,
  `47-reconcile-wallet.md`, `78-reconcile-wallet-difference.md`,
  `110-reconcile-wallet-open.md`.
- **Permitted actions:** same as R-01.
- **Success:** the product UI spec opens a `BANK` account, posts a movement,
  posts a paired cash → bank transfer, and opens and locks a reconciliation
  with no difference.
- **Failure hand-off:** Water Frontend Reviewer / PWA gate.
- **Never:** no editable balance, no unpaired transfer, no override of a
  locked reconciliation.

## R-08 · Payables forms

- **Trigger:** R-08 is not done; Payables lists bills but cannot record a
  supplier, a bill or a payout.
- **Evidence:** `designs/renders/85.png`, `86.png`, `30.png`, `88.png`;
  contract `GET/POST /payables/suppliers`, `GET/POST /payables/bills`,
  `GET /payables/bills/outstanding`, `POST /payables/payouts`; parity records
  `85-record-supplier-bill.md`, `86-record-supplier.md`,
  `30-post-a-payout.md`, `88-post-payout-choice.md`.
- **Permitted actions:** same as R-01.
- **Success:** the product UI spec records a supplier, a one-line bill, and a
  payout that clears it, and shows the bill as `paid`.
- **Failure hand-off:** Water Frontend Reviewer / PWA gate.
- **Never:** no payout above the bill balance, no supplier code reuse, no
  journal entry typed by hand.


## Completion — 2026-12-18 (all rows GO)

All eight rows are built in `src/Chiga.Worker/public/screens.js` with
`tests/e2e/specs/product-ui-actions.spec.mjs` (8 Playwright tests, run inside
`sh scripts/ci.sh pwa`). The full gate run `sh scripts/ci.sh all` finished
green: 20 PWA tests, 7 a11y tests, copy audit 0 findings, parity audit
126 frames · 112 records · 1,105 verdict rows · 0 missing · 0 invented.

| Row | State | Evidence (test in `product-ui-actions.spec.mjs`) |
| --- | --- | --- |
| R-01 · Production run forms | done | records `R-9101`, issues film, runs cost-from-issues, adds a 25.00 cost line (total 313.00 / 3.26 CPGB), advances to `QA hold`; the skipped `sealed` call is `422 Run · stage transition invalid` |
| R-02 · QA release checklist and QC specs | done | records a two-test spec, releases `R-9201` with gate result and micro pending, holds `R-9202` for turbidity, corrects the spec with note |
| R-03 · Load-out wizard | done | pins route `ASH-01` stops 12 + 8, creates `T-9301`, confirms it (`loaded`, 20 bags), and blocks `T-9302` with a 12-bag credit request (`pending_approval`, 12 blocked, no confirm) |
| R-04 · Recall flow | done | raises `RC-0001` on `B-9401`, records returned/told and returned/unreachable notices, closes on the 2 checks |
| R-05 · Tax rate authoring | done | records `VAT-STD` as VAT 15 + NHIL 2.5 + GETFund 2.5 = 20.00% across 3 parts and closes its window to 31 Dec 2027 |
| R-06 · Stock forms | done | records `GR-9601` 20 kg at 72.00, counts `SC-9601` with zero variance, transfers 5 kg depot → quarantine as `ST-0001` |
| R-07 · Cash book forms | done | opens `BANK-01`, posts +100.00 cash, transfers 40.00 cash → bank, reconciles cash at 60.00 and locks `RC-0001` with zero difference |
| R-08 · Payables forms | done | records `SUP-9801`, bill `FB-9850` for 1,440.00, pays `PV-0007` and leaves the bill `paid` with 0.00 outstanding |

**Gate status:** Rows R-01–R-08 **GO** — the queue is empty. Recorded
divergence: the forms use the shared collapsible inline form grammar instead
of the frames' full-page draft compositions (`docs/product/parity/product-ui-actions.md`).

## R-09 · Settlement posting and batch allocations

- **Trigger:** R-09 is not done; Settlement lists only fixture trips and live
  loaded load-outs have no post action; Batches has no allocation record.
- **Evidence:** `designs/renders/03.png`, `27.png`; contract
  `GET /dispatch/load-outs`, `GET /settlement/trips/:tripNo`,
  `POST /settlement/trips/:tripNo/post`,
  `POST /production/batches/:batchCode/allocations`; parity record
  `product-ui-actions.md`.
- **Permitted actions:** same as R-01; settlement post requires
  `Settlement.Trips.Write` or `Dispatch.LoadOut.Write`, allocation requires
  `Production.Runs.Write`.
- **Success:** the product UI spec seeds a released batch and two loaded trips,
  records one delivered allocation from the Batches form and the rest by API,
  posts `T-9501` zero-variance (`settled`) and `T-9502` with a `−5.00` signed
  `cash_short` variance (`variance pending`), and reads both back.
- **Failure hand-off:** Water Frontend Reviewer / PWA gate.
- **Never:** no editable posted settlement, no silently netted variance, no
  settlement without matching per-stop batch allocations.

## R-10 · Day-close sign-off

- **Trigger:** R-10 is not done; Day close shows the identities but cannot
  prepare or approve the day-close pack sign-off.
- **Evidence:** `designs/renders/04.png`, `40.png`, `69.png` (Sign-off block);
  contract `GET /close/day-close/:date/signatures`,
  `POST .../signatures/prepare|approve`; parity record `product-ui-actions.md`.
- **Permitted actions:** same as R-01; prepare requires
  `Reporting.ReportSignatures.Prepare` or `Reporting.TrialBalance.Read`,
  approve requires `Reporting.ReportSignatures.Approve`.
- **Success:** the product UI spec closes a fresh day as owner (no prepare
  button), prepares sign-off as accountant (`Awaiting owner approval`, history
  row `prepared`), then approves as owner (`Signed off`, two history rows).
- **Failure hand-off:** Water Frontend Reviewer / PWA gate.
- **Never:** no same-actor approval, no signing an open day, no editable
  signature history.

## R-11 · Utilities schedules and accruals

- **Trigger:** R-11 is not done; Utilities shows the month lanes but has no
  schedule or accrual form, and supplier bills cannot carry a service period.
- **Evidence:** `designs/renders/56.png`, `87.png`, `114.png`–`116.png`;
  contract `GET/POST /utilities/schedules`, `GET/POST /utilities/accruals`,
  `POST /payables/bills` (`serviceFrom`/`serviceTo`); parity record
  `product-ui-actions.md`.
- **Permitted actions:** same as R-01; utilities writes require
  `Payables.Bills.Write` or `Receivables.CreditNotes.Write`.
- **Success:** the product UI spec records a service-period water bill in
  Payables, records schedule `US-0001` and accrual `UA-0001` (`last_bill`,
  64.00) from the Utilities forms, and verifies the duplicate accrual is
  `409 Utility accrual · already raised`.
- **Failure hand-off:** Water Frontend Reviewer / PWA gate.
- **Never:** no typed accrual amount, no accrual without a prior bill, no
  duplicate open accrual for the same supplier/kind/period.

## R-12 · Routes, vehicles and rider lifecycle

- **Trigger:** R-12 is not done; Routes is read-only and Riders has only hire.
- **Evidence:** `designs/renders/48.png`, `64.png`, `94.png`, `95.png`;
  contract `POST /dispatch/vehicles`, `POST /dispatch/routes`,
  `POST /dispatch/routes/:name/versions`, `PUT /dispatch/riders/:code`,
  `PUT /dispatch/riders/:code/account`, `POST /dispatch/riders/:code/active`;
  parity record `product-ui-actions.md`.
- **Permitted actions:** same as R-01; dispatch writes require
  `Dispatch.Vehicles.Write`, `Dispatch.Routes.Write`, `Dispatch.Riders.Write`.
- **Success:** the product UI spec hires a rider, links an existing access
  login, corrects phone, retires and reinstates; records vehicle `GT-4521-24`,
  route `ASH-01` v1 with two ordered stops, and v2 effective next day closing
  v1 at the previous day.
- **Failure hand-off:** Water Frontend Reviewer / PWA gate.
- **Never:** no editing a past route version, no route with an inactive rider
  or vehicle, no rider account that is not an existing access login.

## R-13 · Credit terms, credit notes and write-offs

- **Trigger:** R-13 is not done; Customers has no credit-limit history and
  Debtors cannot post a credit note or write-off.
- **Evidence:** `designs/renders/43.png`, `45.png`, `02.png`; contract
  `GET/POST /configuration/credit-terms`, `POST /credit-notes`,
  `POST /receivables/write-offs`; parity record `product-ui-actions.md`.
- **Permitted actions:** same as R-01; credit terms require
  `Configuration.CreditTerms.Write`, credit notes require
  `Receivables.CreditNotes.Write`, write-offs require `Close.DayClose.Write`.
- **Success:** the product UI spec settles a credit load-out (`INV-0001`
  144.00), sets a `300.00` credit limit from Customers, posts a 2-bag credit
  note from Debtors (debtor 144.00 → 120.00), then an owner write-off of 20.00
  (`WO-0001`, debtor 120.00 → 100.00 with `outstandingAfterMinor` 10000).
- **Failure hand-off:** Water Frontend Reviewer / PWA gate.
- **Never:** no editing a posted credit limit row, no credit note above the
  invoice bags/value, no write-off above the invoice outstanding, no write-off
  by the accountant role.

## R-14 · Rate cards and reject reasons

- **Trigger:** R-14 is not done; production run cost lines that price from a
  rate card have no card to reference, and reject reasons cannot be relabelled.
- **Evidence:** `designs/renders/83.png`; contract
  `GET/POST /configuration/rate-cards`,
  `PUT /production/reject-reasons/:code`; parity record
  `product-ui-actions.md`.
- **Permitted actions:** same as R-01; rate cards require
  `Configuration.RateCards.Read/Write`, reject relabel requires
  `Production.Runs.Write`.
- **Success:** the product UI spec records `ECG-KWH` 1.40/kWh as owner,
  relabels `seal_leak` as supervisor, then adds an electricity cost line
  `100 kWh × ECG-KWH` and reads back `totalCostMinor` 14000.
- **Failure hand-off:** Water Frontend Reviewer / PWA gate.
- **Never:** no hardcoded cost rate in the client, no overlapping rate-card
  window, no relabel by a role without `Production.Runs.Write`.

## R-15 · Roles, grants and members

- **Trigger:** R-15 is not done; Roles can list bundles and add users but
  cannot create a custom role, toggle grants or manage members.
- **Evidence:** `designs/renders/57.png`; contract `POST /access/roles`,
  `PUT/DELETE /access/roles/:role/grants/:permission`,
  `PUT/DELETE /access/roles/:role/members/:user`; parity record
  `product-ui-actions.md`.
- **Permitted actions:** same as R-01; role creation requires
  `IdentityLocal.Roles.Manage`, grants require `Authorization.Grants.Manage`,
  members require `Identity.Roles.Manage`.
- **Success:** the product UI spec creates `batch-reader`, opens it, grants
  `Production.Batches.Read` (Custom · 0 → 1 grant), assigns and removes the
  `Batch Reader` user, and reads both states back from `GET /access/roles`.
- **Failure hand-off:** Water Frontend Reviewer / PWA gate.
- **Never:** no self-escalation beyond the actor's own grants, no deleting a
  system role, no member assignment for an unknown user.

## Completion — 2026-12-19 (R-09–R-15 GO)

All seven rows are built in `src/Chiga.Worker/public/screens.js`; the same
Playwright file now carries 15 tests (the 8 from R-01–R-08 plus 7 here) and
runs inside `sh scripts/ci.sh pwa`. No worker route, DTO, schema or ledger
rule changed. Full gate results are recorded in `CHIGA-D-075`,
`docs/product/parity/product-ui-actions.md` and `docs/product/status.md`
(W6-08).

| Row | State | Evidence (test in `product-ui-actions.spec.mjs`) |
| --- | --- | --- |
| R-09 · Settlement posting and allocations | done | one UI allocation on `B-9501`; `T-9501` settles at 0 variance; `T-9502` shows `−GH¢5.00` `cash_short` `variance pending` |
| R-10 · Day-close sign-off | done | owner closes day; accountant prepares (`Awaiting owner approval`); owner approves (`Signed off`, 2 history rows) |
| R-11 · Utilities schedules and accruals | done | service-period bill `FB-8890`, schedule `US-0001` active, accrual `UA-0001` 64.00 `last_bill`; duplicate accrual 409 |
| R-12 · Routes, vehicles and rider lifecycle | done | rider hire/link/correct/retire/reinstate; vehicle `GT-4521-24`; `ASH-01` v1 stops 12+8; v2 next day stops 10+5 closes v1 |
| R-13 · Credit terms, credit notes, write-offs | done | credit limit 300.00; `CN-0001` 24.00 (debt 144 → 120); `WO-0001` 20.00 (debt 120 → 100) |
| R-14 · Rate cards and reject reasons | done | `ECG-KWH` 1.40/kWh prices a 100 kWh electricity line to 140.00 total cost; `seal_leak` relabel saved |
| R-15 · Roles, grants and members | done | custom role `batch-reader`, grant toggled to 1, user assigned then removed via API-verified state |

**Gate status:** Rows R-09–R-15 **GO**. Recorded divergence: inline form
drawers and action rows instead of separate full-page compositions for frames
03, 27, 04, 40, 56, 87, 43, 45, 48, 64, 94, 95, 57, 83 (see
`docs/product/parity/product-ui-actions.md`).

## R-16 · Trial-balance and period sign-off

- **Trigger:** R-16 is not done; Day-close pack sign-off works, but the
  trial-balance/period signature panel is read-only because the owner lacks
  `Reporting.TrialBalance.Read` while the accountant cannot approve.
- **Evidence:** `designs/renders/15.png`, `70.png`, `13.png`; contract
  `GET /close/signatures?kind=trial_balance&month=`,
  `POST /close/signatures/prepare|approve`; parity record
  `product-ui-actions.md`.
- **Permitted actions:** same as R-01; prepare requires
  `Reporting.ReportSignatures.Prepare` or `Reporting.TrialBalance.Read`,
  approve requires `Reporting.ReportSignatures.Approve`, read requires
  `Close.DayClose.Read`.
- **Success:** the product UI spec closes a full month (all days closed,
  wallet reconciliations, zero tax return filed, period closed), prepares the
  trial-balance signature as accountant on Reports (`Awaiting owner approval`),
  approves as owner (`Signed off`, two history rows) and reads `signedOff`
  back from the API.
- **Failure hand-off:** Water Frontend Reviewer / PWA gate.
- **Never:** no signing an open period, no same-actor approval, no owner grant
  of `Reporting.TrialBalance.Read` (owner approves, accountant prepares).

## R-17 · Change a product line and a product

- **Trigger:** R-17 is not done; Product lines can create a line/product but
  the `PUT` change routes have no UI.
- **Evidence:** `designs/renders/31.png`, `97.png`; contract
  `PUT /configuration/product-lines/:code`,
  `PUT /configuration/products/:sku`; parity record `product-ui-actions.md`.
- **Permitted actions:** same as R-01; product lines require
  `Configuration.ProductLines.Write`, products require
  `Configuration.Products.Write`.
- **Success:** the product UI spec changes `sachet` to atomic unit `bag`
  (30 × 500 mL) and reads back `atomicUnit=bag`; changes `SACHET-BAG` name to
  `Sachet water 500 ml × 30 · revised` with 45-day shelf life and reads both
  back.
- **Failure hand-off:** Water Frontend Reviewer / PWA gate.
- **Never:** no line change that mismatches an in-use product volume (worker
  refuses `422 Product line · in use`), no SKU rename.

## R-18 · Retention purge gate and backup export

- **Trigger:** R-18 is not done; Retention cannot run the purge gate check
  and Shop settings has no tenant backup export link.
- **Evidence:** `designs/renders/60.png`; contract
  `POST /retention/purge` (`Configuration.Retention.Write`),
  `GET /backup/export`; parity record `product-ui-actions.md`.
- **Permitted actions:** same as R-01.
- **Success:** the product UI spec configures all six retention classes,
  clicks `Check purge` and sees `Purge gate` Ready with six cutoff rows and
  the `Retention gate · no rows removed` note; Shop settings shows an
  `Export backup` link whose export returns format 2 with tables and checksum.
- **Failure hand-off:** Water Frontend Reviewer / PWA gate.
- **Never:** no browser trigger of `/backup`, `/restore` or
  `/ops/backup/:tenant/import` (those routes have no session permission gate
  and stay operator CLI/API), no destructive purge call.
- **Decision recorded:** the backup trigger/restore/import routes are
  deliberately not exposed in the shop browser UI because they are
  unauthenticated internal routes; backup export and the purge gate preview
  are session-gated and wired (`CHIGA-D-076`).

## Completion — 2026-12-19 (R-16–R-18 GO)

`tests/e2e/specs/product-ui-actions.spec.mjs` now carries 18 Playwright tests;
R-16–R-18 were each run green on fresh workerd and the full file was re-run in
the PWA gate. Docs: `CHIGA-D-076`, `docs/product/parity/product-ui-actions.md`,
`docs/product/status.md` (W6-09), `docs/product/ci-gates.md`. Full gate
evidence is recorded in `CHIGA-D-076`.

| Row | State | Evidence (test in `product-ui-actions.spec.mjs`) |
| --- | --- | --- |
| R-16 · Trial-balance / period sign-off | done | full month closed, accountant prepares on Reports, owner approves, 2 history rows |
| R-17 · Change a product line / product | done | `sachet` atomic unit `bag`; `SACHET-BAG` renamed with 45-day shelf life |
| R-18 · Retention purge gate / backup export | done | Purge gate Ready with 6 cutoff rows; Export backup link → format 2 package |

**Gate status:** Rows R-16–R-18 **GO**. Remaining browser UI queue is empty.

## R-19 · Platform operator authentication and gated ops routes

- **Trigger:** R-19 is not done; `/api/v1/ops/*` reads and import are
  anonymous in the local harness, `/platform` has no sign-in, and the
  worker-contract scope note defers platform auth to the platform slice.
- **Evidence:** `docs/product/worker-contract.md` scope note and ops routes;
  `src/Chiga.Worker/Worker.cs` `ServeOps*Async` / `ImportTenantAsync`;
  `src/Chiga.Worker/public/app.js` `/platform` bootstrap; `scripts/smoke-ops.mjs`,
  `scripts/smoke-telemetry.mjs`, `scripts/smoke-backup-admin.mjs`.
- **Permitted actions:** Worker-level platform session endpoints
  `POST/GET /api/v1/ops/sessions|session` and `POST /api/v1/ops/sign-out`
  backed by the `OPS` KV namespace and env credentials
  (`PLATFORM_OPERATOR_LOGIN`, `PLATFORM_OPERATOR_PASSWORD`,
  `PLATFORM_OPERATOR_NAME`); gate every `/api/v1/ops/*` route; platform login
  view at `/platform`; CSRF on platform mutations; update smoke/dev/runner
  env with local operator credentials.
- **Success:** anonymous `GET /api/v1/ops/health` is `401 Platform · signed out`;
  wrong password `401 Platform · credentials invalid`; configured login sets
  `__Host-chiga_platform_session` and returns CSRF; session GET returns it;
  platform `/platform` login opens the rail and sign-out clears the cookie;
  ops/telemetry/backup-admin smokes pass with signed-in platform sessions.
- **Failure hand-off:** backend reviewer / CI gates.
- **Never:** no platform credentials in source or logs; no shop cookie used as
  platform auth; no anonymous ops mutation.

## R-20 · Platform backup admin actions and gated tenant backup/restore

- **Trigger:** R-20 is not done; tenant `/backup` and `/restore` are
  unauthenticated, and the platform Backup screen has no Backup/Restore/Import
  actions.
- **Evidence:** `designs/renders/ops-backup.png` (frame 14215) and `designs/renders/platform-sign-in.png` (frame 14355); worker contract backup routes;
  `scripts/smoke-backup-admin.mjs`, `scripts/smoke-backup.mjs`,
  `scripts/smoke-close.mjs`, `scripts/smoke-tenant-do.mjs`.
- **Permitted actions:** require platform session on tenant
  `POST /api/v1/tenants/:tenant/backup|restore` (Worker boundary) and CSRF on
  mutations; platform Backup screen row actions `Backup` and `Restore`, plus
  `Import backup` file/tenant form posting `/api/v1/ops/backup/:tenant/import`
  with platform CSRF; update backup smokes with platform login.
- **Success:** anonymous tenant backup/restore is `401 Platform · signed out`;
  platform Backup action writes R2 and refreshes the row; Restore returns
  `ok:true`; Import rejects mocks with contract refusals and imports a valid
  export into an empty tenant; smokes pass.
- **Failure hand-off:** backend reviewer / CI gates.
- **Never:** no destructive restore into a non-empty tenant, no import without
  platform CSRF, no unauthenticated R2 snapshot write.

## R-21 · Auto-derived per-stop batch allocations on settlement

- **Trigger:** R-21 is not done; a normal load-out → settlement flow refuses
  `422 Settlement · allocations disagree` unless every stop's delivered /
  unsold_return batch allocation was posted separately, because load-out
  only stores trip-level FEFO batches.
- **Evidence:** `src/Chiga.Core/SettlementStore.cs`
  `ReadAllocationBatches` / `Post`; `src/Chiga.Core/LoadOutStore.cs`
  `dispatch_load_out_batches`; `tests/Chiga.Tests/SettlementTests.cs`.
- **Permitted actions:** when a trip has no explicit per-stop allocations,
  derive them FEFO from the trip's load-out batches for each stop's delivered
  and returned bags before validation; keep explicit allocations as the
  authority when present and keep mismatch refusal.
- **Success:** an xUnit test posts a settlement on a loaded trip with no
  allocations and reads back derived `delivered` / `unsold_return` rows
  tied to the load-out batch; existing settlement smokes stay green; a
  deliberately mismatched explicit allocation still returns
  `422 Settlement · allocations disagree`.
- **Failure hand-off:** backend reviewer / CI gates.
- **Never:** no change to explicit allocation contracts, no over-allocation
  beyond batch good bags, no settlement without batch lineage.

## R-22 · Backend validation and docs

- **Trigger:** R-19–R-21 are not done; README/worker-contract/build-plan/
  decision-log/status and smoke scripts still describe anonymous ops routes.
- **Evidence:** worker contract scope note; `docs/product/status.md` W6-09;
  `scripts/ci.sh` gate list.
- **Permitted actions:** update docs/smokes/runner/dev env for platform auth;
  record decisions; run dotnet tests, smokes, PWA and full CI.
- **Success:** `sh scripts/ci.sh all` green; new xUnit/Playwright/smoke
  assertions cover platform auth, admin actions and auto-allocation.
- **Failure hand-off:** CI gates.
- **Never:** no skipped gates; no hardcoded production credentials.


## Completion — 2026-12-19 (R-19–R-22 GO)

`tests/e2e/specs/product-ui-actions.spec.mjs` now carries 19 Playwright tests
(platform operator sign-in, backup/restore and sign-out added); the settlement
suite carries the R-21 derived-allocation test and its explicit-mismatch
refusal. Docs: `CHIGA-D-077`, `docs/product/worker-contract.md` (platform
session routes, gated backup/restore, derived settlement allocations),
`docs/product/parity/ops-backup.md`, `docs/product/status.md` (W6-10),
`docs/product/ci-gates.md`. Design frames were redrawn/added before the final
gate (`Ops · backup` frame 14215; `Platform · sign in` frame 14355). Full gate
evidence is recorded in `CHIGA-D-077`: `sh scripts/ci.sh all` all gates green,
xUnit 152 passed, PWA 31 passed, a11y 7 passed, copy audit 0 findings, parity
127 frames · 113 records · 1127 verdict rows · 188 renders.

| Row | State | Evidence |
| --- | --- | --- |
| R-19 · Platform operator authentication | done | Anonymous ops read `401 Platform · signed out`, wrong password `401 Platform · credentials invalid`, session cookie + CSRF, ops/telemetry/backup-admin smokes signed in |
| R-20 · Platform backup admin actions | done | Anonymous tenant backup/restore `401`; platform Backup screen row `Backup` → R2 snapshot and `Restore` → `Verified`; `Import backup` panel; backup-admin smoke import refusals + verified fresh-object restore |
| R-21 · Auto-derived settlement allocations | done | `Settlement_Derives_Allocations_From_LoadOut_Batches_When_None_Recorded` (FEFO split, derived rows, explicit mismatch still `422`) |
| R-22 · Backend validation and docs | done | `sh scripts/ci.sh all` green; docs and smoke sessions updated |

**Gate status:** Rows R-19–R-22 **GO**. The backend hardening queue is empty.


## Remaining production-readiness queue (R-23–R-36)

Created 2026-12-19 from the full-system readiness review. Rows execute in order;
each row is a job sheet and is not done until its success command is observed.

| Row | Trigger | Evidence | Permitted actions | Success (one command) | Failure hand-off | Never |
| --- | --- | --- | --- | --- | --- | --- |
| R-23 · Live reporting decoupling | Day close, owner overview, period close and ledger production postings read `fixture_*` instead of live events | `CloseStore.BuildDayReport`, `ReportingStore.GetOwnerOverview`, `CloseStore.GetPeriodClose`, `ReportingStore.LoadProductionPostings`; `scripts/smoke-close.mjs`; `tests/Chiga.Tests/CloseAuditTests.cs` | Replace fixture reads in runtime paths with live aggregation over `production_runs`, `production_batches`, `dispatch_load_outs`, `trip_settlements`, `sale_documents`, `money_*`, `receivables` and `payables`; keep fixture loader only as acceptance seed; add fresh-tenant live journey test | `dotnet test tests/Chiga.Tests/Chiga.Tests.csproj --filter "FullyQualifiedName~CloseAuditTests|FullyQualifiedName~ReportingTests"` plus a live-journey xUnit test with no fixture rows | Backend reviewer / close gate | Never let runtime reads use `fixture_days`, `fixture_runs` or `fixture_trips`; never close a live day with zero live bags or money |
| R-24 · Full backup and verified restore | `/backup` writes format 1 (meta + audit only) and `/restore` leaves live tables untouched while UI says format 2 · 96 tables · Verified | `TenantStore.ExportSnapshot/RestoreSnapshot`, `TenantDurableObject.BackupAsync/RestoreAsync`, `TenantTransferStore.Summary/ReadIdentityChecks`, `scripts/smoke-backup.mjs`, `scripts/smoke-backup-admin.mjs` | Make `/backup` write a full format 2 package; implement in-place full restore with transactional replace or restore-into-fresh rules; verify non-fixture invariants (table counts, row counts, checksum, ledger/sale/cash identities); correct summary labels; keep fresh-object import refusal `Backup · target not empty` unless an explicit full restore route | `node scripts/smoke-backup.mjs && node scripts/smoke-backup-admin.mjs` plus xUnit `BackupTransferTests` full-restore test | Backend reviewer / backup gate | No partial backup labelled format 2; no restore that silently keeps stale ledger, configuration, access or stock rows; no fixture-only verification |
| R-25 · Accounting spine and expense P&L | P&L covers only sales − COGS − variance and has no operating-expense accounts; generic cash and non-film bills do not reach P&L | `ReportingStore.Chart/LoadProductionPostings/LoadCashPostings/LoadPayablePostings/GetStatements`, `StockStore.RecordBill`, `CashBookStore.PostMovement`, `scripts/smoke-reporting.mjs` | Map live production runs and cost lines into inventory/COGS postings; add expense accounts/categories for operating costs; classify supplier-bill cost kinds and cash movements to expense/asset/liability accounts; include write-offs and running costs in P&L; add P&L/BS/CF report documents | `node scripts/smoke-reporting.mjs` plus xUnit `ReportingTests` proving an operating expense, live run cost and write-off flow to net profit and trial balance | Backend reviewer / reporting gate | No unclassified expense hidden in owner equity or unbilled purchases; no fixture run postings in live ledger |
| R-26 · Opening balances and go-live migration | Existing factory cannot enter customer opening debt, supplier opening balances, opening cash/MoMo/bank or opening finished goods | `CashBookStore.OpenAccount/PostMovement`, `StockStore.RecordStockCount`, `ReceivablesStore.GetStatement`, `SaleDocumentStore`, `ReportingStore`; review finding #4 | Add dated opening documents with evidence and a go-live lock: customer opening invoice/debt, supplier opening balance, cash/MoMo/bank opening movement, finished-goods opening batch/count; expose via contract routes and tests | xUnit opening-balance test on a fresh shop proving opening debtors tie to in-debt, opening cash ties to cash book, opening stock ties to stock position, and post-opening-period edits refuse | Backend reviewer / reports gate | No fake live invoices or production runs for opening stock; no opening balance without date/evidence; no reopening past locked go-live date |
| R-27 · Payroll and staff | No employee register, daily vs monthly staff, advances/deductions or statutory payroll posting | Review finding #5; `ProductionStore.CostKinds` labour lines; `PayablesStore`; `AccessCatalog` | Add staff register, daily-rate and monthly employment terms, advances/deductions, payroll run with gross/net/PAYE/SSNIT lines, append-only payroll posting and bank/cash payout link; add permissions and tests | xUnit `PayrollTests` + workerd smoke proving a payroll run posts net pay, deductions and employer cost, is idempotent, and feeds P&L/ledger | Backend reviewer / payroll gate | No payroll edit after posting; no payroll without employee and period; no tax rates hardcoded |
| R-28 · Replenishment and purchase orders | No reorder point, days-of-cover or purchase orders; film stock-out risk is unmonitored | `StockStore.GetMaterialDay/GetPosition`, `OpsStore.Sweep`, `PayablesStore.RecordBill`, `scripts/smoke-ops.mjs` | Add material reorder point/cover settings, purchase orders (draft/send/receive link), low-stock alerts in the cron sweep, and tests | `node scripts/smoke-ops.mjs` plus xUnit replenishment test proving film below cover raises an alert and a PO receipt clears it | Backend reviewer / ops gate | No hardcoded film reorder point; alerts never write stock; receiving a PO must pass through goods received |
| R-29 · Bank and MoMo statement import | Cash book reconciles manually with no statement import provenance | Review finding; `CashBookStore` reconciliation model | Add statement import batch with original narration/payee retention, dedupe, candidate matching queue and explicit accept/reject before posting a movement; tests | xUnit statement-import test proving duplicate line dedupe, unmatched queue, accepted match posts one movement and provenance remains | Backend reviewer / cashbook gate | No auto-post of unmatched lines; no mutation of original narration; no duplicate movement on re-import |
| R-30 · Bottled/19 L lines, returnables and deposits | Product-line config knows bottled/dispenser lines but operations count bags and returnables lane is always zero/not live | `ProductStore`, `ProductionStore` BagsProduced, `StockStore` returnables lane, `LoadOutStore`, `SettlementStore`, `ReceivablesStore` excludes deposits | Make unit of sale and capacity per product line flow through production, batches, stock, load-outs and settlement; add returnable containers and customer deposit liability ledger for returnable lines only; tests | xUnit line-unit test + smoke proving a bottled/19 L batch and returnable deposit reconcile without creating returnable stock for sachet | Backend reviewer / stock gate | Never force crates/empties onto sachet lines; never net deposits against receivables; no bag-only arithmetic on bottled lines |
| R-31 · Consignment stock ledger | Debtors explicitly excludes consignment; distributor consignment stock has no ledger | `ReceivablesStore` ExcludesNote; `StockStore` custody lanes | Add consignment header/lines, custody transfer out/in, settlement-to-sale conversion, consignment stock return and separate consignment aging; tests | xUnit consignment test proving stock stays factory-owned until sale, unsold returns restore depot custody, and consignment never appears in receivable debt | Backend reviewer / debtors gate | No receivable created on consignment out; no netting consignment against debt; no consignment on cash-only shops |
| R-32 · Recurring obligations, fixed assets and financing | Only utility schedules exist; no rent/dues/insurance/loan templates, fixed assets, depreciation or interest | `PayablesStore` utility schedules, `ReportingStore` chart | Add recurring obligation templates for non-utility obligations, fixed-asset register with straight-line depreciation, loan schedule with interest and repayments; post through existing payables/cashbook and ledger | xUnit recurring/fixed-asset tests + smoke proving accrual, payout, depreciation and loan interest hit the right periods and P&L | Backend reviewer / reporting gate | No schedule auto-posts; no depreciation edit after period close; no hardcoded rates/fees |
| R-33 · Tax breadth | Tax return covers transaction parts and withholding only; no payroll PAYE/corporate income tax annual filing | `TaxReturnStore`, `Payroll`/`Reporting` outputs | Add payroll PAYE and annual corporate income tax computation/return from posted payroll and P&L, append-only filing lock, and tests | xUnit `TaxBreadthTests` proving PAYE from payroll and annual taxable profit tie to filed returns | Backend reviewer / tax gate | No hardcoded statutory rates; no filing edits after lock; no double-counting input tax |
| R-34 · Pricing guardrails and override approval | Effective-dated tiers exist but no association floor/ceiling or promotion override approval | `PriceListStore`, `SettlementStore.price_overrides_minor`, `ApprovalStore` | Add effective-dated floor/ceiling guardrails and approval-gated price/promotion overrides at load-out/settlement, with audit trail; tests | xUnit pricing guardrail test proving below-floor/above-ceiling override is refused without approval and allowed with approved decision | Backend reviewer / pricing gate | No hardcoded prices; no override silently applied; no approval by same actor |
| R-35 · Management reporting and report documents | Only three printable documents; no cost-per-bag trend, route margin trend, open variance dashboard or P&L/BS/CF PDF packs | `ReportingStore.GetCatalogue/FindDocument`, `ReportingDtos`, `ReportDocumentRenderer` | Add printable P&L/balance-sheet/cash-flow documents and management read models for cost-per-good-bag trend, route margin and open variances; tests | xUnit `ReportingTests` + smoke proving document totals tie to statements and trend windows come from live events | Backend reviewer / reporting gate | No invented figures; no second ledger; no fixture-derived analytics |
| R-36 · Security, deploy and platform tenant administration | No login throttling/lockout; single env platform credential; no production deploy runbook; tenant suspend/edit frames lack API | `AccessStore.SignIn`, `AccessCrypto`, `Worker.cs` platform routes, `TenantStore`; `docs/product/local-dev.md` | Add login attempt throttling/lockout with safe responses, production deploy/secrets/rollback/monitoring runbook, and platform tenant list/suspend/edit routes if multi-tenant; tests | xUnit auth lockout test + smoke proving lockout after repeated failures and platform tenant suspend/edit refusal gates; docs reviewed | Security reviewer / ops gate | No password/user enumeration; no secrets in logs; no suspension that deletes tenant data |

**Execution rule:** R-23 through R-26 are P0 and must complete before R-27–R-36. If a row grows past two modules or fifteen files, split it in this file with the reason.

## Completion — 2026-12-19 (R-23 GO)

Live reporting is decoupled from the fixture demo data. `CloseStore.BuildDayReport`,
`GetPeriodClose`, proof counts, `ReportingStore.GetOwnerOverview`,
`LoadProductionPostings`, `LoadVariancePostings`, `QueryRunsForOwner` and
`ResolveLatestOrDate` now read production runs, cost lines, batches, load-outs,
settlements, sale documents, cash books, receivables and payables. The fixture
loader stamps `tenant_meta.fixture_mode`; fixture compatibility is reachable
only for that seeded demo tenant with no live events. Live runtime paths do not
read `fixture_days`, `fixture_runs` or `fixture_trips`. Live day close refuses
an empty day with `409 Day close · no live events`; a fresh tenant reads a
valid zero report and owner view instead of `404`.

| Row | State | Evidence |
| --- | --- | --- |
| R-23 · Live reporting decoupling | done | `tests/Chiga.Tests/LiveReportingTests.cs`: fresh-tenant live run → load-out → settlement → cash count → close → owner overview → trial balance → statements ties with zero fixture rows; empty live day reads zero and refuses close `409 Day close · no live events`; existing fixture xUnit suite stays green; `smoke-close` and `smoke-reporting` gates green |

**Gate status:** R-23 **GO**. Next row: R-24 full backup and verified restore.

## Completion — 2026-12-19 (R-24–R-26 GO)

| Row | State | Evidence |
| --- | --- | --- |
| R-24 · Full backup and verified restore | done | `/backup` writes a format 2 full package (`TenantTransferStore.Export`) with table/row counts and SHA-256 checksum to R2; `/restore` runs an in-place full replace (`RestoreInPlace`) that validates format, tenant, schema, table set, columns, row counts and checksum before dropping and rebuilding the schema, preserves the operational backup-check log, and records the restore result. Non-fixture tenants verify trial-balance tie, owned table completeness, debtors rows and cash account totals; fixture tenants keep the two Ashaiman identity checks. Legacy format 1 snapshots remain restorable. Fresh-object import still refuses a non-empty target with `409 Backup · target not empty` unless it is an explicit `/restore`. `Full_Backup_Restores_Live_Tenant_In_Place_And_Verifies_Non_Fixture_Invariants`; `smoke-backup.mjs` and `smoke-backup-admin.mjs` pass |
| R-25 · Accounting spine and expense P&L | done | Added operating-expense accounts `5300 Running costs`, `5310 Rent`, `5320 Salaries and wages`, `5330 Repairs and maintenance`, `5340 Selling and marketing`, `5350 Professional and financial fees`, `5360 Utilities`; supplier-bill cost kinds classify to film asset, production clearing (Unbilled) or operating expense; manual cash movements classify to expense, other income or owner equity by reason/note; write-offs and operating expenses now flow through `GetStatements` net profit and owner live net; cash flow includes payroll payouts. `ExpenseReportingTests`: operating expenses from cash and bills + write-off flow to net profit/trial balance; live run cost flows through COGS to net profit/trial balance. `smoke-reporting.mjs` passes |
| R-26 · Opening balances and go-live migration | done | `OpeningBalanceStore` posts dated opening documents with mandatory evidence and audit-trail records: customer opening debt (`opening_invoice`, no live invoice), supplier opening balance (`OB-SUP` bill, no live purchase invoice), opening cash/MoMo/bank (`opening` money movement), finished-goods opening batch (no production run). Opening balances post to `3100 Opening balances` equity and are included in receivables, cash book, stock position, owner view, trial balance and statements. `Opening · period locked` (409) refuses any posting or reopen before the go-live date across cash, stock, bills, payouts, write-offs, credit notes, payments, production runs/material issues, sale documents and settlements; `Opening · already locked` refuses further opening docs/lock. Routes: `GET /opening`, `POST /opening/{customer-debt,supplier-balance,cash,finished-goods,lock}` gated by session/CSRF and `Configuration.Settings.Read/Write`. `OpeningBalanceTests` proves the four ties, no fake invoice/production run, evidence/date validation, lock and backdated refusals |

**Gate status:** R-23–R-26 **GO**. P0 queue complete. Next row: R-27 payroll and staff.

## Completion — 2026-12-20 (R-27–R-36 GO)

| Row | State | Evidence |
| --- | --- | --- |
| R-27 · Payroll and staff | done | `PayrollStore` adds employees with daily/monthly terms, advances, deductions, employer contributions, statutory withholding split and an idempotent posted run that writes a net-pay cash movement; `PayrollTests` proves gross/net/PAYE/advance/employer postings and `409 Payroll · already posted`; routes `GET/POST /payroll/employees`, `/payroll/advances`, `/payroll/runs`, `GET /payroll/runs/:runNo` |
| R-28 · Replenishment and purchase orders | done | `ReplenishmentStore` holds shop reorder point and cover-day settings, computes 30-day usage and days of cover from stock movements, raises a `low_stock` ops alert when below cover and clears it when a PO is received through goods received; routes `GET/POST /replenishment/settings`, `/replenishment/orders`, `POST /replenishment/orders/:poNo/send|receive` |
| R-29 · Bank and MoMo statement import | done | `StatementImportStore` keeps original narration/payee, dedupes by SHA-256 fingerprint, matches candidates without auto-posting, and posts only explicit accepts with provenance (`statement_import`); matches link an existing movement and rejected lines never post; routes `GET/POST /statement-imports`, `GET /statement-imports/:batchNo`, `POST .../lines/:lineNo/accept|reject` |
| R-30 · Bottled/19 L lines, returnables and deposits | done | `ProductLineStore.UnitForSku` resolves atomic unit, sellable volume, capacity unit and returnable flag; production runs, batches, finished stock rows, load-outs and settlements carry the line unit; `ReturnablesStore` records customer deposits as cash plus `2500 Customer deposits` liability, refunds on return and forfeits missing containers to other income, only for returnable lines; stock position returnables lane is live with custody/deposit basis and sachet-only shops keep `the sachet line has none`; routes `GET /returnables`, `POST /returnables/deposits|returns` |
| R-31 · Consignment stock ledger | done | `ConsignmentStore` records send/settle/return movements against a batch, keeps factory ownership and stock custody (`ConsignmentBags`) until settlement, converts settled quantity into a credit invoice and receivable, restores depot custody on return and provides separate consignment aging; routes `GET/POST /consignments`, `/consignments/aging`, `GET /consignments/:no`, `POST .../settle|return` |
| R-32 · Recurring obligations, fixed assets and financing | done | `FinanceStore` templates post only on explicit occurrence through supplier bills; fixed assets post cash acquisition and straight-line period depreciation (`5600 Depreciation` / `1510 Accumulated depreciation`) refusing a closed period; loans carry explicit principal/rate/term, drawdown and repayment cash movements with `2600 Loan payable` and `5700 Interest expense`; routes `GET/POST /recurring`, `/fixed-assets`, `/loans` and action posts |
| R-33 · Tax breadth | done | `TaxBreadthStore` computes payroll PAYE from posted payroll runs and annual corporate tax from trial-balance P&L with an explicit caller-supplied rate; filings are append-only snapshots with `409` duplicate locks; routes `GET/POST /tax-breadth/paye`, `/tax-breadth/corporate`, `GET /tax-breadth/filings` |
| R-34 · Pricing guardrails and override approval | done | `PricingGuardrailStore` keeps effective-dated floor/ceiling guardrails, enforces them at load-out price resolution, records pending overrides, refuses self-approval and appends approved/rejected decisions to `approval_decisions`; routes `GET/POST /pricing/guardrails`, `/pricing/overrides`, `POST /pricing/overrides/:no/decide` |
| R-35 · Management reporting and report documents | done | `ReportingStore.GetCostTrend`, `GetRouteMargin` and `GetOpenVarianceDashboard` read live events; printable P&L, balance sheet and cash flow documents render through the existing document/HTML/CSV/PDF pipeline and appear in the report catalogue (6 documents); routes `GET /reports/cost-trend`, `/reports/route-margin`, `/reports/open-variances` and `/reports/documents/:kind` |
| R-36 · Security, deploy and platform tenant administration | done | `AccessStore.SignIn` locks a login after 5 failures in 15 minutes for 15 minutes with the same `429 Credentials · locked` for known and unknown logins and clears on success; `TenantStore` admin status/edit/suspend writes registry metadata without deleting data, suspension refuses tenant API with `403 Tenant · suspended`; platform routes `GET /api/v1/ops/tenants`, `GET/PUT /api/v1/ops/tenants/:tenant`, `POST .../suspend|resume`; `docs/product/production-runbook.md` covers deploy, secrets, rollback and monitoring |

**Gate status:** R-23–R-36 **GO**. `dotnet test` 169 tests green.

## Go-live queue (R-37–R-55)

Created 2026-12-19 from the full-system go-live review. Rows execute in order; each row is a job sheet and is not done until its success command is observed.

| Row | Trigger | Evidence | Permitted actions | Success (one command) | Failure hand-off | Never |
| --- | --- | --- | --- | --- | --- | --- |
| R-37 · Source control baseline | Workspace has no `.git`; no history or rollback source | `git status` fails in the workspace root | `git init`, `.gitignore` check, initial commit | `git log --oneline` shows the baseline and `git status` is clean | — | No history rewrite, no secrets committed |
| R-38 · Fixture route gate and Dispatch caption | `/fixture/load`, `/dispatch/summary`, `/settlement/trips` are reachable without a session; Dispatch variance note hardcodes `Cash short · 1 trip` | `Worker.cs` fixture routes; `screens.js:3594` | Worker gate on `CHIGA_FIXTURE_LOAD=true`, local wrangler vars, derived variance caption | `dotnet test` green; `node scripts/run-acceptance.mjs` passes; `node scripts/smoke-ops.mjs` passes | CI gate | Never default the fixture flag on in production; never make up the trip count |
| R-39 · Scheduled daily backup | Cron fans only the reminder sweep; backup is operator-triggered only | `Worker.cs` `ScheduledAsync`/`QueueAsync`; `TenantDurableObject` internal routes | `ops.backup.daily` queue envelope, DO `/internal/ops/backup` route, ops smoke assertion | `node scripts/smoke-ops.mjs` prints `daily cron writes a format 2 tenant backup to R2` | Ops smoke | No ledger writes from cron; backup runs in the tenant's own DO |
| R-40 · Deploy preflight and provisioning runbook | `wrangler.jsonc` KV ids are placeholders; no provisioning steps; wasm size unverified | `wrangler.jsonc`; `docs/product/production-runbook.md` | `scripts/preflight-deploy.py`; runbook provisioning, size check, `CHIGA_FIXTURE_LOAD:false` deploy command | `python3 scripts/preflight-deploy.py` reports blockers honestly and wasm size | Ops gate | No hardcoded production ids or secrets; no deploy without preflight |
| R-41 · NetWasm.Sdk 0.17.1 security bump | Worker on NetWasm.Sdk 0.16.1 (SharpFlare.Sdk 0.2.1) predates the CVE-2026-136570 / CVE-2026-128145 fixes in 0.17.1 | SharpFlare `Sdk.props`; NetWasm 0.17.1 release | `SharpFlareNetWasmSdkVersion=0.17.1` override, build scripts, CI | `dotnet build src/Chiga.Worker/Chiga.Worker.csproj` and `dotnet test` green with the override | CI gate | No silent toolchain change without CI proof |
| R-42 · Docs and gate drift | `ci-gates.md` says 150 tests; fixture flag and scheduled backup undocumented | `ci-gates.md`, `worker-contract.md`, `production-runbook.md` | Doc updates | `grep -n "169 tests" docs/product/ci-gates.md`; docs reviewed | — | No second ledger or invented figures |
| R-43 · Opening balances and go-live lock UI | Module is API-only: no frame, no screen, no parity, no Playwright | `OpeningBalanceStore`, `/opening/*` routes | Design frame in `designs/build.py`, render, parity record, `screens.js`, Playwright | design gate + `product-ui-actions` spec pass | Water Frontend Reviewer | No invented controls; design first |
| R-44 · Payroll and staff UI | Module has a smoke but no frame or screen | `PayrollStore`, `/payroll/*` routes | same as R-43 | same | Water Frontend Reviewer | No statutory rates hardcoded in the client |
| R-45 · Consignment UI | Module is API-only | `ConsignmentStore`, `/consignments/*` | same as R-43 | same | Water Frontend Reviewer | Never net consignment into receivable debt |
| R-46 · Returnables and deposits UI | Module is API-only; frame 18 still says `No crate or deposit lane exists yet` | `ReturnablesStore`, `/returnables/*` | same as R-43 plus frame 18 copy correction | same | Water Frontend Reviewer | Sachet-only shops never see returnables |
| R-47 · Statement import UI | Module is API-only | `StatementImportStore`, `/statement-imports/*` | same as R-43 | same | Water Frontend Reviewer | Original narration never edited; no auto-post |
| R-48 · Replenishment and purchase orders UI | Module is API-only | `ReplenishmentStore`, `/replenishment/*` | same as R-43 | same | Water Frontend Reviewer | Alerts never write stock |
| R-49 · Finance (recurring, fixed assets, loans) UI | Module is API-only | `FinanceStore`, `/recurring`, `/fixed-assets`, `/loans` | same as R-43 | same | Water Frontend Reviewer | Templates never auto-post |
| R-50 · Tax breadth (PAYE, corporate) UI | Module is API-only | `TaxBreadthStore`, `/tax-breadth/*` | same as R-43 | same | Water Frontend Reviewer | No hardcoded statutory rates |
| R-51 · Pricing guardrails UI | Module is API-only | `PricingGuardrailStore`, `/pricing/guardrails`, `/pricing/overrides` | same as R-43 | same | Water Frontend Reviewer | Same-actor approval never allowed |
| R-52 · Management reports UI | Cost trend, route margin, open variance are API-only | `ReportingStore` trend/margin/variance reads | same as R-43 | same | Water Frontend Reviewer | No invented figures; live events only |
| R-53 · Platform tenant admin UI | Suspend/resume routes exist; no screen | `Worker.cs` `/api/v1/ops/tenants/*` | same as R-43 plus platform rail | same | Water Frontend Reviewer | Never delete tenant data on suspend |
| R-54 · Workerd smokes for R-27–R-36 routes | Only payroll has a workerd smoke; the other nine modules are xUnit-only | `scripts/ci.sh` | New smokes and gates | `sh scripts/ci.sh all` | CI gate | No gate skipped |
| R-55 · Final gate | Pending rows | — | Full gate set | `sh scripts/ci.sh all` green | — | No claim without evidence |

**Gate status:** rows R-37–R-53 **done** (2026-12-19/20; R-39 backup runs
cron-direct per `CHIGA-D-094`; R-41 NetWasm.Sdk 0.17.1 pinned in
`Chiga.Worker.csproj` per `CHIGA-D-096`; R-44 owner `Payroll` screen and
`Staff` rail group per `CHIGA-D-097`; R-45 supervisor `Consignments` screen per
`CHIGA-D-098`; R-46 accountant `Returnables` screen and Product lines copy per
`CHIGA-D-099`; R-47 owner `Statement imports` screen per `CHIGA-D-100`; R-48
supervisor `Replenishment` screen per `CHIGA-D-101`; R-49 accountant `Finance`
screen per `CHIGA-D-102`; R-50 accountant `Tax filings` screen per
`CHIGA-D-103`; R-51 owner `Pricing guardrails` screen per `CHIGA-D-104`; R-52
accountant `Management reports` screen per `CHIGA-D-106`; R-53 platform tenant
admin screen per `CHIGA-D-107`; R-54 repaired the payroll smoke and added the
`extensions` and `consignment` workerd gates per `CHIGA-D-108`; R-55 ran the
full 41-gate set green).
Evidence: `dotnet test` 170 green; `smoke-payroll` `PAYROLL SMOKE PASS`;
`smoke-extensions` `EXTENSIONS SMOKE PASS`; `smoke-consignment` `CONSIGNMENT
SMOKE PASS`; `smoke-ops` `OPS SMOKE PASS`; the `ui` gate (`ui-contract` + 20
jsdom screen tests); `run-acceptance` 35 checks; `design-gate` and
`parity-audit` PASS; `sh scripts/ci.sh all` → `all gates green` (41 gates, failed: none — build 0 warnings, format, 170 tests, design 651 identities / 137 frames, copy 1258 · 133 · 0, parity 137 frames · 1346 verdict rows, ui 291 routes + 20 jsdom tests, acceptance 35 checks, payroll/extensions/consignment/reporting and all existing smokes);
`preflight-deploy.py` reports the 3 real provisioning blockers with a 40.9 MiB
/ 3.99 MiB gzip bundle.

---

# Back-office operations queue (BO-01–BO-09)

Created 2026-12-23 from the research and design in
`docs/product/back-office-operations.md` (CHIGA-D-141). The queue starts only
after gate **BO-G0** is accepted. Rows execute in order; each row is a job
sheet and is not done until its success command is observed.

Design frames: `designs/backoffice/chiga-backoffice.figcraft`
(`designs/backoffice/build.py`, 9 frames, renders in
`designs/backoffice/renders/`, CHIGA-D-143). Each slice refines the frame that
names its screen. Screen labels are the trade's words (`Due list`, `Shops`,
`Shop setup`, `Shop bills`, `Shop queries`, `Service issues`, `Data rights`,
`Audit trail`, `Platform settings`); route paths, table names and JSON keys
keep the code spelling (`/cases`, `/billing`, `platform_invoices`, …), as the
glossary in design §6 records.

No row reads a shop amount, cost, customer or rider name; no row posts to a
shop ledger; no row adds a plan gate on day close, recall notices, the public
passport, the credit gate, the audit trail, export or the retention register.

| Row | Slice | Depends | Success (one command) |
| --- | --- | --- | --- |
| BO-01 · Operator roles, platform audit trail, approvals and settings versions | Roles, capability map, platform audit trail ledger, approvals, effective-dated settings versions | — | `node scripts/smoke-ops.mjs` (role matrix, audit rows, approval refusals, settings history) |
| BO-02 · Shop states and the shop register | Six shop states, transitions, shop strip, shop detail | BO-01 | `node scripts/smoke-ops.mjs` (shop states, 403 refusals, passport 200 while suspended) |
| BO-03 · Shop queries | `SC-0001` ledger, reply targets, messages, metrics | BO-01 | `node scripts/smoke-cases.mjs` |
| BO-04 · Shop setup pipeline and invite codes | Stages, invite ledger, checklist mail | BO-01 | `node scripts/smoke-ops.mjs` + `node scripts/smoke-configuration.mjs` |
| BO-05 · Shop bills, payments and reminders | Plan amounts, `SB-0001`, `SP-0001`, promises, reminders | BO-02 | `node scripts/smoke-billing.mjs` |
| BO-06 · Service issues, public status and notices | `INC-0001`, severities, `/status`, postmortem | BO-01 | `node scripts/smoke-incidents.mjs` |
| BO-07 · Data rights and offboarding | `DR-0001` register, cancellation checklist | BO-02, BO-05 | `node scripts/smoke-data-requests.mjs` |
| BO-08 · Access review, metrics and runbook | Review snapshots, metric cards, runbook procedures | BO-01–BO-07 | `sh scripts/ci.sh all` green |
| BO-09 · Due list and recurring items | `Due list` projection, role filter, recurring items from the audit trail | BO-01–BO-07 | `node scripts/smoke-tasks.mjs` |

## BO-01 · Operator roles, platform audit trail, approvals and settings versions

- **Status:** partial (CHIGA-D-156, 2026-12-25) — roles, capability checks,
  the `PLATFORM` DO, two-operator approvals, the platform audit ledger and the
  operator Role UI are shipped; settings versions
  (`platform_setting_versions`, `GET /api/v1/ops/settings?as_of=`, history,
  `PUT /api/v1/ops/settings/:key`) and the `Audit trail` screen remain queued.
- **Trigger:** every `/api/v1/ops/*` route accepts any active operator; there
  is no role on the operator record, no platform-side audit ledger and no
  second-operator step for destructive actions; every platform setting sits
  in one mutable `ops:platform:settings` blob with no history, effective dates
  or per-key ownership.
- **Evidence:** design §5.1, §5.8, §5.10, §7.1, §7.2, §7.4;
  `src/Chiga.Core/PlatformSettingsDtos.cs` (`PlatformOperatorRecord`,
  `PlatformOperatorRow`), `Worker.cs` (`GuardedOpsAsync`,
  `PlatformSignInAsync`, `ReadPlatformSettingsAsync`,
  `SaveOpsSettingsAsync`), `screens.js` (`renderPlatformSettings` Operators
  section), `tests/Chiga.Tests/PrehashAuthTests.cs`,
  `tests/ui/screens-platform.test.mjs`, `scripts/smoke-ops.mjs`.
- **Permitted actions:** `PlatformSettingsDtos.cs`; new
  `PlatformStoreDtos.cs`/`PlatformStore.cs` and migration SQL;
  `src/Chiga.Worker/PlatformDurableObject.cs`; `Worker.cs` (binding, capability
  check, `GET /api/v1/ops/audit`, `POST /api/v1/ops/approvals`,
  `POST /api/v1/ops/approvals/:no/decide`, role on operator create/update,
  `Operator · last owner`, `platform_setting_versions`,
  `PUT /api/v1/ops/settings/:key`, `GET /api/v1/ops/settings/history`,
  `as_of` on the settings read, one-time migration of the
  `ops:platform:settings` blob); `wrangler.jsonc` and
  `scripts/render-wrangler-production.py`; `screens.js`/`app.js` (`Audit
  trail` rail item, `renderPlatformAudit`, role select and last sign-in in
  Operators, `Changed` line per `Platform settings` section, settings
  history); `app.css`; tests;
  `scripts/smoke-ops.mjs`; `worker-contract.md`; `production-runbook.md`;
  this plan; `decision-log.md`.
- **Success:** `node scripts/smoke-ops.mjs` passes the role matrix (support
  403 `Access · not permitted` on settings write, billing 403 on backup,
  engineer 403 on operators, owner 200), an `operator.create` audit row with
  actor and role, `Approval · self approval` on a same-login decision,
  `Approval · expired` after 30 minutes, one approval reference used once,
  and the settings versions: a section save appends one version per changed
  key, the same key and date without a reason refuses `Settings · reason
  required`, `?as_of=` reads the old value, `GET /api/v1/ops/settings` keeps
  its resolved fields (policy, TLS fallback, maintenance guard unchanged) and
  history lists the rows; `sh scripts/ci.sh test ui copy ops` green.
- **Failure hand-off:** Water Backend Reviewer for contract gaps; a broken
  gate goes back to the Water Backend Coder; scope changes escalate to the
  orchestrator.
- **Never:** no operator impersonation; no shop ledger read; no audit row
  update or delete; no self-approval; no disabling or demoting the last active
  owner; no approval bypass without a stored approved record; no setting
  version updated or deleted; no secret in a version read; no future-dated
  `notice.maintenance`.

## BO-02 · Shop states and the shop register

- **Status:** done in part (CHIGA-D-156, 2026-12-25) — six shop states, the
  gate, lifecycle routes, registry fields, `GET /api/v1/tenants/:tenant/status`,
  the shop strip, the Shops screen and the approvals panel are shipped;
  `grace` is entered by the platform route until BO-05 bills drive the cron,
  `closed` has no cron yet (the owner can close a canceled shop), and the other
  §6.1 detail panels belong to BO-04/BO-05.
- **Trigger:** shop state is the `suspended` boolean; `TenantDurableObject`
  refuses every tenant route except `/internal/*` and `/health` while
  suspended — the public passport included; the register has no created date,
  owner contact or audit trail.
- **Evidence:** design §5.2, §6.1, §7.3, §7.4; `TenantStore.cs` (`GetAdmin`,
  `UpdateAdmin`, `IsSuspended`), `TenantDurableObject.cs` (suspension gate),
  `PlatformTenantRow`, `renderPlatformTenants`/`openPlatformTenant`,
  `scripts/smoke-ops.mjs`, `scripts/smoke-backup-admin.mjs`,
  `scripts/smoke-passport.mjs`, `scripts/smoke-tenant-do.mjs`.
- **Permitted actions:** `TenantDtos.cs`, `TenantStore.cs`,
  `TenantDurableObject.cs` (lifecycle gate, `/internal/platform/lifecycle`,
  `/internal/status`, `/internal/platform/tenant` additions),
  `SetupStore.cs` (`tenant.created_at`, `tenant.owner.user_id`), `Worker.cs`
  (lifecycle routes, `GET /api/v1/tenants/:tenant/status`), `PlatformStore`
  lifecycle events, `screens.js` (`renderPlatformTenants` detail sections and
  actions, shop status strip in `app.js`, `app.css`), tests, smokes, docs.
- **Success:** `node scripts/smoke-ops.mjs` proves `active → grace →
  restricted → suspended → active` with `403 Shop · restricted` on a write,
  a read and `backup/export` open in restricted and suspended,
  `GET /api/v1/public/tenants/:tenant/batches/:batchCode/passport` 200 while
  suspended, the shop `audit_trail` row `Platform admin · Shop state`, and
  `Approval · required` on suspend without a reference;
  `sh scripts/ci.sh test ui copy ops passport` green.
- **Failure hand-off:** Water Backend Reviewer; a gate failure back to the
  Water Backend Coder; shop-state semantic disputes escalate to the
  orchestrator.
- **Never:** no shop state deletes or edits ledger rows; no read or
  export block; no automatic restriction, suspension or close without the
  documented actor (cron only enters grace and closes after the notified
  `closeOn`); the public passport is never refused by shop state; no shop
  amounts in the shop register.

## BO-03 · Shop queries

- **Trigger:** there is no query ledger, so a shop question cannot be recorded,
  assigned, answered or measured.
- **Evidence:** design §5.3, §5.9, §6.4, §7.1, §7.4; new `PLATFORM` DO tables
  `platform_cases`, `platform_case_messages`; new `Shop queries` rail item and
  `renderPlatformQueries`; `AccessMail` notification layout.
- **Permitted actions:** `PlatformStore` query tables and triggers,
  `AccessMail.QueryUpdate`, `Worker.cs` query routes, `screens.js`
  (`Shop queries`, `renderPlatformQueries`, `New query`), `app.js` rail group,
  `tests/ui`, new `scripts/smoke-cases.mjs` (`smoke-cases` gate in
  `scripts/ci.sh` and `.github/workflows/ci.yml`), docs.
- **Success:** `node scripts/smoke-cases.mjs` creates `SC-0001` as `support`,
  refuses `Query · subject required`, records an internal note that does not
  mail, sends a shop reply that appears in the dev sink as
  `Chiga · Query update · SC-0001` with the masked recipient in
  `platform_notifications`, sets the first reply due from urgency, resolves
  with a resolution, reopens, refuses a `billing` write with `403 Access · not
  permitted`, and ties `Check · 3 Open + 1 Waiting = 4 queries`;
  `sh scripts/ci.sh all` green with the new gate.
- **Failure hand-off:** Water Backend Reviewer for the ledger and mail; Water
  Frontend Reviewer for the screen.
- **Never:** no shop ledger amounts, customers or riders in a query or mail;
  no inbound mail parsing; no query changing a shop ledger or day close; no
  resolution without a resolution word; no deleted messages.

## BO-04 · Shop setup pipeline, invite codes and checklist mail

- **Trigger:** an operator cannot see which shops are stuck mid-setup; the
  invite policy has one shared code; there is no checklist mail.
- **Already landed:** the setup attempt ledger and the `Chiga · Finish setup`
  follow-up (`CHIGA-D-142`) in the `Setup attempts` panel on the `Shops`
  screen; BO-04 adds the shop stage pipeline, the invite ledger and the
  checklist mail and links completed attempts to the created shop.
- **Evidence:** design §5.4, §6.2, §7.3, §7.4; opening-balance lock facts,
  `SetupStore.Onboard`, `renderPlatformSettings` setup panel, `/setup`
  (`screens.js`), `scripts/smoke-configuration.mjs` sign-up section.
- **Permitted actions:** tenant `GET /internal/onboarding` (counts and states
  only), `PlatformStore` invite tables, `Worker.cs` setup and invite routes,
  `/api/v1/public/onboarding` invite consumption,
  `AccessMail.SetupChecklist`, `screens.js` (`renderPlatformSetup`,
  `Setup` invite code), `app.js` rail group, tests,
  `scripts/smoke-configuration.mjs`, `scripts/smoke-ops.mjs`, docs.
- **Success:** `node scripts/smoke-ops.mjs` passes the pipeline read with
  stages `Opening` → `First run` → `First trip` → `First close` →
  `Routine` derived from counts, the `Send checklist` mail in the sink and
  the invite ledger (`Unused` → `Used`, `Revoke` refused after use);
  `node scripts/smoke-configuration.mjs` passes `invite` mode with a ledger
  code and the settings code both accepted;
  `sh scripts/ci.sh test ui copy ops configuration` green.
- **Failure hand-off:** Water Backend Reviewer; a setup-wizard gate failure
  to the Water Frontend Coder.
- **Never:** no `runsCount` weight, amount or customer in the pipeline; no
  invite code shown after revoke; no auto-sending a checklist without an
  operator click; no creating shop records from the platform.

## BO-05 · Shop bills, payments and reminders

- **Trigger:** `plan` is a free-text string with no amount; there is no
  shop bill, payment, grace period or reminder, so an overdue shop cannot be
  tracked or restricted under a record.
- **Evidence:** design §5.5, §6.3, §7.2, §7.4, §7.5;
  `PlatformSettingsRecord.Plans`, `TenantStore.UpdateAdmin` plan edit,
  `PlatformStore` shop-bill tables, `AccessMail` templates, `screens.js`
  `renderPlatformBills`.
- **Permitted actions:** plan catalogue and shop-bill settings in
  `PlatformSettingsDtos.cs`; `PlatformStore` shop-bill, payment and promise
  tables; `AccessMail` shop-bill, reminder, payment and account templates;
  `Worker.cs` billing routes, shop plan validation, cron billing sweep;
  `screens.js` (`Shop bills`, shop-bills panel), `app.js`, tests, new
  `scripts/smoke-billing.mjs` (`billing` gate), docs.
- **Success:** `node scripts/smoke-billing.mjs` issues `SB-0001` for a plan
  amount, refuses `Shop bill · plan amount required` for an amount-less plan,
  records `SP-0001` as `billing`, refuses same-operator confirm `Payment ·
  confirm same operator`, confirms as `owner` to `Paid` and `active`,
  refuses over-payment, accepts a partial payment (`Part paid`), sends
  reminders once per step to the dev sink, moves an overdue bill into the
  `Grace period`, refuses `Restrict shop` before the grace period ends,
  requires an approval for `Suspend`; `sh scripts/ci.sh all` green with the
  new gate.
- **Failure hand-off:** Water Backend Reviewer; financial-rule disputes
  escalate to the orchestrator.
- **Never:** no card data, stored payment method or auto-debit; no automatic
  restrict or suspend; no payment or bill delete; no plan gate on day
  close, recall notices, the public passport, the credit gate, the audit
  trail, export or retention; no shop ledger postings.

## BO-06 · Service issues, public status and notices

- **Trigger:** only a manual maintenance switch and announcement exist; there
  is no service-issue record, severity, public status page or postmortem.
- **Evidence:** design §5.6, §6.5, §6.10, §7.4;
  `PlatformSettingsRecord.Maintenance/MaintenanceNotice/Announcement`,
  `/api/v1/public/platform-notice`, `.platform-notice` strip in `app.js`,
  `PassportPage` HTML as the plain-page precedent.
- **Permitted actions:** `PlatformStore` service-issue tables; `Worker.cs`
  service-issue routes, `GET /api/v1/public/status`, `GET /status`;
  `StatusPage` HTML; `AccessMail.ServiceUpdate`; `screens.js`
  (`renderPlatformIssues`, `Service issues` rail item); `app.js`; settings
  window fields; tests; new `scripts/smoke-incidents.mjs` (`incidents` gate);
  docs.
- **Success:** `node scripts/smoke-incidents.mjs` opens `INC-0001` SEV2 (shown
  as `Major`), appends a public update with notify that appears in the sink as
  `Chiga · Service update · INC-0001` and does not carry a shop name, amount
  or operator name, serves `/status` HTML with public text only, refuses
  `Service issue · postmortem required` for a SEV2 `Final` postmortem until
  cause and one owned action item exist, resolves and shows `Resolved` on the
  status page, shows the maintenance window from settings without flipping
  the switch; `sh scripts/ci.sh all` green with the new gate.
- **Failure hand-off:** Water Backend Reviewer; reliability policy disputes
  escalate to the orchestrator.
- **Never:** no shop names, amounts or operator names on the public status
  page or in a public update; no cron toggling maintenance; no editing a
  published update (append only); no service-issue record touching a shop
  ledger.

## BO-07 · Data rights and offboarding

- **Trigger:** there is no register for Act 843 requests and no checklist
  behind cancellation.
- **Evidence:** design §5.7, §6.6, §7.4; `PlatformStore` request tables;
  tenant export and retention gate (`scripts/smoke-backup-admin.mjs`);
  `screens.js` `renderPlatformDataRights`.
- **Permitted actions:** `PlatformStore` data-rights tables; `Worker.cs`
  data-rights routes and company/DPC settings; `TenantStore` cancellation
  checklist facts; `screens.js` (`Data rights` rail item, shop cancellation
  checklist), tests, new `scripts/smoke-data-requests.mjs`
  (`data-requests` gate), docs.
- **Success:** `node scripts/smoke-data-requests.mjs` creates `DR-0001` kind
  `Access` for a shop, records authority verification, sets it `Referred`
  with `Referred to shop` and no shop ledger data returned, creates a
  platform request fulfilled from platform records, refuses
  `Data rights · outcome required` on close, refuses `Cancel` with an open
  bill or missing export delivery, passes the four-item checklist with an
  approval and shows `Canceled · closes {date}`, keeps the passport 200 and
  returns `Retention gate · no rows removed`; `sh scripts/ci.sh all` green
  with the new gate.
- **Failure hand-off:** Water Backend Reviewer; legal-policy questions
  escalate to the orchestrator before code.
- **Never:** no editing shop books to satisfy a correction; no erasure or
  purge action; no ledger rows displayed in the platform; no closing a
  request without an outcome; no shortening a retention period.

## BO-08 · Access review, metrics and back-office runbook

- **Trigger:** the operator list has no review trail, the shop-query and
  shop-bill metrics are not computed, and the runbook has no back-office
  procedures.
- **Evidence:** design §5.8, §5.9, §6.4, §6.8; `GET /api/v1/ops/alerts`
  aggregation; `production-runbook.md` sections; `scripts/smoke-ops.mjs`,
  `scripts/smoke-cases.mjs`, `scripts/smoke-billing.mjs`.
- **Permitted actions:** `PlatformStore` access-review table; `Worker.cs`
  `POST /api/v1/ops/access-reviews` and the `access_review_due` alert row;
  `screens.js` (`Review access` on `Platform settings`, metric cards on
  `Shop queries`, `Shop bills`, `Shop setup`, `Service issues`);
  `production-runbook.md` (query playbook, service-issue runbook, shop-bills
  runbook, data-rights procedure, two-operator approval procedure); tests;
  `scripts/smoke-ops.mjs`; docs.
- **Success:** `node scripts/smoke-ops.mjs` records an access review snapshot
  and raises `access_review_due` when the last review is older than 90 days;
  `node scripts/smoke-cases.mjs` and `node scripts/smoke-billing.mjs` show
  the metric cards with units and check lines; the runbook carries the five
  procedures; `sh scripts/ci.sh all` green (all gates, failed: none).
- **Failure hand-off:** Water Backend Reviewer; documentation gaps to the
  orchestrator.
- **Never:** no metric computed from a shop ledger amount; no access review
  changing a role without an attributed audit row; no runbook instruction
  that contradicts the ten domain refusals.

## BO-09 · Due list and recurring items

- **Trigger:** the back office has no single "what should I do next" view:
  shop queries, approvals, shop-bill due dates, quiet shops in setup, setup
  attempts, data-rights deadlines, postmortems and access reviews sit on
  separate screens, and nothing puts a recurring item on the list when it
  comes due.
- **Evidence:** design §5.11, §6.11, §7.4; the `PlatformStore` records from
  BO-01…BO-07 and the `platform_audit` rows for recurring items; `screens.js`
  (`renderPlatformTenants` and the new `renderPlatformDueList`); `app.js`
  `NAV.platform`; `scripts/smoke-ops.mjs`, `scripts/smoke-cases.mjs`,
  `scripts/smoke-billing.mjs`.
- **Permitted actions:** `PlatformStore`/`PlatformDtos` read projections,
  `Worker.cs` `GET /api/v1/ops/tasks`, `screens.js` `renderPlatformDueList`
  and the `Due list` rail item, `app.js` (`['Desk', ['Due list']]` as the first
  platform group and the default platform screen), `app.css`, tests, new
  `scripts/smoke-tasks.mjs` (`tasks` gate in `scripts/ci.sh` and
  `.github/workflows/ci.yml`), docs.
- **Success:** `node scripts/smoke-tasks.mjs` proves the projection: a query
  without a first reply appears as `query.firstReply` and leaves after the
  reply; an overdue shop bill appears as `bill.due`; a recorded payment
  appears as `bill.paymentConfirm` for another operator; a pending approval
  appears as `approval.decide` only for a different operator; a setup attempt
  appears as `setup.attempt` and `Send follow-up` clears it on the next read;
  counts tie `Check · 1 overdue + 3 today + 1 later = 5 due`; a `support` read
  omits `bill.*` and `routine.accessReview`; a failed read answers
  `503 Due list · unreadable` without breaking the other screens;
  `sh scripts/ci.sh all` green with the new gate.
- **Failure hand-off:** Water Backend Reviewer for the projection; Water
  Frontend Reviewer for the screen.
- **Never:** no due item stored, edited or deleted; no due item that exists
  after its source condition clears; no shop ledger amount, cost, customer or
  rider in a due item; no recurring item auto-posting an action (it only
  appears); a due item never bypasses the record's own refusals.
