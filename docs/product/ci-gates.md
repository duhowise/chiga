# CI gates

One entry point: `sh scripts/ci.sh`. Every gate is a **command with a pass
condition**, and the same script runs locally and in `.github/workflows/ci.yml`
— the workflow calls `scripts/ci.sh`, so it cannot drift into a second
definition. GitHub Actions runs `sh scripts/ci.sh all` on GitHub-hosted
`ubuntu-latest`, adding an 8 GB swap file for the NetWasm Release compile
(CHIGA-D-116; the self-hosted Mac runner of CHIGA-D-112 stays as a fallback).
The former `design` and `parity` gates — FigCraft designs, renders and parity
records checked by a local-only `figcraft-cli` binary — were removed with the
design pipeline in CHIGA-D-117.

On a push to `main` the workflow then uploads the Worker bundle those gates
built and exercised (`src/Chiga.Worker/build/worker`) as the `worker-bundle`
artifact (retained 3 days); `deploy.yml` downloads that artifact on its
`workflow_run` path instead of rebuilding the Worker (`CHIGA-D-115`).

The workflow caches the Worker Release build tree (`src/Chiga.Worker` and
`src/Chiga.Core` `obj/Release`, `bin/Release` and `build/worker`) under a key
hashed from the C# sources, project files, `wrangler.jsonc` and the .NET SDK
version (CHIGA-D-145). An exact hit — a push that changes none of those (docs,
scripts, tests, public assets) — is not left to MSBuild's timestamp check (a
freshened restore still re-entered nwc: run `51335618051` attempt 2,
CHIGA-D-147): the workflow checks the restored `shim.mjs`,
`sharpflare-manifest.json` and `Chiga.Worker.wasm`, marks
`build/worker/.from-cache`, and the gates step runs with
`CHIGA_WORKER_PREBUILT=true` — the build gate reuses the bundle and wrangler's
build command (`scripts/worker-build.sh`) exits without compiling. A C# change
misses the key and compiles in full; a prefix-only fallback restore is left
unmarked and also compiles. The key is `worker-release-v2-…` since
CHIGA-D-153: the compile paths finish with `scripts/wasm-postopt.sh`, so a
saved bundle is the post-optimized module (the v1 entries hold the 46.8 MB
one and are not reused). NuGet packages are cached by `actions/setup-dotnet`.

`copy` and `acceptance` stay in the script but are no longer part of `all`
(CHIGA-D-119): they answer "is the operator copy clean?" and "do the Ashaiman
Tuesday books balance?" — verification drills, not deployment gates. Run them
by name when touching operator copy or the fixture day; the day checks are also
the platform admin Verification screen
(`GET /api/v1/ops/tenants/:tenant/verification`).

The `ui` gate — `scripts/ui-contract.py` plus the jsdom `tests/ui` suite — is
also manual (CHIGA-D-146): it is the local dev process for the screens, not a
deployment gate. Run it by name: `npm ci --prefix tests/ui` once, then
`sh scripts/ci.sh ui` (`sh scripts/ci.sh local` runs it with `copy` and
`acceptance`). CI installs no npm dependencies for it.

Every gate script stops its `wrangler dev` stack as a process tree
(`scripts/wrangler-worker.mjs`, CHIGA-D-120) and the gates that print their
verdict on natural exit call `process.exit` explicitly, so a passing gate
cannot hang the step on the Linux runner.

Hosted timings from CI run `50953276158` on the 4 vCPU / 16 GB public-repo
runner (CHIGA-D-121): build gate 26m22s, format 23s, test 18s, the 33 runtime
gates 2m15s in total (3–4 s each), artifact upload 3 s — 30m18s end to end.
The build-once Deploy (`50957955014`) ran in 37s: download artifact, freshen,
render `--strip-build`, preflight, `wrangler deploy`, verify.

Later sample, run `51288935983` (commit `ecfcdc3`, 2026-12-23, 41m34s): the
build gate was 37m10s of the 40m36s gate step; format 36.8s, xUnit 24.6s, ui
1.7s, the 33 runtime gates about 2 min in total. nwc's own timings for a clean
Release compile (`NetWasmCompileTimings=true`): **analysis 1 274.7 s of
1 341.2 s** (95 %), layouts 4.5s, GC root maps 10.3s, emission 51.4s — the
whole-program analysis is the cost. `NetWasmCompiledUnits=true` at `Oz` was
tried and rejected the same day: nwc failed after 22m21s with `NW1011`
`OutOfMemoryException: Cannot allocate a buffer of size 2147483592` during
emission (the same 2 GiB ceiling as the Debug profile, CHIGA-D-096), and
method-level reuse would not shorten the analysis stage anyway (CHIGA-D-145).

```sh
sh scripts/ci.sh                 # the deployment gates CI runs: format, xUnit, build
sh scripts/ci.sh --keep-going    # run them all, report every failure
CHIGA_SKIP="access tenant" sh scripts/ci.sh all   # skip the named gates
sh scripts/ci.sh local           # the pre-push gates: ui, copy, acceptance, 33 smokes
sh scripts/ci.sh copy            # one gate by name (not in `all`)
sh scripts/ci.sh test            # one gate (build, test, format, copy,
                                 # acceptance, backup, tenant, access, configuration,
                                 # products, pricing, dispatch, production, costing, qa, batch, credit, stock, stock-count, loadout, dispatch-day, settlement, approvals, sale-documents, cashbook, receivables, payables, tax, close, reporting, payroll, extensions, consignment, rider, ui, passport, ops, telemetry, backup-admin, local)
```

A red run names the gate that failed and prints it in the summary, so nobody has
to read a wall of output to find the one line that matters.

## Which gates run where

CI runs the **deployment gates** — `sh scripts/ci.sh all`, three gates:
format, xUnit and the Worker Release build (the bundle Deploy ships).
Everything that exercises the built Worker runs **locally, before a push** —
`sh scripts/ci.sh local` (CHIGA-D-147, CHIGA-D-148):

| Suite | Where | Cost (run `51335618051`) | Why |
| --- | --- | --- | --- |
| build · `dotnet build Chiga.slnx -c Release` | CI | 2 179.7 s (36m 20s) | produces the bundle Deploy ships; the clean-room build is the artifact |
| format · `dotnet format --verify-no-changes` | CI | 40.1 s | drift guard, cheap |
| test · xUnit 207 (`tests/Chiga.Tests`) | CI | 24.8 s | bookkeeping rules in-process, no server, cheap |
| 33 runtime smokes (`scripts/smoke-*.mjs`) | local | 134.1 s (2m 14s, 3–8 s each) | end-to-end exercise of the built bundle on `workerd`: DO migrations, CSRF/RBAC, day close, backup/restore, passport, ops, telemetry; they need the Release bundle |
| ui · UI contract + jsdom 40 (`tests/ui`) | local | 2.2 s | screen rendering and the client ↔ worker contract (CHIGA-D-146) |
| copy · `scripts/copy-audit.py` | local | ~1 s | operator-copy lint (CHIGA-D-119) |
| acceptance · `run-acceptance.mjs` | local | ~20 s | Ashaiman fixture day, 35 checks (also the admin Verification screen) |

The split: CI is what fails a deploy before it happens and what compiles the
artifact; the local list is everything that needs the built Worker to run.
Moving the smokes local (CHIGA-D-148) leaves CI with format + xUnit + build:
on a cache hit the gates step is under a minute (the measured hit run
`51365969037` did format 28 s, xUnit 19 s, build 0 s cached, plus the 33
smokes 108 s = 2m 35s), so push-to-live drops from ~4m 40s to ~2 min. The cost
is that CI ships a bundle it compiled but did not execute — the pre-push run
of `sh scripts/ci.sh local` is that check, and `deploy.yml` verifies the
deployment after `wrangler deploy`. A cold push is unchanged (~44 min): the
NetWasm Release compile dominates. Other levers on it: the Release build cache
(CHIGA-D-145 / CHIGA-D-147 — a push whose C# is unchanged restores the bundle
and the build gate prints `cached`), `NetWasmOptimizerConverge=false`
(~3–4 min, module +0.04 %) and a larger paid runner (nwc's analysis uses
~4.8 cores). The bundle size lever is `scripts/wasm-postopt.sh` (CHIGA-D-153):
one more `wasm-opt -all -Oz --low-memory-unused` pass after a compile takes the
emitted wasm from 46.8 MB to 24.3 MB raw (−48 %; gzip −6 %, Brotli-11 −2 %)
for ~3m40s of compile time, on cold builds only.

The local suite runs **one gate at a time**, gated by the tracked pre-push hook
(CHIGA-D-149): `.githooks/pre-push` (installed once per clone with
`sh scripts/install-git-hooks.sh`) runs `sh scripts/ci.sh local` on every
`git push` and aborts the push unless all 36 gates pass; `git push --no-verify`
or `CHIGA_PREPUSH_SKIP=1` bypasses it once. Running the gates concurrently was
built and measured and then dropped: with up to 8 `wrangler dev` instances in
flight, workerd kept reporting freshly probed ports as already in use (11 of
36 gates failed in one run; even two concurrent copies of one smoke lost one)
and single gates stalled for minutes while wrangler restarted its runtime. The
`fail-fast` fixes and the random-port probe that came out of that work are
kept (`scripts/smoke-*.mjs`, `scripts/worker-build.sh`).

## The gates

| Gate | Command | Pass condition |
| --- | --- | --- |
| build | `dotnet build Chiga.slnx -c Release` then `sh scripts/wasm-postopt.sh` | 0 warnings, 0 errors (the worker's Debug profile exceeds the NetWasm 2 GiB buffer — CHIGA-D-096); the post-optimizer step replaces the emitted 46.8 MB wasm with the 24.3 MB module (CHIGA-D-153) |
| format | `dotnet format Chiga.slnx --verify-no-changes --no-restore` | no diff (after build/restore) |
| test | `dotnet test tests/Chiga.Tests/Chiga.Tests.csproj` | 207 tests, 0 failed |
| copy (manual — not in `all`) | `python3 scripts/copy-audit.py` | 1358 state words, 187 refusal literals, 0 findings |
| acceptance (manual — not in `all`) | `node scripts/run-acceptance.mjs` | fresh `workerd` temp tenant: fixture loads, 35 checked · 0 failed · 0 not evaluable, live unreadable/untied refusals leave the day intact |
| backup | `node scripts/smoke-backup.mjs` | fresh `workerd`: fixture day loaded, R2 backup schema 29, metadata + fixture readable after restore, schema 29/0 · 97 tables, second tenant isolated |
| tenant | `node scripts/smoke-tenant-do.mjs` | health, migrations, isolation, R2 backup/restore, queue delivery, WebSocket echo, cron trigger |
| access | `node scripts/smoke-access.mjs` | bootstrap once, credential refusal, cookie flags, 401/403 matrix, CSRF, prehash sign-in, legacy PBKDF2 upgrade and retired-salt migration, sign-out, revocation, email verification through the dev mail sink, forgot password and reset (old password refused, sessions revoked, code single-use, the fourth forgot request in the hour refused `429 Reset · too many codes` for a real and an unknown login alike), branded HTML verify/reset templates (code, heading, no link or script) with the plain-text fallback |
| configuration | `node scripts/smoke-configuration.mjs` | fresh `workerd`: public onboarding validation/duplicate refusals, sign-up email confirmation (invalid address, code required/wrong, missing or invalid owner email, branded `Chiga · Verify email` code mail in the dev sink, owner email recorded verified after onboarding; every smoke shop sign-up uses `scripts/smoke-signup.mjs`), owner grants, effective-dated shop settings, blank retention register with import block, statutory floor and shortening refusals |
| products | `node scripts/smoke-products.mjs` | fresh `workerd`: product-line grammar/create/change and refusals, product CRUD with volume/SKU/shelf-life/tax-code refusals, 25 form controls across `96`–`98`, line state/tax-rate resolution |
| pricing | `node scripts/smoke-pricing.mjs` | fresh `workerd`: price-list tiers/effective dating/overlap, tax-rate ordered parts/sum check/overlap/close, credit-terms append-only history/correction reason/in-force read |
| dispatch | `node scripts/smoke-dispatch.mjs` | fresh `workerd`: customer/vehicle/rider masters and refusals, rider account link/uniqueness/retire/reactivate, versioned routes with ordered stops, version-window/overlap and list totals |
| production | `node scripts/smoke-production.mjs` | fresh `workerd`: film norm settings/read, supervisor run create/refusals, material issue totals/refusals, film g/bag and norm flags, six-state append-only transitions with submit lock and list totals |
| costing | `node scripts/smoke-costing.mjs` | fresh `workerd`: effective rate cards and overlap/field refusals, reject vocabulary/relabel/snapshot, typed cost lines and idempotent cost-from-issues, 273,840/283,620 totals and 560/580 CPGB, submit lock refusing cost append |
| qa | `node scripts/smoke-qa.mjs` | fresh `workerd`: QA-only role gates, QC spec gates/culture tests/duplicate refusal, QA reasons, release gate/culture/expiry stamp and snapshot, hold/release/reject chain and status refusals |
| batch | `node scripts/smoke-batch.mjs` | fresh `workerd`: batch snapshot at release, allocation lineage/custody partition, QA recall raise and value identity, notice register/outcomes/customer-wide cover/refusals, second batch at its own CPGB |
| credit | `node scripts/smoke-recall-credit.mjs` | fresh `workerd`: recall recovery close (pending/unaccounted refusals), credit note/refund documents, money partition and loss at cost, uncredited-recall day-close blocker before and after credit, role/CSRF gates and repeat credit refusal |
| stock | `node scripts/smoke-stock.mjs` | fresh `workerd`: supplier register, goods received at lot cost, material issue inherits lot cost and refuses shortage, store-leg-only material day (`32`/`31`/`1`) with no machine legs, supplier bill linked to delivery with lot evidence `received 32 / issued 31 / on hand 1`, delivery/bill/lot checks hold, stock position raw lane and row parity, role/CSRF/refusal gates |
| stock-count | `node scripts/smoke-stock-count.mjs` | fresh `workerd`: opening count `SC-0001` and goods receipt, two released batches and fixture position `4,243.40` (`503 bags · 18.5 kg`), tie count `SC-0002` checks holding with zero movements, variance `SC-0003` requires a reason and posts append-only adjustment, `ST-0001` transfer pairs depot/quarantine custody (`473 → 443` / `0 → 30`, total `473`), shortage refusal and append-only triggers |
| loadout | `node scripts/smoke-loadout.mjs` | fresh `workerd`: route-version snapshot, FEFO `B-0412-A` 300 bags, credit gate 20 credit / 13 blocked with `CR-0001` pending, `Check 144.00 + 156.00 = 300.00 · 25 bags`, over-limit refusal, snapshot preserved after route v2, ready confirm, offline pending request `CR-0002` |
| dispatch-day | `node scripts/smoke-dispatch-day.mjs` | fresh `workerd`: two loaded trips, FEFO split, 19 of 21 stops, 520 loaded / 475 delivered / 45 returned, `Check · 19 served + 2 skipped = 21 stops`, `Check · 475 delivered + 45 returned = 520 loaded`, `B-0412-A` delivery list 459 bags to 19 customers with both checks, recall purpose `Recall · RC-0001` |
| settlement | `node scripts/smoke-settlement.mjs` | fresh `workerd`: stop outcomes, cash/MoMo/credit/unsold, `T-1201-A` zero-variance posted document (300 / 270 / 30, 3,600.00 accounted), `T-1201-B` signed −85.00 cash short with reason and note, identity `2,555.00 + 85.00 short = 2,640.00`, locked repeat 409, daily projection cash 388000 / MoMo 149500 / variance −8500 |
| approvals | `node scripts/smoke-approvals.mjs` | fresh `workerd`: pending credit requests `CR-0001`/`CR-0002`, approval `AD-0001` projects blocked bags to cash and makes the load-out `ready`/confirmable, decline `AD-0002` with `cash_at_stop` and unchanged limit, self-approval refused on `CR-0003`, variance resolution `AD-0003` as `charged` without netting (`variance approved` in settlement and daily), final queue pending 1 / decided 3 / held 1 with both checks, append-only decisions |
| sale-documents | `node scripts/smoke-sale-documents.mjs` | fresh `workerd`: two sales post four documents (`SR-1201-A01`, `INV-0891`, `SR-1201-A02`, `INV-0892`), 2 receipts + 2 invoices = 4 documents with 53 bags / 636.00, receipt batch cost and invoice limit checks, repeat sale-document POST returns first document, CN-0001 2 bags / 24.00 with 144 − 24 = 120 left open and zero cash moved, PAY-0001 120.00 MoMo allocates oldest invoice and moves debtors from 2 / 216.00 to 1 / 96.00, invoice/credit-note links and live delivery-list document numbers |
| cashbook | `node scripts/smoke-cashbook.mjs` | fresh `workerd`: fixture cash book 3 accounts / 4 movements / 5,375.00 and float above target 1,295.00, `MTN-02` account open and duplicate refusal, `TR-0001` paired transfer with opposite legs and unchanged total, `RC-0004`/`RC-0005` zero-difference locks, `RC-0006` −12.00 difference lock and owner acceptance, period overlap 409 and locked-period movement/transfer 409, `MV-0002` Cash box +50.00 Adjustment → 3,930.00 |
| receivables | `node scripts/smoke-receivables.mjs` | fresh `workerd`: fixture invoices `INV-0891`/`INV-0892`, debtors register 240.00 / 2 customers with aging buckets, owner tie and filters; statement frame 68 (invoice 144.00, 1–30 aging, payment instruction, prepared-by/footer); 200.00 MoMo payment applying 144.00 + 56.00 unapplied credit not netted, `PAY-0001` cash-book movement; `CN-0001` 12.00 + owner `WO-0001` 10.00 write-off leaving 74.00; locked-period payment 409; role/CSRF/refusal gates; schema 29/0 · 97 tables |
| payables | `node scripts/smoke-payables.mjs` | fresh `workerd`: fixture suppliers and nine bills (6,906.60 / 9 bills / 51.00 past due), payables = 2100 tie, payout `PV-0007` clearing FB-8841 (payables 4,602.60, cash 1,576.00, one movement, double-post 409, over 422, locked 409), schedule `US-0001`, accrual `UA-0001` (64.00), reversal `UD-2611-01` (+4.00), December open / November missing / accrued / arrived views, payout `PV-0008`, role/CSRF/refusal gates, append-only triggers; schema 29/0 · 97 tables |
| tax | `node scripts/smoke-tax.mjs` | fresh `workerd`: configured exempt and standard tax rates, fixture receipts/invoices, frame 39 return (`5,700.00`, exempt base `0.00`, ordered parts, input/position and three checks), frame 41 register (`19` receipts / `455` bags, `2` invoices / `20` bags, `21` docs / `475` bags / `5,700.00`, three checks), filing `TF-0001`, duplicate `409 Tax return · already filed`, role/CSRF/malformed gates and append-only filing lock; schema 29/0 · 97 tables |
| close | `node scripts/smoke-close.mjs` | fresh `workerd`: strict day auth vs legacy fixture read, accountant role/CSRF gates, accepted difference from locked cash book, frame 04 identities/blockers, close/reopen attempts, proof, signature prepare/approve separation, 31-day period close/return filing, period snapshot/reopen/revision, frame 67 audit proof/projections/role gates, backup/restore audit trail and blocked `T-1201-A` close refusal; schema 29/0 · 97 tables |
| reporting | `node scripts/smoke-reporting.mjs` | fresh `workerd`: owner view positions 424340/537500/24000 and net 295180, role gates, ledger accounts 9 with `1200` rows/controls/empty note, trial balance 9 accounts `12,606.60` both sides with `v3` seven-rule map/checks, statements `9,858.40` balance and `5,375.00` cash flow, HTML/CSV/PDF report documents with `%PDF-1.4`/disposition/totals parity, signature readback and closed-period status; schema 29/0 · 97 tables |
| payroll | `node scripts/smoke-payroll.mjs` | fresh `workerd`: staff register, daily/monthly terms, advances, payroll run posting gross/net/deductions/employer cost and `409 Payroll · already posted`; schema 29/0 · 97 tables |
| extensions | `node scripts/smoke-extensions.mjs` | fresh `workerd`: returnables deposit/return/forfeit, recurring occurrences, fixed-asset depreciation, loan repayment; pricing floor refusal and supervisor override; PAYE/corporate filings; management reports and P&L/BS/CF documents; statement import provenance, dedupe, match, accept/reject and refusals; replenishment dashboard, purchase order create/send/receive, goods received and refusals; login lockout and platform tenant edit/suspend/resume; the platform tenant list/detail read the `ops:tenant:` registry record (`404 Tenant · not found` for an unknown shop, name/plan/suspended refreshed after edit/suspend/resume), and `POST /api/v1/ops/tenants/:SHOP/refresh` needs CSRF, returns the admin row and refuses an unknown tenant (`CHIGA-D-151`); `edit`, `suspend` and `resume` write the registry record and reach the shop through the queued `tenant.admin.sync` sync (the shop answers `403 Tenant · suspended` and later `200` after polling, the registry shows the change at once), and `POST /api/v1/ops/tenants/refresh-all` needs CSRF and returns `total 1 · refreshed 1 · failed 0 · remaining 0` (`CHIGA-D-152`) |
| consignment | `node scripts/smoke-consignment.mjs` | fresh `workerd`: released batch sent on consignment (custody 20 · depot 469 · receivables 0), settlement 6 → invoice `CON-0001-S1` 72.00 and debtors 72.00, return 4 → outstanding 10 and custody 10, aging 10 bags 120.00, over-return `422 Consignment · quantity exceeds custody`, list/read refusals |
| rider | `node scripts/smoke-rider.mjs` | fresh `workerd`: rider account link and permissions, linked rider's today trip (`12 stops`, Tema stop 7 limit `200.00` / available `56.00`), cash/MoMo/skip captures, offline 12-bag credit pending `CR-0001` (`144.00`, over limit `88.00`, not served), duplicate replay and stop lock, auth/CSRF/malformed/validation refusals; sync queue with unsupported `clientVersion` pause writing nothing, sync recording two events and replaying `duplicate:2`, a second-device conflict kept as one `stop_outcome_conflict` suggestion, device list (`Dispatch.Riders.Write` / `Dispatch.LoadOut.Read` bridge), supervisor revoke + rider wipe ack (`Wiped`, re-register `422`, revoke again `409`), owner no-wipe revoke and final 3-device totals; schema 29/0 · 97 tables |
| ui (manual — not in `all`) | `python3 scripts/ui-contract.py && node scripts/run-ui-tests.mjs` | contract audit: shell 3 bypass prefixes in run_worker_first · 6 headers mirrored in public/_headers; 297 worker routes vs 135 static + 53 templated client paths (5 dynamic call sites) all matched; 72 rail items and 53 `SCREENS` entries resolve both ways (3 rider phone tabs drawn by the shell) · 19 phone tab screens across 5 roles (at most 4 + `More`); 31 `hasGrant` permissions exist in `AccessCatalog`; 141 posted body keys are `*Request` properties; jsdom (no browser, no server): 42 tests render the real `screens.js` for opening balances, statement imports, replenishment, finance, tax filings, payroll, consignments, returnables, pricing guardrails, management reports, the platform Shops screen (register with the six state chips and filters, detail, lifecycle forms grace → restrict → suspend with an approval → resume, approvals panel and decide, edit shop, refusal banner) and the platform Verification screen (run the day checks, PASS/FAIL rows, empty day, refusal banner, Live books source), the platform Health fleet panel and the platform Errors screen (counts by shop, route and status) and the platform Mail screen (delivery status, save sender and write-only key, clear, test email, the last send outcome and the provider reply) and the platform Settings screen (named operators add/disable with a browser-stretched prehash, onboarding mode/invite/plans, monitoring certificate, maintenance and announcement, sign out all sessions) and the shell service worker guard (skipWaiting, network-first fetch, bypass list covering `/api`, `/health` and `/passport`, activation without awaiting access-window navigation) and the phone card data labels (every table cell carries its column label) and the business-date stepper (next crosses the year boundary) and the Setup wizard (four steps in one progress block, step form, Continue/Back, Access, invite code when required, the closed card, the sign-up email code with `Send code` and the posted `ownerEmail`/`emailCode`) and the sign-in card (wordmark, shop lines, New shop button) and the forgot-password flow (send code, reset code, new password) and the Roles email card (send code, verify code, mail not set up) — stats, tables, empty states, exact POST/PUT bodies, per-grant card gating and the refusal banner |
| passport | `node scripts/smoke-passport.mjs` | fresh `workerd`: released batch passport JSON with the 15 allow-listed fields, KV `miss` then `hit`, no cost/money/cash/credit/bags/`GH¢` token; public HTML page with no script; unknown batch `404 Passport · not found`; QA recall `RC-0001` invalidates KV (`miss`) and the next JSON/HTML read is `Recalled` with `Do not sell · return to the shop`; schema 29/0 · 97 tables |
| ops | `node scripts/smoke-ops.mjs` | fresh `workerd` with `--test-scheduled` and TLS vars: onboarding registers the tenant in `OPS` KV; seeded due bill (+3 days), far bill (+45 days), recall with one pending stop and revoked handset with wipe; `GET /__scheduled?cron=0+6+*+*+*` writes the R2 cron heartbeat and fans one queue message; tenant sweep raises exactly three open alerts (`Bill due` / `Recall follow-up` / `Revocation expiry`), far bill absent; platform health healthy with `Worker:Healthy|Cron:Current|Health check:Passing|SSL certificate:Valid`; platform alerts five rows (`3 open + 2 clear = 5 alerts`) and no `GH¢`/minor/amount/customer token; replay keeps three rows and `raisedAt`; payables register, batch trace and device list unchanged after the sweeps; payout + recall notice + wipe ack clear all three (`0 open + 3 clear = 3 alerts`, platform `0 open + 5 clear = 5 alerts`); platform verification reads revisit `401 Platform · signed out` (anonymous) and `404 Tenant · not found` (unknown tenant) and report `no fixture day loaded for this tenant` and check the live day (`13 checked · 0 failed · 1 not evaluable`); a refused payout (422) and a client error beacon are counted on `GET /api/v1/ops/errors` with the matching `x-request-id`; platform mail settings (`GET/PUT/DELETE /api/v1/ops/mail`, write-only key, sender/key/recipient refusals, the last send outcome in the settings read, test email through the dev sink with its branded HTML template); platform settings defaults, validation refusals and CSRF gate; named operator create/list/rename/disable/reset, prehash-only sign-in (plain password refused), session revocation on disable and reset, and `sign-out-all`; onboarding policy invite gate, default plan applied to a new shop and closed refusal; maintenance refusing shop writes and onboarding while reads and platform ops stay open, with the public notice; monitoring certificate override falling back to the env TLS vars; schema 29/0 · 97 tables; CHIGA-D-156: operator roles capability matrix (billing reads the directory and is refused settings, backup, operators and audit), two-operator approval (self approval refused; approved reference consumed once; suspend without a reference `Approval · required`), the shop state walk `active → grace → restricted → suspended → active`, `403 Shop · restricted` and `403 Shop · suspended` on writes with reads, export, the status strip and the public passport open, the shop `audit_trail` `Platform admin · Shop state` rows, cancel → reactivate and the platform audit ledger (`operator.create`, `tenant.suspend`) |
| telemetry | `node scripts/smoke-telemetry.mjs` | fresh `workerd`: onboarding, supervisor/QA/rider accounts, one planned run `R-0411` on `M-01`; telemetry auth (`401` anonymous, `403` rider, `200` owner/supervisor/QA) and empty check; queue role/CSRF/malformed gates; WebSocket `/telemetry/connect` (`401` anonymous, `403` rider, `101` supervisor) accepts `EV-0042` 495 bags, rejects its duplicate with `Telemetry · duplicate`, accepts `EV-0043` 30.5 kg with `filmGramsPerBag: 61.62`, refuses an unknown channel with `Telemetry · channel invalid`; queue `POST /telemetry/events` accepts two pulse events and a queued duplicate (`202`), the DO sweep records `4 accepted + 2 duplicate = 6 events`; tenant read returns film g/bag 61.62, norm 60.00, deviation 2.70%, `Flagged`, pulses 12,450/8,920, checks holding; platform `GET /api/v1/ops/telemetry` returns 6 rows in channel order and one derivation with no `GH¢`/minor/amount/customer token; one more accepted pulse event (`EV-0120`, 12,600) refreshes the R2 snapshot `ops/telemetry/<tenant>.json` and the platform read shows `5 accepted + 2 duplicate = 7 rows` with pulses 25,050 without calling the tenant DO (`CHIGA-D-151`); schema 29/0 · 97 tables |

| backup-admin | `node scripts/smoke-backup-admin.mjs` | fresh `workerd`: blank retention refuses purge and import (`409 Retention · not configured`), six 72-month classes allow the purge gate (`Retention gate · no rows removed`), export format 2 carries 97 tables and a 64-hex checksum, audit export JSON `AUD-0001` and CSV attachment with checksum/rows headers and `422 Audit export · format invalid`, platform `GET /api/v1/ops/backup` verified row and both identity checks, tampered/wrong-tenant/blank imports refused, fresh-object import preserves both identities and reports schema 29/0 · 97 tables · SQLite 1164 KB |
## Acceptance gate — the 35 checks

`scripts/assert-day.py --acceptance` reads the figures back from the tenant
Durable Object and compares them to `docs/product/fixtures/ashaiman-tuesday.json`
→ `expected`. The 35 checks are:

- **11 day-close identities** — bags check balanced/difference/terms, money
  check balanced/difference/signed variance, in stock/in cash/in debt, debtors
  list ties to in debt, closing depot bags;
- **6 dispatch checks** — served + skipped = stops, trips > 0, vehicles > 0,
  loaded ≥ delivered, and one stop reconciliation per trip;
- **2 run-cost checks** — each of R-0411 and R-0412 has a positive cost per good
  bag with a non-zero denominator, plus the zero-cost guard across all runs;
- **16 fixture acceptance checks** — produced/bags difference, value loaded/value
  difference, three money positions, debtors total, closing depot bags and the
  seven dispatch totals against `expected`.

Empty sets are reported as `not evaluable` (`n/a`), never a silent pass. In
acceptance mode the script exits non-zero unless there are exactly **35 checked,
0 failed and 0 not evaluable**.

The first three groups — day-close identities, dispatch reconciliation and
run-cost checks — are also ported to `Chiga.Core.DayVerification` and run on
demand inside the tenant Durable Object for the platform admin Verification
screen (`GET /api/v1/ops/tenants/:tenant/verification` → `GET
/internal/verification`; CHIGA-D-119): 20 checks on the Ashaiman Tuesday
fixture, reported as `PASS` / `FAIL` / `n/a` rows. The 16 fixture-exact
expectation checks stay in `scripts/assert-day.py --acceptance`. `scripts/run-acceptance.mjs` starts a fresh
tenant with a temporary persistence directory, loads the fixture through
`POST /api/v1/tenants/:tenant/fixture/load`, then runs the gate. It also posts
an unreadable fixture (`400 Fixture · unreadable`) and an untied fixture
(`422 Fixture · does not tie`) and proves the stored day is unchanged.

## Backup smoke scope

`scripts/smoke-backup.mjs` loads the fixture day, backs the tenant up to R2
(snapshot schema version 28), mutates tenant metadata, restores, and proves the
metadata and the acceptance day are readable again while a second tenant has no
fixture day (`404 Fixture · not loaded`). Snapshot format 1 still carries only
`tenant_meta` + `audit_events`; fixture, access and configuration tables are not
rewound or deleted by restore. Including domain tables in the snapshot is the
W6-04 data-safety slice.

## Configuration smoke scope

`scripts/smoke-configuration.mjs` starts a fresh `workerd` and proves the W1-01
contract end to end: malformed onboarding `400 Setup · unreadable`; validation
refusals for trading name, shop code, bag price, wallet pair, currency and units
per bag; a valid `201` onboarding seeding the owner, settings, sachet product,
opening price and cash/MoMo accounts; duplicate `409 Setup · shop code exists`;
owner sign-in with the 53-grant bundle; `401 Session · signed out` and CSRF
`403 Access · not permitted`; settings list/lookup/`as_of`/future row/same-date
correction/blank value and state-word refusals; the blank retention register
(six classes, `importBlocked: true`, `retention_unconfigured`), `0`/36-month/
unknown-class/invalid-date refusals, blank row acceptance, all six classes at 72
months clearing the block, and 96 → 84 shortening refused without a note and
appended with one. It prints `CONFIGURATION SMOKE PASS`.

## Products smoke scope

`scripts/smoke-products.mjs` starts a fresh `workerd`, onboards a shop and signs
in its owner. It proves the product-line list and seed sachet grammar (`bag`,
30 × 500 ml = 15 L, `bags/hour`, `in use`), creates `bottled` (24 × 500 ml =
12 L, `bottles/hour`) and `dispenser19l` (1 × 19 L, `fills/hour`, returnable),
checks all grammar/duplicate/in-use refusals, then creates a bottled product,
updates the sachet product's name/shelf life/tax-rate code, checks duplicate
SKU, volume mismatch and shelf-life refusals, and proves the line register
resolves `in use` and the tax rate through its products. It prints `PRODUCTS
SMOKE PASS`.

## Pricing smoke scope

`scripts/smoke-pricing.mjs` starts a fresh `workerd`, onboards a shop and signs
in its owner. It proves `Configuration.PriceLists`, `TaxRates` and `CreditTerms`
read/write grants, 401/403/CSRF gates, the onboarding opening price, a future
price closing the open window and appending a scheduled row, tier/scope
separation, the closed-window overlap refusal, tax-rate ordered parts (4 parts,
sum `37.5%`), overlap refusal, window close and replacement, and append-only
credit terms with forward-dated change, same-date correction reason, history
order and `as_of` in-force read. It prints `PRICING SMOKE PASS` (schema 29/0 · 97
tables; 1156 KB after the pricing rows on a freshly onboarded shop).

## Dispatch smoke scope

`scripts/smoke-dispatch.mjs` starts a fresh `workerd`, onboards a shop and
signs in its owner. It proves the five dispatch grants, anonymous
`401 Session · signed out`, missing-CSRF `403 Access · not permitted`, two
access users for rider accounts, customer create/list/get and refusals,
vehicle create/list/get and refusals, rider hire/correct/link/account-taken/
account-not-found/retire-with-reason/reactivate and refusals, and route
create/append-version with ordered stops, window/overlap/duplicate-stop/
missing-customer refusals, route list totals and customer `routeName`. It
prints `DISPATCH SMOKE PASS` (schema 29/0 · 97 tables; 1156 KB on a freshly
onboarded shop after customers, vehicles, riders and routes).

## Production smoke scope

`scripts/smoke-production.mjs` starts a fresh `workerd`, onboards a shop and
signs in the owner. It proves anonymous `401 Session · signed out`, the owner's
read-only `Production.Runs.Read`, film-norm `404 Run · film norm not
configured` before settings and `200` after the two effective-dated settings,
supervisor creation/sign-in and CSRF refusal, run create and duplicate/batch/
reject/product refusals, material issue MI-1201-2 totals (`224,700` minor, WIP
0, 61.386 g/bag, 2.3% flagged), duplicate/identity refusals, R-0411 film
61.616 g/bag and 2.7%, transition jump refusal, the six-state path to
`qa_hold`, submit-twice and issue-after-submit refusals, and list totals (2
runs, 1,000 produced, 22 rejected, 978 good, 445,800 cost). It prints
`PRODUCTION SMOKE PASS` (schema 29/0 · 97 tables; 1156 KB on a freshly onboarded
shop after runs, issues and norm settings).

## Costing smoke scope

`scripts/smoke-costing.mjs` starts a fresh `workerd`, onboards a shop and signs
in the owner. It proves anonymous 401 gates; owner rate-card list/create,
CSRF/malformed/overlap/field refusals, `as_of` windows and a next-day ECG rate
change; reject reasons' four lazy defaults, owner write refusal, supervisor
CSRF/malformed/unknown-code refusals, relabel and run-label snapshot; supervisor
run creation with mandatory reason-coded rejects (`Run · reject reason
required`, `Run · rejects disagree`); material issues; `cost-lines/from-issues`
idempotence; typed rate-card and allocation lines; R-0411/R-0412 totals
`273,840`/`283,620` and CPGB `560`/`580`; next-day ECG 150; and the submitted
run refusing cost append and from-issues (`422 Run · submitted`). It prints
`COSTING SMOKE PASS` (schema 29/0 · 97 tables; 1156 KB on a freshly onboarded
shop after rate cards, runs, issues, cost lines and rejects).

## QA smoke scope

`scripts/smoke-qa.mjs` starts fresh `workerd`, onboards a shop and signs in the
owner, supervisor and QA users. It proves anonymous 401 gates; owner/supervisor
cannot write QC specs or release/hold and QA cannot post production runs; QC
spec malformed/refusals, gates/culture/duplicate rules, list/get and five
`qa-reasons` labels; release CSRF/malformed/spec mismatch/future sample/failed
gate/missing culture refusals; a valid 13-check release snapshots gates and
culture due times, stamps expiry from release date + 90 days and sets the run
released; correction preserves the signed decision snapshot; hold/release-from-
held/hold/reject chain, reason/status refusals and status filters. It prints
`QA SMOKE PASS` (schema 29/0 · 97 tables; 1164 KB on a freshly onboarded shop
after the spec, run, costs and QA decisions).

## Batch smoke scope

`scripts/smoke-batch.mjs` starts fresh `workerd`, onboards a shop, creates
supervisor and QA users and four customers (one without a phone). It proves
anonymous 401 gates; owner/QA cannot allocate and owner/supervisor cannot raise
recall or post notices; supervisor CSRF/kind/customer/duplicate-stop/budget
refusals; QA release creates the batch snapshot; the trace partition
(`459 delivered + 30 unsold + 0 on vehicle + 0 undispatched + 0 wasted = 489`,
depot 30) and exact frame checks; recall role/CSRF/malformed/missing-reason
refusals; `RC-0001` snapshots 459/30/0/0 at CPGB 560, values rows `2,570.40`,
`168.00`, `2,738.40` and both exact checks; duplicate recall and allocation-
after-recall refusals; the notice register `not yet`/`no phone`/`record the
visit`, told cover for both stops of one customer, unreachable check term,
returned 60 and written-off 50 recovery and bag/note refusals; a second batch
`B-0412-B` at CPGB 580 raises `RC-0002` with 16 delivered / 473 depot and
`Check · 489 bags × 5.80 = 2,836.20`. It prints `BATCH SMOKE PASS` (schema
29/0 · 97 tables; 1156 KB on a freshly onboarded shop after two batches,
recalls and notices).

## Recall credit smoke scope

`scripts/smoke-recall-credit.mjs` starts fresh `workerd`, onboards a shop and
creates supervisor, QA and accountant users with a 20% inclusive VAT rate and
invoice (200 bags) and cash (259 bags) stops on the frame batch. It proves
anonymous 401 and close/credit role/CSRF gates (QA close, accountant credit,
owner/supervisor 403); close pending, unaccounted-bags and repeat refusals;
credit before close, already-credited and repeat refusals; notice told cover
and recovery 401 returned + 58 written off; closed response custody actions
`notified`/`quarantined`; day close unblocked while open, blocked with
`recall_credit_missing` after closure and unblocked after credit; credit rows
`CN-RC-0001-01` / `RF-RC-0001-02` with 112,000 + 145,040 gross, 18,667 + 24,173
tax, 145,040 refunded and 257,040 loss at cost; and all three frame 77 checks
hold. It prints `RECALL CREDIT SMOKE PASS` (schema 29/0 · 97 tables; 1164 KB on
a freshly onboarded shop with the fixture day, two stops, notices and
credits).

## Stock smoke scope

`scripts/smoke-stock.mjs` starts fresh `workerd`, onboards a shop, signs in the
owner and creates supervisor and accountant users. It proves anonymous 401 and
role/CSRF/malformed refusals; supplier `PLASTIC / Plastic Ltd / Film` creation,
duplicate 409 and supervisor/owner write refusals; supervisor goods received
`GR-0001` 32.0 kg at 72.00 = 2,304.00 with pending bill check and duplicate/
unknown-supplier/missing-CSRF/malformed refusals; supervisor production run
`R-0412` and issue `MI-1201-2` 31.0 kg that inherits lot cost 7,200 (223,200),
issue check `Check · issued = consumed + returned + wip`, and a further 2.0 kg
issue refused `422 Material issue · insufficient stock`; store-only material
day `32` received / `31` issued / `1` on hand, two movements, no machine legs
and `Check · 0.0 + 32.0 − 31.0 = 1.0 kg`; accountant bill `FB-8841` linked to
`GR-0001` with net/total 2,304.00, duplicate/unknown-supplier/due-before-issue/
role/CSRF/malformed refusals, per-lot evidence received 32 / issued 31 / on
hand 1 / balances / coveredByBill and `Check · issued + on hand = received`;
linked delivery check holds; owner stock position raw lane 72.00 and one row
1.0 kg at 7,200 minor; health schema `29/0 · 97 tables · SQLite 1156 KB`.

## Stock count and transfer smoke scope

`scripts/smoke-stock-count.mjs` starts fresh `workerd`, onboards a shop, signs
in the owner and creates supervisor, QA and accountant users. It proves
anonymous and role/CSRF/malformed gates on both count and transfer routes;
opening count `SC-0001` (48.0 kg film at 72.00, 60.0 kg salt at 0), goods
received 32.0 kg, runs `R-0411`/`R-0412` and released batches `B-0412-A` /
`B-0412-B`; the fixture stock position (`4,243.40`, five lines, 2 batches, 2
lots, `503 bags · 18.5 kg`); tie count `SC-0002` with both checks holding and
zero movements; variance count `SC-0003` refused `422 Stock count · reason
required` and accepted with a note (counted `4,207.40`, difference `(36.00)`,
`18.0 kg` film), append-only count triggers; transfer `ST-0001` moving
`B-0412-B` 30 bags depot → quarantine (`473 → 443` depot, `0 → 30` quarantine,
total `473 → 473`) with paired movement legs and custody lanes
`473`/`0`/`30`; finished count and shortage/location refusals; transfer
append-only triggers. Health schema `29/0 · 97 tables · SQLite 1156 KB`.

## Load-out smoke scope

`scripts/smoke-loadout.mjs` starts fresh `workerd`, onboards a shop and creates
the twelve frame customers, vehicle, rider, route version 1, supervisor and QA
users, a 489-bag released `B-0412-A` and an effective 12.00 price. It proves
anonymous 401 and role/CSRF/malformed gates; `T-1201-A` assigns 300 bags FEFO
from `B-0412-A`, reserves Maame 12 credit bags (144.00) with 13 blocked
(156.00, over limit 100.00, 56.00 available), Golden 8 credit bags (96.00,
54.00 available), creates pending `CR-0001`, returns the approved value check
`Check 144.00 + 156.00 = 300.00 · 25 bags`, refuses confirm `422 Load-out ·
approval pending`, and lists the load-out. It refuses over-limit planned credit
without writing a load-out, adds route version 2 and proves `T-1201-A` keeps
version 1, Musah Ibrahim / GT-4521-24 and 12 stops; creates and confirms
`T-1201-B` on version 2 (repeat 409); and creates an offline `T-OFFLINE` stop
whose 4-bag credit fits (48.00) while a 1-bag extra request is blocked (4.00
over limit) with source `offline` and `CR-0002`. Health schema `29/0 · 97
tables · SQLite 1156 KB`.

### Dispatch day smoke scope

`scripts/smoke-dispatch-day.mjs` starts fresh `workerd`, onboards a shop,
creates twelve Ashaiman and nine Afienya customers, two vehicles, two riders and
two routes, supervisor and QA users, releases `B-0412-A` (489 good bags) and
`B-0412-B` (31), and confirms `T-1201-A` (300 bags, 20 credit bags = 240.00) and
`T-1201-B` (220 bags, FEFO split 189 `B-0412-A` + 31 `B-0412-B`). It proves
anonymous and QA `Dispatch.Summary.Read` gates, `422 Dispatch · date invalid`,
`404 Batch · not found`, then posts nineteen delivered stop allocations for
`B-0412-A` (270 + 189 = 459 bags), sixteen `B-0412-B` delivered bags on
`T-1201-B` and the two unsold returns (30 and 15). The live daily view returns
2 trips, 2 vehicles, 21 planned, 19 served, 2 skipped, 520 loaded, 475
delivered, 45 returned, 624000 loaded value and 24000 credit with all three
checks holding; the `B-0412-A` delivery list returns 19 rows, 19 customers, 2
trips, 2 vehicles, 459 bags and 19 documents, both checks, the first/last rows
and purpose `Distribution record`; a QA recall changes the purpose to `Recall ·
`RC-0001` without changing rows or totals. Health schema `29/0 · 97 tables ·
SQLite 1156 KB`. It prints `DISPATCH DAY SMOKE PASS`.

## Settlement smoke scope

`scripts/smoke-settlement.mjs` starts fresh `workerd`, onboards a shop and
prepares the two frame trips: twelve Ashaiman customers and nine Afienya
customers, two vehicles, two riders, two routes, released batches
`B-0412-A` (489 good bags) and `B-0412-B` (31), load-outs `T-1201-A` (300 bags,
20 credit bags = 240.00) and `T-1201-B` (220 bags, FEFO 189 + 31), confirmed
loaded, and the exact frame batch allocations (B-0412-A 270 + 30 returned on A,
189 on B; B-0412-B 16 delivered + 5 + 10 returned). It proves anonymous, QA read,
owner-post, missing-CSRF, malformed, unknown-trip and unposted refusals; posts
`T-1201-A` as a zero-variance locked document (loaded 300, sold 270, returned
30, credit bags 20, cash 198000, MoMo 102000, credit 24000, unsold 36000,
accounted 360000, variance 0; all three checks); refuses `T-1201-B` without a
variance reason; posts `T-1201-B` with signed `−85.00` (`cash_short`, note; 220 /
205 / 15, cash 190000, MoMo 47500, unsold 18000, accounted 255500, loaded
264000; identity `2,555.00 + 85.00 short = 2,640.00`), asserts the batch split
`A 19 · B 16` on stop 8 and the locked repeat `409 Settlement · already posted`;
and proves the daily view projects cash 388000, MoMo 149500, credit 24000 and
variance −8500. Health schema `29/0 · 97 tables · SQLite 1164 KB`. It prints
`SETTLEMENT SMOKE PASS`.

## Approvals smoke scope

`scripts/smoke-approvals.mjs` starts fresh `workerd`, onboards a shop and sets
up the two Ashaiman credit requests `CR-0001`/`CR-0002`. It proves anonymous,
role and CSRF gates, malformed `400 Approval · unreadable`, the queue fields and
both checks, owner approval `AD-0001` making the blocked load-out `ready` and
confirmable with the 13 bags projected to cash (144.00 credit + 156.00 cash =
300.00 · 25 bags), decline reason/outcome refusals, repeat `409 Approval ·
already decided`, self-approval refused on `CR-0003` via a custom
`credit-approver` role, decline `AD-0002` with `cash_at_stop` projection and
unchanged limit, decision-document checks, a non-zero `T-1201-A` settlement
resolved as `charged` by `AD-0003` without netting (signed variance and
accounted unchanged, status `variance approved` in settlement and daily),
append-only triggers, and the final queue pending 1 / decided 3 / held 1 with
both checks. Health schema `29/0 · 97 tables · SQLite 1156 KB`. It prints
`APPROVALS SMOKE PASS`.

## Sale documents smoke scope

`scripts/smoke-sale-documents.mjs` starts fresh `workerd`, onboards a shop with
the two frame customers and the frame sachet product, releases `B-0412-A` at
cost per good bag 560 and posts a two-stop settlement (Maame 25 served / 12
credit bags; Golden 30 planned / 28 delivered / 2 returned / 8 credit bags). It
proves anonymous and role gates, the four live documents `SR-1201-A01`,
`INV-0891`, `SR-1201-A02`, `INV-0892` (2 receipts + 2 invoices, 53 bags,
636.00), the receipt frame (20 × 12.00 = 240.00, batch `B-0412-A` 20 bags, cost
112.00, gross margin 128.00), the invoice frame (12 × 12.00 = 144.00, limit
200 − 144 = 56), the repeat sale-document POST returning the first document
without adding a row, owner/CSRF/malformed/not-a-sale refusals, `CN-0001` (2
bags, 24.00, invoice left open 120.00, payment due 120.00, cash moved 0, other
debtors 1 / 96.00), accountant-only credit note, owner-bridge payment,
supervisor refusal, `PAY-0001` (MoMo, `MM-4502`, 120.00, applied 120.00,
debtors 2 / 216.00 → 1 / 96.00), invoice and credit-note links, live delivery
list document numbers and append-only refusals. Health schema `29/0 · 97 tables
· SQLite 1156 KB`. It prints `SALE DOCUMENTS SMOKE PASS`.

## Cash book smoke scope

`scripts/smoke-cashbook.mjs` starts fresh `workerd`, onboards a shop and loads
the canonical Ashaiman Tuesday fixture, then creates accountant and supervisor
users. It proves anonymous `401 Session · signed out`, supervisor cash-book read
`403 Access · not permitted`, owner write `403` while owner read/accept hold,
accountant CSRF and malformed `400 Money account · unreadable` gates; fixture
cash book 3 accounts (`Cash box`, `MoMo · MTN 0244000001`, `Bank · GCB 0041`),
4 movements (`RC-0301`, `RC-0303`, `MM-4471`, `MM-4488`), totals `5,375.00`, float
target `200.00`, closing `1,495.00`, above target `1,295.00`, `1 of 3 accounts
counted`; `POST /money/accounts` opening `MTN-02` (`Momo`, `0244000001`, float
`200.00`, `GHS`), banner `On submit · MTN-02 · Momo · 0244000001`, and duplicate
`409 Money account · already open`; `POST /money/transfers` `TR-0001` from momo
to bank for `1,295.00` with two legs (out/in), before/after `1,495.00 → 200.00`
and `0.00 → 1,295.00`, total unchanged `5,375.00`, `cashMovedMinor: 0`, the
three frame check labels, readback and 2 Dec cash book rows; open reconciliation
views (`Open · not counted`, `Reconcile wallet · MTN 0244000001`), bank
`RC-0004` statement/device `1,295.00` zero-difference lock, momo `RC-0005` zero
difference lock and transfer reconciled-by link; overlapping period `409
Reconciliation · period overlaps`, locked-period movement and transfer `409
Cash book · period locked`; `MTN-02` movement `MV-0001` `1,495.00`, open view,
`RC-0006` counted `1,483.00` difference `−12.00`, note required, lock, accountant
accept `403 Access · not permitted`, owner accept `200`, repeat accept `409
Reconciliation · already accepted`; and `MV-0002` Cash box `+50.00`
`Adjustment` → `3,930.00` on 3 Dec. Health schema `29/0 · 97 tables ·
SQLite 1164 KB`. It prints `CASH BOOK SMOKE PASS`.

## Receivables smoke scope

`scripts/smoke-receivables.mjs` starts fresh `workerd`, onboards a shop with
trading name `Adom Nsuo Pure Water` and loads the canonical Ashaiman Tuesday
fixture (which seeds `INV-0891`/`INV-0892`, the three money accounts, four
movements and locked day reconciliations), then creates accountant and
supervisor users and the two customers plus route `ASH-01 Ashaiman`. It proves
anonymous `401 Session · signed out`; owner debtors read and write-off
permission; supervisor debtors read `403 Access · not permitted`; accountant
debtors/statement read and write-off refusal `403`; invalid filter `422
Debtors · filter invalid`; unknown customer statement `404 Customer · not
found`; debtors register on 1 Dec (`All 2`/`Overdue 0`/`Over limit 0`, total
`GH¢ 240.00 owed by 2 customers`, credits `Customer credits · 0.00 · never
netted into the debt`, Maame 144.00 current / limit 200.00 / available 56.00 /
route `ASH-01` / due 8 Dec, Golden 96.00 / limit 150.00 / available 54.00, both
checks holding); 13 Dec overdue filter moving both to 1–30 (`240.00` current
`0.00`) and search `Maame` returning one row; statement frame 68 before payment
(`1 Dec – 13 Dec 2026`, `As of 13 Dec 2026 · page 1 of 1`, opening 0 / invoiced
144.00 / paid 0 / credited 0 / credit 0 / closing 144.00, `INV-0891` due 8 Dec,
aging 1–30 144.00, `MTN MoMo · merchant 0244000001`, `Quote the invoice
number`, `Comfort Boateng · 13 Dec 2026`, footer `Chiga · Adom Nsuo Pure
Water`, all checks holding); accountant payment `PAY-0001` 200.00 MoMo
`MM-4502` applying 144.00 to `INV-0891` with 56.00 unapplied, cash effect
200.00, debtors 2 / 240.00 → 1 / 96.00; after payment the debtors register
shows C-001 balance 0 / credit 56.00 and total owed 96.00 with credits 56.00
`never netted into the debt`, and the paid statement shows paid 144.00 / credit
balance 56.00 / closing 0.00; the 3 Dec cash book shows momo opening 1,495.00 +
in 200.00 = closing 1,695.00, total 5,575.00 and movement `PAY-0001` kind
`receivable_payment` with balance 1,495.00 → 1,695.00 and checks; `CN-0001`
(1 bag, 12.00) on `INV-0892`; owner-only write-offs (malformed 400, no-CSRF
403, accountant 403, over-write-off 422); owner `WO-0001` 10.00 write-off with
outstanding 84.00 → 74.00, debtors 84.00 → 74.00, zero cash moved, submit line
`On submit · WO-0001 · INV-0892 · 10.00 · damaged bags agreed`; write-off
readback/list, invoice outstanding 74.00 with write-off link and check `Check ·
96.00 − 12.00 − 0.00 − 10.00 = 74.00`, final debtors `GH¢ 74.00 owed by 1
customer` with 56.00 credits; Golden statement credited 12.00 / written off
10.00 / closing 74.00 / aging 1–30 74.00; locked-period payment `409 Cash book
· period locked` leaves `PAY-0002` absent. It prints `RECEIVABLES SMOKE PASS`
(schema 29/0 · 97 tables · SQLite 1164 KB).

## Payables smoke scope

`scripts/smoke-payables.mjs` starts fresh `workerd`, onboards a shop, loads
the canonical Ashaiman Tuesday fixture (seeding suppliers, the nine frame
supplier bills, accounts and invoices), then creates accountant, supervisor
and QA users and a `GWCL` supplier. It proves anonymous/role/CSRF gates (QA
payables and utilities read 403, supervisor read via `Stock.GoodsReceived.Read`,
supervisor payout write 403); malformed/no-CSRF/unknown-bill refusals; the 1
Dec register and choice list (`9 bills`, 6,906.60, 51.00 past due, `Nine bills`,
first row `Periodic fee · November levy`/`FB-8906`/`1–30`/51.00, nine rows);
payout `PV-0007` clearing `FB-8841` 2,304.00 with payables 6,906.60 → 4,602.60,
cash 3,880.00 → 1,576.00, `PV-0007 · PolyPack Ghana` cash movement, bill
`paid`, register 8 / 4,602.60, repeat `409 Payout · already paid`, over-amount
`422 Payout · exceeds bill`, locked period `409 Cash book · period locked`;
schedule `US-0001` and submit line `On submit · GWCL 04-1182 · water · 10 Jan
2027`; December open view `480.00 · 1 bill · 1 expected` with lane basis
`electricity 420.00 · pumping 60.00`, two Received rows and one Expected row;
October water `FB-8821` 64.00 and accrual `UA-0001` (duplicate 409, source bill
FB-8821, 16 m³, 64.00); November power `FB-8891` 446.00 with missing view
`446.00 · 1 bill · 1 missing`, lane basis `bills 446.00 · water missing`, status
`close blocked`; November accrued `510.00 · 1 bill · 1 accrued` with lane
`FB-8891 · 730 kWh · received`; November water `FB-8921` 68.00 reversing accrual
to `UD-2611-01` +4.00 (duplicate bill 409) and arrived view `514.00 · 2 bills
· 1 reversed`, water lane `FB-8921 · 17 m³ · issued 10 Jan 2027`, difference
lane `bill above accrual · UD-2611-01`; payout `PV-0008` clearing FB-8891 so
power rows read `Paid`; health `29/0 · 97 tables · SQLite 1164 KB`. It prints
`PAYABLES SMOKE PASS`.

## Tax smoke scope

`scripts/smoke-tax.mjs` starts fresh `workerd`, onboards a shop with product
`SACHET-500-30`, signs in the owner and creates an accountant, configures an
exempt sachet rate with three zero parts and a future standard `bottled` rate
(15/2.5/2.5), updates the product tax rate and loads the canonical fixture,
which now seeds its 19 sale receipts and 2 credit invoices. It proves anonymous
`401 Session · signed out`, owner/role `403 Access · not permitted`, invalid
period `422 Tax return · period invalid`; frame 39 return (`Exempt supplies ·
one configured line`, `Open · not filed`, line `Sachet · 500 ml` /
`SACHET-EXEMPT` / `exempt`, `5,700.00` value, `0.00` taxable base, zero parts,
input check `Check 0.00 − 0.00 = 0.00`, regime parts `VAT/NHIL/GETFund`
15/2.5/2.5 with sum `20.0 %` and rate in force `0.0 % · exempt`, position
`0.00`, three holding checks); frame 41 register (`Sale receipts · cash`
`SR-1201-*` 19 count / 455 bags / `5,460.00`, `Credit invoices` `INV-0891 ·
INV-0892` 2 count / 20 bags / `240.00`, `2 types` / 21 documents / 475 bags /
`5,700.00`, three holding checks); missing-CSRF, owner filing, malformed
`400 Tax return · unreadable` and missing-period `422 Tax return · period
required` refusals; filing `TF-0001` (`Filed · locked`), duplicate `409 Tax
return · already filed`, list/get readback and filed return/register views;
health `29/0 · 97 tables · SQLite 1164 KB`. It prints `TAX SMOKE PASS`.

## Close smoke scope

`scripts/smoke-close.mjs` starts fresh `workerd`, onboards `Adom Nsuo Pure
Water`, creates an accountant and loads the canonical fixture. It proves the
strict `/close/day/:date` anonymous `401` while the legacy fixture route stays
`200`, accountant read, invalid date `422`, CSRF/accountant close `403`; opens
`MTN-02`, posts 60,000 and locks reconciliation `RC-0006` counted 59,900 against
ledger 60,000 accepted by Auntie Akos; reads frame 04 (`balanced`, bags
1000/1000/0, money 624000/624000/0, positions 424340/537500/24000, debtors tie
`240.00 = 240.00`, no blockers, 2 trips / 2 vehicles / 19 served / 475
delivered, 1 of 1 cash boxes at 18:45, accepted row `MTN MoMo 2` −100 with
`Auntie Akos`, documents `Runs 2 · trips 2 · receipts 19 · invoices 2`); closes
the day (`Closed · locked`, attempt 1), duplicate `409 Day close · already
closed`, proof `Bags · attempt 1` / `0 · Balanced` and `Money · attempt 1` /
`0.00 · Balanced`, mapping `v2`; prepares signature as accountant, refuses
same-actor approval `403`, approves as owner (`SIG-0002`); reopen reason
refusal `422`, reopen `Cash count corrected` and re-close attempt 2 keeping
history; closes all 31 December days, files `TF-0001`, reads period close 31/31
days, 2/2 trips, 1/1 return, blockers clear and `ready`; owner closes period
(mapping `v2`, debit = credit, difference 0, revision 1), duplicate 409, reopen
reason `422`, reopen `Late supplier bill correction`, re-close revision 2;
audit accountant read with proof documents, day-close, `INV-0891`, settlement
`T-1201-B` and period-reopen rows; backup schema 27 + probe reopen + restore
removes probe and restores count; `adom-blocked` tenant with `T-1201-A`
unsettled reads `blocked`, `tripsSettled: 1`/`2`, blocker naming `T-1201-A` and
refuses close `409 Day close · blocked`; health 29/0 · 97 tables · SQLite 1356
KB. It prints `CLOSE SMOKE PASS`.

## Reporting smoke scope

`scripts/smoke-reporting.mjs` starts fresh `workerd`, onboards `Adom Nsuo Pure
Water`, creates accountant and supervisor users and loads the canonical
fixture. It proves anonymous `401 Session · signed out` on overview, reports and
ledger; owner view (`Bags and money check out`, checked `HH:mm` ready-to-close,
positions `424340`/`537500`/`24000`, production `1000`/`22`/`978`, net
`295180`, all blockers clear); owner ledger/trial-balance refusals `403` and
accountant overview `403`; supervisor reports/trial-balance `403`; catalogue
`6 report documents` / `Reports · 1 December 2026` / six document kinds
(customer statement, day-close pack, trial balance, profit and loss, balance
sheet, cash flow) and invalid date `422`; ledger accounts `9`, account `1200` rows `INV-0891` /
`INV-0892`, `All 2`, closing `240.00`, controls `Sum of open items` `240.00`
and `7 days`, empty `2200` note and unknown `9999` `404`; trial balance `9`
accounts, debits = credits `1260660`, difference `0`, `Balanced`, mapping `v3`
with seven rules, revenue/payables checks and invalid month `422`; statements
sales `570000`, COGS `266320`, gross `303680`, variance `−8500`, net `295180`,
cost note, assets = liabilities + equity `985840`, cash closing `537500`, all
checks balanced. It exports the day-close pack (JSON/CSV/HTML/PDF, content
types, attachment disposition, `%PDF-1.4`, `6,155.00`, `6,240.00`, `Variance ·
85.00 short`), trial balance (CSV/HTML/PDF, `12,606.60`, `6,906.60`,
`trial-balance-2026-12-31.pdf`) and customer statement `C-001` (CSV/PDF,
`INV-0891`) plus the same statement by display name (`Maame Serwaa Provisions`
→ `C-001`), refuses `422 Report · format invalid` and `404 Report · document
not found`, closes the day, prepares as accountant and approves as owner, then
reads the signed pack (`Closed`, Auntie Akos / Comfort Boateng / Auntie Akos),
statements `closed period`, and health 29/0 · 97 tables · SQLite 1172 KB. It
prints `REPORTING SMOKE PASS`.

## Rider smoke scope

`scripts/smoke-rider.mjs` starts fresh `workerd`, onboards `Adom Nsuo Pure
Water`, creates supervisor, QA and rider accounts, and links `R-001` to
`musah@chiga.local`. It proves anonymous `401 Session · signed out` on today
and stop capture; owner today `403 Access · not permitted`; unlinked rider
`422 Rider · not linked`; rider permissions `Rider.Today.Read`,
`Rider.Stops.Write` and no load-out read; no-CSRF stop `403`, malformed body
`400 Stop · unreadable`; validation refusals for event id, kind, mode, bags,
skip reason, note length and unknown stops; today returns `ASH-01 · T-1201-A`,
Musah Ibrahim / GT-4521-24, 12 stops, `0 of 12 stops recorded`, the three skip
reasons and Tema stop 7 limit `200.00` / available `56.00`; credit capture
`evt-credit-1` on stop 7 for 12 bags returns `credit_approval_pending`,
`CR-0001`, `GH¢144.00`, `Stop stays open · not counted as served`, pauses at
0 recorded / 1 pending / credit `0.00`; the same event replays `duplicate: true`
with the same request, a second event on the stop is `409 Stop · already
recorded`; cash stop 6 (`10 bags`, `GH¢120.00`), MoMo stop 3 (`2 bags`,
`GH¢24.00`) and skip stop 4 (`Shop closed`) then read 2 recorded / 1 skipped /
1 pending / `2 of 12 stops recorded`, cash `120.00`, MoMo `24.00`, credit
`0.00`. W5-02 adds sync refusals (anonymous `401`, no-CSRF `403`, owner `403`,
malformed `400 Sync · unreadable`), a stale `clientVersion: '0.9.0'` pausing
with `queueKept:true`, `message: Update · required`, `supportedVersions:
1.3.0, 1.4.0`, no results, no device row and stop 2 still `to_record`; a
`1.4.0` sync registering `dev-01`, recording stop 2 cash `8 bags · GH¢96.00`
and stop 5 skip (`Owner absent`) to read 3 recorded / 2 skipped / 1 pending /
`3 of 12 stops recorded` with cash `216.00`; the device list as supervisor
(1 active `R-001 Musah Ibrahim`, label `Musah handset`, `web`, `1.4.0`) and
`403` for rider and QA; duplicate replay `duplicate:2`, `accepted:0`; a second
device `dev-02` on stop 2 returning `conflicts:1`, `stop_outcome_conflict`,
`Stop 2 · two devices`, `Earlier receipt wins · late one kept as a suggestion`,
winner `dev-01` with `8 bags · GH¢96.00 cash · stop 2`, replay `conflicts:1` /
`duplicate:1`; supervisor revoke with `{wipe:true}` →
`Revoked · wipe on next connection`, revoked sync `wipe:true` /
`deviceState:'revoked'` / `Device · revoked` / stop 9 refused `device_revoked`
and uncaptured; wipe ack `wiped`/`Wiped` (idempotent, `409 Device · not
revoked` on an active device, `422 Device · revoked` re-register, `409
Device · already wiped` re-revoke); owner no-wipe revoke → `Revoked`,
`wipeRequested:false`, its sync refused with `wipe:false`; device register
`dev-03` and the final list 3 devices / 1 active / 1 revoked / 1 wiped; health
`29/0 · 97 tables · SQLite 1156 KB`. It prints `RIDER SMOKE PASS`.

## Public passport smoke scope

`scripts/smoke-passport.mjs` starts fresh `workerd`, onboards
`Adom Nsuo Pure Water`, creates supervisor and QA accounts, releases `R-0411`
/ `B-0412-A` and proves the public passport with no session: unknown batch
`404 Passport · not found` on JSON and HTML; the released JSON returns `200`
with `x-passport-cache: miss`, `status: released`, the 15 allow-listed fields
only (no cost/money/cash/credit/receivable/bags/`customerCode`/`riderCode`/
`releasedBy`/`GH¢`), and a second read `hit` with the identical body; the HTML
page `GET /passport/adom-passport/B-0412-A` returns `200 text/html` with
`Batch passport`, `Public · no sign-in`, `Released` and the rule note, no
`<script>` and no ledger token; QA raises `RC-0001` (`Coliform after release`),
the next public JSON read is `miss` with `status: recalled`, `recallNo:
RC-0001`, `recallReason: Coliform after release`, `actionLabel: Do not sell ·
return to the shop`, the next read is `hit` with the recalled body, and the
HTML page shows the recalled details. Health reads `29/0 · 97 tables · SQLite
1156 KB`. It prints `PASSPORT SMOKE PASS`.

## Ops reminders smoke scope

`scripts/smoke-ops.mjs` starts fresh `workerd` with `--test-scheduled` and the
`WATCHDOG_TLS_HOST` / `WATCHDOG_TLS_EXPIRES_ON` vars, onboards
`Adom Nsuo Pure Water` and seeds exactly three reminders: a supplier bill due in
three days (plus a second bill due in 45 days that must stay out of the
30-day window), a released batch with one delivered stop and an open recall,
and a rider handset revoked with a wipe pending. It proves `GET
/api/v1/tenants/:tenant/ops/alerts` auth (`401` anonymous, `403` rider, `200`
for owner, accountant, supervisor and QA) and the empty read
(`Check · 0 open + 0 clear = 0 alerts`); the cron trigger
`GET /__scheduled?cron=0+6+*+*+*` fans the queue sweep; the tenant read then
returns exactly three open alerts with the frame's labels and basis
(`Due d MMM yyyy`, `1 stop pending`, `Wipe pending · d MMM yyyy`; far bill
absent); `GET /api/v1/ops/health` reports `healthy` with four checks (`Worker`
`Healthy`, `Cron` `Current`, `Health check` `Passing`, `SSL certificate`
`Valid`) and one healthy tenant; `GET /api/v1/ops/alerts` returns five rows in
`bill_due | recall_follow_up | revocation_expiry | health_check | ssl_expiry`
order with `Check · 3 open + 2 clear = 5 alerts`, the frame's note and no
`GH¢`/minor/amount/customer token; the payables register, batch trace and
device list are unchanged by the sweep; a second cron keeps three rows and
each row's `raisedAt`; paying the bill, recording the recall notice and
acknowledging the wipe then clears all three (`Check · 0 open + 3 clear = 3
alerts`; platform `Check · 0 open + 5 clear = 5 alerts`); the platform
verification drill on the live day reads `13 checked · 0 failed · 1 not
evaluable` (`source: live`), a refused payout (422) and a client error beacon
are counted on `GET /api/v1/ops/errors` with the matching `x-request-id`, and
tenant health reads `29/0 · 97 tables · SQLite 1156 KB`. It prints `OPS SMOKE
PASS`.

## Factory-floor telemetry smoke scope

`scripts/smoke-telemetry.mjs` starts fresh `workerd`, onboards `Adom Nsuo Pure
Water`, sets the film norm (`60.0`) and tolerance (`2.0`) and creates run
`R-0411` / `B-0412-A` on `M-01`. It proves tenant telemetry auth (`401`
anonymous, `403` rider, `200` owner/supervisor/QA), the empty read
(`Check · 0 accepted + 0 duplicate = 0 events`), queue role/CSRF/malformed
gates (`403` owner, `403` no CSRF, `400 Telemetry · unreadable`), and the
WebSocket upgrade on `/telemetry/connect` (`401` anonymous, `403` rider, `101`
supervisor via the session cookie). Over one socket it sends `EV-0042`
(sealing count 495 bags — accepted, no g/bag yet), the same event again
(`accepted:false`, `duplicate:true`, `Telemetry · duplicate`), `EV-0043` (film
30.5 kg — accepted, `filmGramsPerBag: 61.62`) and an unknown channel
(`state:"refused"`, `Telemetry · channel invalid`). It then posts two pulse
events and a duplicate pulse stream through `POST /telemetry/events` (`202`),
polls the tenant read until `4 accepted + 2 duplicate = 6 events`, and checks
the `R-0411` summary: bags 495, film 30.5 kg, g/bag 61.62, norm 60.0,
tolerance 2.0, deviation 2.70%, `Flagged`, water 12,450 pulses, ECG 8,920
pulses, accepted events 4, and both checks holding (`Check · 4 accepted + 2
duplicate = 6 events`, `Check · 30.5 kg × 1000 ÷ 495 bags = 61.62 g/bag`). The
run filter, missing-run zeros, and platform `GET /api/v1/ops/telemetry` (six
rows in `sealing_count → film_kg → water_pulse → ecg_pulse` order, duplicate
last, one derivation, no `GH¢`/minor/amount/customer token, note `Append-only
events · duplicate stream rejected`) are proved; health reads `29/0 · 97
tables · SQLite 1156 KB`. It prints `TELEMETRY SMOKE PASS`.

## Backup admin smoke scope

`scripts/smoke-backup-admin.mjs` runs the W6-04 backup loop across two
sequential fresh `workerd` instances so the restore is proved into an empty
object:

1. Instance A onboards the shop, loads the fixture day and opens owner and
   accountant sessions. With the retention register blank, `POST
   /retention/purge` answers `409 Retention · not configured` while `GET
   /backup/export` still returns format 2, 97 tables and a 64-hex checksum.
   The owner records six 72-month retention classes (one physical box per
   class, no fixture edit), after which the purge gate returns `state: ready`,
   six cutoff dates and `Retention gate · no rows removed` and touches no
   rows.
2. The owner exports the tenant (`TenantExportPackage` format 2, schema 29),
   and the accountant exports the audit trail as JSON (`AUD-0001`, row count
   equal to `rows.length`, checksum) and CSV (attachment `AUD-0001.csv`,
   `x-audit-checksum`/`x-audit-rows` matching) while the owner gets `403` on
   the export and `?format=xml` gets `422 Audit export · format invalid`.
   Platform `GET /api/v1/ops/backup` reports `tenantCount: 1`, `backupCount:
   1`, `verifiedCount: 1`, `auditExportCount: 1`, `retentionSetCount: 1`,
   `blockedCount: 0` and the verified row (`format 2 · 97 tables`, `AUD-0001 ·
   N rows`, `6 of 6 set`, `Purge Allowed`, both identity checks holding).
3. Instance B is started fresh with the same persisted OPS registry and has no
   fixture day (`404 Fixture · not loaded`). The blank-retention package is
   refused `409 Retention · not configured`, a tampered checksum `422 Backup ·
   checksum mismatch`, and a package aimed at another tenant `409 Backup ·
   tenant mismatch`. The untouched export then imports into the empty
   same-tenant DO (`201`, `tables: 95`, `verified: true`, both identity checks
   hold); a repeat import is refused `409 Backup · target not empty`.
   `GET /close/day-close/2026-12-01` returns 1,000
   produced bags with both identities balanced, money left 624,000, positions
   424,340 / 537,500 / 24,000 and shop name `Ashaiman Pure Water`;
   `/health` reads `29/0 · 97 tables` and restore ok; platform
   `GET /api/v1/ops/backup` reports the restored tenant `Verified` with
   `6 of 6 set` and both checks holding. It prints `BACKUP ADMIN SMOKE PASS`.

## Extensions smoke scope

`scripts/smoke-extensions.mjs` runs one fresh `workerd` tenant through the
modules that were xUnit-only before R-54, with a real role for each write:
owner (setup, guardrail, statement imports, platform tenant admin), accountant
(`Cash.CashBook.Write`, `Reporting.TaxReturn.*`, `Reporting.TrialBalance.Read`,
`Reporting.Statements.Read`), supervisor (`Stock.GoodsReceived.Write`,
`Dispatch.LoadOut.Write`).

1. Returnables: bottle deposit `DEP-0001` 500.00, return of 6 of 10 with 2
   missing forfeiting 100.00; the summary keeps one other container with the
   customer and 100.00 deposit held.
2. Finance: recurring rent `REC-0001` 200.00 posted once and refused 409;
   fixed asset 1,200.00 depreciated 100.00 with 409 on repeat; loan 1,000.00
   at 12% over 2 months, installment 1 paid and repeat 409.
3. Pricing guardrails: floor 10.00 / ceiling 15.00; a supervisor override at
   9.00 is accepted as `pending`.
4. Tax breadth: PAYE return read for 2026-12; corporate return at 25% filed
   once and duplicate 409.
5. Management reports: cost trend, route margin, open variances and the three
   `/reports/documents/*` documents (profit and loss, balance sheet, cash
   flow); accountant trial balance difference 0 and statements net −210.00
   with balanced balance sheet and cash flow.
6. Statement imports: `STMT-0001` imports two lines, dedupes on re-import,
   matches line 1 to `DEP-0001`, accepts the unmatched line as `SI-0002`,
   refuses a repeat accept 409; batch `STMT-0003` (shared sequence with the
   posted `SI-` movement) rejects line 1 with a reason, refuses accepting a
   rejected line 409, unknown batch 404.
7. Replenishment: supplier `SUP-FILM`, film cover 50 kg / 7 days; owner
   setting 403 and missing CSRF 403; dashboard low at 0 kg on 10 Dec; `PO-0001`
   draft, duplicate 409, sent, `GR-NOPE` 422, goods received `GR-0002` 100 kg
   film, receive → received; dashboard covered at 100 kg; order list/read and
   404.
8. Security: five bad sign-ins then `429 Credentials · locked`; platform
   operator edits the tenant `{ name, plan }`, suspends (shop request
   `403 Tenant · suspended`) and resumes.

It prints `EXTENSIONS SMOKE PASS`.

## Consignment smoke scope

`scripts/smoke-consignment.mjs` starts fresh `workerd`, onboards a shop,
creates a supervisor and a QA user, releases batch `B-0412-A` (489 good bags)
through run `R-0411` and the QA release gate, then:

1. Owner send is refused `403 Access · not permitted`; the empty list is 0.
2. Supervisor sends `CON-0001` 20 bags at 12.00, due in 9 days → batch 489,
   custody 20 / depot 469, debtors 0.
3. Settle 6 on 6 Dec → `CON-0001-S1` 72.00, outstanding 14, debtors 72.00 for
   `C-CONS`.
4. Return 4 on 8 Dec → outstanding 10, status `part-settled`, batch 483,
   custody 10 / depot 473.
5. Aging as of 20 Dec → 10 bags, 120.00, bucket `1-30`.
6. Returning 11 is refused `422 Consignment · quantity exceeds custody`;
   list/read totals hold; `CON-NOPE` answers `404 Consignment · not found`.

It prints `CONSIGNMENT SMOKE PASS`.

## UI gate scope

The `ui` gate replaces the removed browser suite (CHIGA-D-105). Since
CHIGA-D-146 it is a local dev gate, run by name (`sh scripts/ci.sh ui`) and
not part of `sh scripts/ci.sh all`. It has two parts.
`python3 scripts/ui-contract.py` is the static client ↔ worker audit:
every `api(ctx, …)` path in `public/screens.js` must resolve to a route in
`Worker.cs` (templated paths through a wildcard match against a concrete route
sample), every rail item in `ROLES` must have a `SCREENS` renderer and vice
versa (the three rider phone tabs are drawn by the shell), every
`hasGrant(ctx, '…')` permission must exist in `AccessCatalog`, and every
request-body key posted by a screen must be a property of some `*Request` DTO
in `Chiga.Core`. The same audit checks the static shell boundary
(`scripts/shell_policy.py`): `assets.not_found_handling` is
`"single-page-application"`, `assets.run_worker_first` is the `ShellPolicy`
bypass pattern list only (never `true`, which invokes the Worker for every
static asset request and makes the shell billable), `public/_headers` carries
the same CSP, security headers, cache policy (exact icon rules) and content
types as `ShellPolicy`, and `public/_redirects` keeps `/index.html` a direct
200 (CHIGA-D-157/159).
`node scripts/run-ui-tests.mjs` runs `tests/ui/*.test.mjs`
with the built-in `node:test` runner: `tests/ui/harness.mjs` loads the real
`screens.js` into jsdom with a stubbed `fetch` and checks the rendered DOM
(stats, tables, empty states), the exact POST path and body each form sends,
per-grant card gating and the refusal banner. What is no longer checked by any
gate: service-worker offline boot, install/update prompts, manifest
installability, real-browser keyboard focus and `:focus-visible`,
`prefers-reduced-motion` computed styles, CSS pixel contrast and the rider
handset vault — recorded in CHIGA-D-105. Static shell headers and routing are
checked again by the `shell` line in `ui-contract.py` and `smoke-access.mjs`
(CHIGA-D-157).

# Runtime prerequisites

- .NET SDK 10.0.405; Node 22; Python 3.11.
- `wrangler` 4.176.0 via `npx --yes`; the smoke harnesses start `workerd` on a
  free port with a temporary `--persist-to` directory and clean it up. No
  container daemon is required.
- The UI tests need `jsdom` only (no browser download): install
  `tests/ui` dependencies first (`npm ci --prefix tests/ui`), then run the
  manual `ui` gate (`sh scripts/ci.sh ui`). CI installs no npm dependencies
  (CHIGA-D-146).
- `sh scripts/ci.sh all` (CI, 3 gates) runs the cheap gates first (format,
  xUnit) and restores what `dotnet format --no-restore` needs itself, so a
  typo fails a clean clone in about a minute, before the Worker Release
  compile starts (CHIGA-D-145). On an exact build-cache hit the build gate
  reuses the restored bundle (`CHIGA_WORKER_PREBUILT=true`,
  `build/worker/.from-cache`; CHIGA-D-147).
- `sh scripts/ci.sh local` (pre-push, 36 gates) runs ui, copy, acceptance and
  the 33 runtime smokes against the built Worker, one after another. The
  smokes need the Release bundle: `scripts/worker-build.sh` (wrangler's build
  command) skips `dotnet build` when `build/worker/Chiga.Worker.wasm` is newer
  than every `*.cs`/`*.csproj` (no MSBuild start at all), compiles when it is
  not — locally a ~29-minute compile after a C# change — and serialises a real
  build with a lock directory. A commit alone no longer invalidates the build:
  `IncludeSourceRevisionInInformationalVersion=false` keeps
  `AssemblyInformationalVersion` at `1.0.0` (CHIGA-D-149).
  `npm ci --prefix tests/ui` once for the ui gate;
  `sh scripts/install-git-hooks.sh` once per clone makes every `git push` run
  the list and abort on failure (`.githooks/pre-push`).

## Evidence (2026-12-21, R-54/R-55)

`sh scripts/ci.sh all` — **all gates green (41 gates, failed: none)**: build
(0 warnings, 0 errors), format, 170 .NET tests, design gate (651 identities,
137 frames, heights in sync, 137 frames on 8 pages with no painted overlaps),
copy audit (`1258 state words · 133 refusal literals · 0 findings`), parity
gate (`PARITY AUDIT PASS — 137 frames · 123 records · 1346 verdict rows · 198
renders · 0 missing rows · 0 invented rows`), `ui` gate (`UI CONTRACT PASS` —
291 routes · 132 static + 53 templated client paths · 69 rail items · 50
`SCREENS` · 31 grants · 127 body keys vs 253 fields; 20/20 jsdom tests),
fresh-tenant acceptance (35 checked · 0 failed · 0 not evaluable), the two new
gates (`extensions` → `EXTENSIONS SMOKE PASS`, `consignment` → `CONSIGNMENT
SMOKE PASS`), the repaired `payroll` (`PAYROLL SMOKE PASS`) and `reporting`
(`REPORTING SMOKE PASS`) gates, and every existing workerd smoke green (schema
28/0 · 96 tables). The full log is `/tmp/chiga-ci-r55.log`. R-54 adds
`scripts/smoke-consignment.mjs`, extends `scripts/smoke-extensions.mjs`,
repairs `scripts/smoke-payroll.mjs` and `scripts/smoke-reporting.mjs`, and
wires the two new gates in `scripts/ci.sh` (`CHIGA-D-108`).

## Evidence (2026-12-18, W6-05)

`sh scripts/ci.sh all` — every gate green (**39 gates**): build, format, 150
.NET tests, design gate (646 identities, 126 frames, 15,368 commands, 14,307
nodes, WCAG AA token contrast), copy audit (`1011 state words · 96 refusal
literals · 0 findings`), the new parity gate (`PARITY AUDIT PASS — 126 frames ·
111 records · 1,095 verdict rows · 132 renders · 0 missing rows · 0 invented
rows`), fresh-tenant acceptance (35 checked · 0 failed · 0 not evaluable), all
existing runtime smokes unchanged at schema 28/0 · 96 tables, the new `a11y`
gate (7 Playwright tests: axe zero violations across six shell roles, expanded
Setup, installable/offline/update-required strips and nine rider states;
keyboard focus/outline/ARIA; reduced-motion computed styles; CSS token
contrast), and the `pwa` gate (7 tests). The full log is
`/tmp/chiga-ci-w6-05.log`; the W6-05 gate additions are `parity` and `a11y`
(the 38th and 39th gates), `scripts/parity-audit.py`,
`tests/e2e/specs/a11y.spec.mjs`, `axe-core` 4.14.1, the WCAG contrast identity
in `designs/build.py`, and the four new renders `19.png`, `107.png`, `108.png`
and `109.png`.

## Evidence (2026-12-18, W6-04)

`sh scripts/ci.sh all` — every gate green (**37 gates**): build, format, 150
.NET tests, design gate (645 identities, 126 frames, 15,368 commands, 14,307
nodes), copy audit (`1011 state words · 96 refusal literals · 0 findings`),
fresh-tenant acceptance (35 checked · 0 failed · 0 not evaluable), backup smoke
(R2 schema 28, schema 28/0 · 96 tables · SQLite 1156 KB), tenant smoke (schema
28/0 · 96 tables · SQLite 1148 KB), fresh configuration/pricing/dispatch/
production/costing/batch/stock/stock-count/loadout/dispatch-day/approvals/
sale-documents/rider/passport/ops/telemetry smokes (28/0 · 96 tables · SQLite
1156 KB), QA/recall-credit/settlement/cashbook/receivables/payables/tax smokes
(28/0 · 96 tables · SQLite 1164 KB), close smoke (28/0 · 96 tables · SQLite
1432 KB), reporting smoke (28/0 · 96 tables · SQLite 1172 KB), 7 Playwright
PWA tests, and the new backup-admin smoke (`BACKUP ADMIN SMOKE PASS` across two
sequential `workerd` instances — export format 2 with 96 tables and checksum;
blank retention refuses purge and import `409 Retention · not configured`;
six 72-month classes allow the purge gate `Retention gate · no rows removed`;
audit export JSON `AUD-0001` and CSV attachment with checksum/rows headers;
platform `GET /api/v1/ops/backup` verified row and both identity checks;
fresh-object import preserves both identities and reads schema 28/0 · 96
tables · SQLite 1164 KB; repeat/mismatch/checksum/blank-retention refusals).
The full log is `/tmp/chiga-ci-w6-04.log`; the W6-04 gate addition is the
`backup-admin` gate (the 37th) plus the `Ops · backup` design frame (frame
14215), the sixth platform rail item and the W6-04 refresh of the `60
Retention`, `Ops · telemetry`, `Ops · alerts`, `Ops · health` and `Ops ·
tenant health` renders and parity records.

## Evidence (2026-12-18, W6-03)

`sh scripts/ci.sh all` — every gate green (**36 gates**): build, format, 146
.NET tests, design gate (639 identities, 125 frames, 15,248 commands), copy
audit (`996 state words · 94 refusal literals · 0 findings`), fresh-tenant
acceptance (35 checked · 0 failed · 0 not evaluable), backup smoke (R2 schema
28, schema 28/0 · 96 tables · SQLite 1156 KB), tenant smoke (schema 28/0 · 96
tables · SQLite 1148 KB), configuration/pricing/dispatch/production/costing/
batch/stock/stock-count/loadout/dispatch-day/approvals/sale-documents smokes
(28/0 · 96 tables · SQLite 1156 KB fresh), QA/recall-credit/settlement/cashbook/
receivables/payables/tax smokes (28/0 · 96 tables · SQLite 1164 KB fresh),
close smoke (28/0 · 96 tables · SQLite 1432 KB fresh), reporting smoke (28/0 ·
96 tables · SQLite 1172 KB fresh), rider smoke (28/0 · 96 tables · SQLite 1156
KB fresh), 7 Playwright PWA tests, the passport smoke (28/0 · 96 tables ·
SQLite 1156 KB fresh), the ops smoke (28/0 · 96 tables · SQLite 1156 KB
fresh), and the new telemetry smoke (28/0 · 96 tables · SQLite 1156 KB fresh:
`TELEMETRY SMOKE PASS` — WebSocket/queue/DO ingest, duplicate rejected, film
g/bag updated). The full log is `/tmp/chiga-ci-w6-03.log`; the W6-03 gate
addition is the `telemetry` gate (the 36th) plus the `Ops · telemetry` design
frame, the fifth platform rail item and migration `0028 production_telemetry`
schema baselines across every smoke.

## Evidence (2026-12-18, W6-02)

`sh scripts/ci.sh all` — every gate green (**35 gates**): build, format, 138
.NET tests, design gate (633 identities, 124 frames, 15,110 commands), copy
audit (`981 state words · 93 refusal literals · 0 findings`), fresh-tenant
acceptance (35 checked · 0 failed · 0 not evaluable), backup smoke (R2 schema
27, schema 27/0 · 94 tables · SQLite 1132 KB), tenant smoke (schema 27/0 · 94
tables · SQLite 1124 KB), configuration/pricing/dispatch/production/costing/
batch/stock/stock-count/loadout/dispatch-day/approvals/sale-documents smokes
(27/0 · 94 tables · SQLite 1132 KB fresh), QA/recall-credit/settlement/cashbook/
receivables/payables/tax smokes (27/0 · 94 tables · SQLite 1140 KB fresh),
close smoke (27/0 · 94 tables · SQLite 1408 KB fresh), reporting smoke (27/0 ·
94 tables · SQLite 1148 KB fresh), rider smoke (27/0 · 94 tables · SQLite 1132
KB fresh), 7 Playwright PWA tests, the passport smoke (27/0 · 94 tables ·
SQLite 1132 KB fresh), and the new ops smoke (27/0 · 94 tables · SQLite 1132
KB fresh: `OPS SMOKE PASS` — cron heartbeat, queue reminder sweep raising due
bill/recall follow-up/revocation expiry, platform health and alerts, replay
idempotence, no ledger writes and resolution after payout, notice and wipe
ack). The full log is `/tmp/chiga-ci-w6-02.log`; the W6-02 gate addition is the
`ops` gate (the 35th) plus the four `Ops · alerts`/`Ops · health` design frames,
two `09 States` cards and migration `0027 ops_alerts` schema baselines across
every smoke.

## Evidence (2026-12-18, W6-01)

`sh scripts/ci.sh all` — every gate green (**34 gates**): build, format, 130
.NET tests, design gate (626 identities, 120 frames, 14,759 commands), copy
audit (`978 state words · 92 refusal literals · 0 findings`), fresh-tenant
acceptance (35 checked · 0 failed · 0 not evaluable), backup smoke (R2 schema
26, schema 26/0 · 93 tables · SQLite 1112 KB), tenant smoke (schema 26/0 · 93
tables · SQLite 1104 KB), configuration/pricing/dispatch/production/costing/
batch/stock/stock-count/loadout/dispatch-day/approvals/sale-documents smokes
(26/0 · 93 tables · SQLite 1112 KB fresh), QA/recall-credit/settlement/cashbook/
receivables/payables/tax smokes (26/0 · 93 tables · SQLite 1120 KB fresh),
close smoke (26/0 · 93 tables · SQLite 1388 KB fresh), reporting smoke (26/0 ·
93 tables · SQLite 1128 KB fresh), rider smoke (26/0 · 93 tables · SQLite 1112
KB fresh), 7 Playwright PWA tests, and the new passport smoke (26/0 · 93
tables · SQLite 1112 KB fresh: released JSON with the 15 allow-listed fields
and KV `miss`/`hit`, no PII or ledger token, HTML page with no script, unknown
batch `404 Passport · not found`, QA recall `RC-0001` invalidating KV and
re-reading `Recalled` with `Do not sell · return to the shop`). The full log is
`/tmp/chiga-ci-w6-01.log`; the W6-01 gate addition is the `passport` gate (the
34th) plus the new `Public batch passport` design frame and its three identity
checks.

## Earlier evidence (2026-12-18, W5-02)

`sh scripts/ci.sh all` — every gate green (**33 gates**): build, format, 122
.NET tests, design gate (623 identities, 119 frames, 14,692 commands), copy
audit (`975 state words · 92 refusal literals · 0 findings`), fresh-tenant
acceptance (35 checked · 0 failed · 0 not evaluable), backup smoke (R2 schema
26, schema 26/0 · 93 tables · SQLite 1112 KB), tenant smoke (schema 26/0 · 93
tables · SQLite 1104 KB), configuration/pricing/dispatch/production/costing/
batch/stock/stock-count/loadout/dispatch-day/approvals/sale-documents smokes
(26/0 · 93 tables · SQLite 1112 KB fresh), QA/recall-credit/settlement/cashbook/
receivables/payables/tax smokes (26/0 · 93 tables · SQLite 1120 KB fresh),
close smoke (26/0 · 93 tables · SQLite 1388 KB fresh), reporting smoke (26/0 ·
93 tables · SQLite 1128 KB fresh), rider smoke (26/0 · 93 tables · SQLite 1112
KB fresh: the W5-01 today/capture/pending-credit proof plus W5-02 sync pause,
duplicate replay, conflict suggestion, device list, revoke, wipe ack and
registration), and 7 Playwright PWA tests (the 4 shell tests, the rider PIN
vault/offline/wrong-PIN wipe test, the 401/version sync pause test and the
conflict/revoke wipe test). The full log is `/tmp/chiga-ci-w5-02.log`; the
W5-02 gate additions are migration-26 schema baselines across every smoke, the
W5-02 checks in `smoke-rider.mjs`, the two new Playwright specs and the
`Dispatch.LoadOut.Read` / `Dispatch.LoadOut.Write` supervisor bridge on the
device endpoints.

## Earlier evidence (2026-12-18, W5-01)

`sh scripts/ci.sh all` — every gate green (**33 gates**): build, format, 117
.NET tests, design gate (619 identities, 119 frames, 14,692 commands), copy
audit (`959 state words · 90 refusal literals · 0 findings`), fresh-tenant
acceptance (35 checked · 0 failed · 0 not evaluable), backup smoke (R2 schema
25, schema 25/0 · 91 tables · SQLite 1080 KB), tenant smoke (schema 25/0 · 91
tables · SQLite 1072 KB), configuration/pricing/dispatch/production/costing/
batch/stock/stock-count/loadout/dispatch-day/approvals/sale-documents smokes
(25/0 · 91 tables · SQLite 1080 KB fresh), QA/recall-credit/settlement/cashbook/
receivables/payables/tax smokes (25/0 · 91 tables · SQLite 1088 KB fresh),
close smoke (25/0 · 91 tables · SQLite 1356 KB fresh), reporting smoke (25/0 ·
91 tables · SQLite 1096 KB fresh), rider smoke (25/0 · 91 tables · SQLite 1080
KB fresh: today, account link, cash/MoMo/skip, 12-bag credit pending `CR-0001`,
duplicate replay, refusals), and 5 Playwright PWA tests (the 4 shell tests plus
rider PIN vault/offline capture/pending credit/wrong-PIN wipe). The full log is
`/tmp/chiga-ci-w5-01.log`; the W5-01 gate additions are the `rider` gate and
the migration-25 schema baseline updates in every smoke.

## Earlier evidence (2026-12-18, W4-06)

`sh scripts/ci.sh all` — every gate green: build, format, 114 .NET tests, design
gate (613 identities, 119 frames), copy audit (937 state words · 89 refusal
literals · 0 findings), fresh-tenant acceptance (35 checked · 0 failed · 0 not
evaluable), backup smoke (R2 schema 24, schema 24/0 · 90 tables · SQLite 1060
KB), tenant smoke (schema 24 applied · 0 pending · 90 tables · SQLite 1052 KB),
access smoke, configuration/pricing/dispatch/production/costing/batch/stock/
stock-count/load-out/dispatch-day/approvals/sale-documents smokes (schema 24/0
· 90 tables · SQLite 1060 KB), QA/recall-credit/settlement/cashbook/receivables/
payables/tax smokes (schema 24/0 · 90 tables · SQLite 1068 KB), stock smoke
(supplier, goods received, lot-cost issue, store-only material day 32/31/1,
supplier bill lot evidence and stock position), stock-count smoke (opening
count, position parity, tie/variance counts, append-only adjustment, paired
`ST-0001` transfer and custody lanes), load-out smoke (route snapshot, FEFO
`B-0412-A`, credit gate `CR-0001`, over-limit refusal, ready confirm, offline
pending `CR-0002`), dispatch-day smoke (daily 19 of 21 stops, 520/475/45 bags,
`B-0412-A` 459 bags to 19 customers, recall purpose), settlement smoke
(zero-variance `T-1201-A`, signed `T-1201-B` −85.00, locked document, money
identities, daily projection), approvals smoke (pending `CR-0001`/`CR-0002`,
approved `AD-0001` load-out ready/confirmable with cash-at-stop projection,
declined `AD-0002` with unchanged limit, self-approval refused on `CR-0003`,
variance `AD-0003` resolved `charged` without netting, queue pending 1 /
decided 3 / held 1), sale-documents smoke (four live documents, receipt and
invoice frames, repeat returns first document, `CN-0001` and `PAY-0001` links,
debtors 2 / 216.00 → 1 / 96.00), cashbook smoke (fixture 3 accounts / 4
movements / 5,375.00, `MTN-02`, paired `TR-0001`, locks `RC-0004`/`RC-0005`,
`RC-0006` −12.00 owner acceptance, overlap/locked-period refusals, `MV-0002`
+50.00), receivables smoke (debtors 240.00 / 2 customers, statement frame 68,
`PAY-0001` with 56.00 unapplied credit not netted and cash-book movement,
`CN-0001` + `WO-0001` leaving 74.00, locked-period 409), payables smoke (nine
bills 6,906.60 / 51.00 past due, `PV-0007`, `PV-0008`, `US-0001`, `UA-0001`,
`UD-2611-01` +4.00, 514.00 reversed view and missing view), tax smoke (frame
39 return `5,700.00` exempt with ordered parts, input and position checks;
frame 41 register 19 receipts + 2 invoices = 21 documents / 475 bags /
`5,700.00`; `TF-0001` filing lock and duplicate refusal), close smoke (day
identities, accepted difference, open-trip refusal, close/reopen attempts,
signature separation, period snapshot/reopen, audit rows and backup/restore),
reporting smoke (owner view `424340`/`537500`/`24000` and net `295180`, role
gates, ledger `1200` control `240.00`, trial balance `12,606.60` both sides
with `v3` mapping and seven rules, statements `9,858.40` balance and `5,375.00`
cash flow, HTML/CSV/PDF pack/trial/statement documents and signature readback,
health 24/0 · 90 tables · SQLite 1076 KB), products smoke (line grammar,
products, tax-code existence, 25 form controls across `96`–`98`), and 4
Playwright PWA tests — **32 gates**.
