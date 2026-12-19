# Project 1 — Water: NsuoSika Edge

Assumption: both greenfield projects are the SharpFlare-native architectures we discussed — C# Worker/WASM + per-tenant Durable Object (SQLite) + R2/Queues/Cron/WebSockets + an installable PWA; PDF/prepress/CMYK work stays in an external renderer.

**Shared slice protocol for every task**

- **Design** — create/update the named frame(s) in that project’s `designs/build.py` (never hand-edit `.figcraft`), including sections, columns, fields, actions and every loading/empty/error/disabled/permission state. Regenerate, run per-frame `design.assert`/audit, measure, overlap-check, export a PNG at scale 2 and inspect it.
- **Build** — translate the inspected frame into the SharpFlare Worker/DO/R2/Queues/Cron and PWA code, using the frame’s exact words; shared pure C# domain logic where possible; no invented controls or second ledger.
- **Verify** — prove the domain tie or coded refusal with an automated test/acceptance script, update the parity record (`docs/product/parity/<screen>.md`: frame id, rendered PNG, present/missing/invented, rework), and pass `copy-audit` + design gate. A missing/invented row fails the task; no task is done on frame text alone.

---

## W0 — Foundation

- **W0-01 · Design system, role rails and shell states** — **Design:** `00 Map` (Owner/Supervisor/QA/Accountant/Rider rails), `09 States`, `59 Shell states`, `111`–`113` shells, tokens/type/spacing. **Build:** greenfield `designs/build.py` plus FigCraft generate/audit pipeline; no app code yet. **Verify:** per-frame audit/assert, measure, overlap, render/inspect; shell parity records.
- **W0-02 · SharpFlare workspace, tenant DO and migrations** — **Design:** new `Ops · tenant health` frame plus empty/error/expired states in `09 States`. **Build:** Worker scaffold, one Durable Object per tenant with SQLite storage and migration runner, R2/Queues/Cron/WebSocket bindings, local dev/test harness. **Verify:** tenant-isolation, migration and restore smoke tests; health parity.
- **W0-03 · Access, sessions, permissions and roles** — **Design:** `58 Access · sign in`, `57 Roles · permission bundles`, 401/403/session-expired states. **Build:** Worker-issued same-origin cookie sessions, CSRF, permission catalog/grants/roles, logout/revoke; no browser token storage, no role picker. **Verify:** 401/403 permission matrix, access/roles parity, copy audit.
- **W0-04 · PWA shell and offline boundary** — **Design:** `59 Shell states`, `111`–`113`; install, update and offline prompt states. **Build:** manifest/icons, app-shell service worker, cache only static assets, bypass `/api`, `/bff`, `/connect`, `/.well-known`, `/health`; update prompt, CSP and security headers. **Verify:** install/update/offline/cache Playwright tests; parity.
- **W0-05 · Ashaiman Tuesday fixture, `assert-day` and CI gates** — **Design:** acceptance surfaces `01 Owner money view`, `04 Day close`, `05 Daily dispatch`, `03 Trip settlement` (greenfield equivalents). **Build:** fixture loader into the tenant DO, `assert-day` script, copy/design/test/format CI and backup smoke. **Verify:** all 35 acceptance checks pass in a fresh tenant; CI green.

## W1 — Configuration

- **W1-01 · Setup wizard, shop settings and retention** — **Design:** `71`–`74 Setup`, `65 Shop settings`, `60 Retention`. **Build:** tenant setup, effective-dated settings, blank retention defaults and import block. **Verify:** setup validation/refusals, blank retention refusal, parity.
- **W1-02 · Product lines and product forms** — **Design:** `31 Product lines`, `96 Record a product line`, `97 Change a product line`, `98 Record a product`. **Build:** line grammar (atomic unit, units per sellable, sellable volume, capacity unit, returnables), product CRUD and config validation. **Verify:** line-grammar refusal, form-control parity.
- **W1-03 · Price lists, tax rates/parts and credit terms** — **Design:** `32 Price list`, `33 Tax rates`, `99 Record a tax rate`, `43 Set a credit limit`. **Build:** effective-dated tiered price lists, one tax rate with ordered parts, credit terms; no hardcoded rates/prices. **Verify:** overlap refusal, sum-of-parts check, no-hardcode test, parity.
- **W1-04 · Customers, routes, vehicles and riders** — **Design:** `42 Customers`, `48 Routes`, `64 Riders`, `91 Record a customer`, `94 Record a vehicle`, `95 Record a route`. **Build:** customer master, versioned routes with ordered stops, trip vehicle snapshots, rider roster/account link. **Verify:** route change does not rewrite past trip; parity.

## W2 — Production, QA and stock

- **W2-01 · Production run, film issue, rejects and CPGB** — **Design:** `06 Production run`, `22 Run · awaiting QA`, `79`–`81`. **Build:** six-state run lifecycle, material issue, good bags/rejects, film g/bag, cost per good bag in the tenant DO. **Verify:** CPGB with denominator, film-norm flag, append-only state transitions, parity.
- **W2-02 · Run cost lines and reject reasons** — **Design:** `82 Add a run cost line`, `83 Reject reasons`, cost cards in `06`/`22`. **Build:** typed cost lines, cost-from-issues, effective rate cards, reject reason vocabulary and rename. **Verify:** cost recompute after append, submit refusal for closed run, parity.
- **W2-03 · QA release checklist and hold** — **Design:** `37 Release checklist`, `49 Release checklist · held`, `92 Record a QC spec`, `93 Correct a QC spec`. **Build:** QC spec gates/culture tests, release/hold/reject, expiry stamp, QA-only transitions. **Verify:** production cannot post QA; release/hold/expiry refusals; parity.
- **W2-04 · Batch traceability, recall open and notices** — **Design:** `07 Batch traceability`, `28 Batch`, `53`/`54` recall, `61 Recall · notices`. **Build:** custody partition, recall raise, notice outcomes, batch allocation lineage. **Verify:** partition check, recall value identity, notice refusal, parity.
- **W2-05 · Recall close, customer credit and loss at cost** — **Design:** `62 Recall · closed`, `77 Recall · credited`. **Build:** recovery close, credit note/refund postings, partition checks, loss at cost, uncredited-recall day-close blocker. **Verify:** money checks hold, append-only, parity.
- **W2-06 · Material ledger, goods received and supplier bill** — **Design:** `18 Stock position`, `20 Goods received`, `25 Supplier bill`, `26 Stock issue`, `46 Goods received`, `84`–`86`. **Build:** lot cost, goods received, supplier bills, material issue, store-leg-only movements. **Verify:** `issued + on hand = received`, lot history, no double-counted legs; parity.
- **W2-07 · Stock position, count variance and stock transfers** — **Design:** `18`, `44 Stock count`, `50 Stock count · variance`, `75 Post a transfer`, `76 Post a stock transfer`. **Build:** stock lane position, count/variance reason, stock transfers, custody lanes, no negative stock. **Verify:** count tie, append-only adjustment, transfer pairing; parity.

## W3 — Routes, dispatch and settlement

- **W3-01 · Load-out and credit gate** — **Design:** `12 Load-out`, `38 Load-out · approved`. **Build:** route-version snapshot, trip/vehicle, FEFO batch allocation, load-out, credit reservations at load-out and stop, offline pending approval. **Verify:** over-limit refusal, snapshot preserved, parity.
- **W3-02 · Daily dispatch and delivery list** — **Design:** `05 Daily dispatch`, `63 Delivery list`. **Build:** trips/stops/bags counts, vehicle and rider snapshots, delivery list, tie-out totals. **Verify:** 19 of 21 stops, loaded/delivered/returned arithmetic, parity.
- **W3-03 · Trip settlement and variance** — **Design:** `03 Trip settlement`, `27 Settlement · T-1201-A`. **Build:** stop outcomes, cash/MoMo/credit/unsold, settlement post, signed reason-coded variance, locked posted document. **Verify:** money identity, signed variance, no netting; parity.
- **W3-04 · Approvals and variance resolution** — **Design:** `21 Approvals`, `52 Approval decision`, new `Variance resolution`. **Build:** credit-override and variance decisions, resolve as charged/written off/resolved with actor/reason, no silent netting. **Verify:** self-approval refused, resolution append-only, parity.
- **W3-05 · Sale documents, receipts, invoices and credit notes** — **Design:** `23 Sale receipt`, `24 Credit invoice`, `45 Credit note`, `35 Record a payment`. **Build:** document posting for every sale with batch allocation; receipt/invoice/credit-note/payment links; repeat lookup. **Verify:** one document per sale, repeat returns first document, allocation ties; parity.

## W4 — Money, books and close

- **W4-01 · Cash book, accounts, transfers and wallet reconciliation** — **Design:** `10 Cash book`, `89 Open a money account`, `90 Post a money movement`, `75`/`76` transfers, `47`/`78`/`110` reconcile wallet. **Build:** named cash/MoMo/bank accounts, paired transfers, period reconciliation and locks. **Verify:** paired legs, period non-overlap, locked-period refusal, parity.
- **W4-02 · Debtors, payments and customer statements** — **Design:** `02 Debtors`, `35 Record a payment`, `68 Customer statement`. **Build:** receivables register, aging by due date, oldest-first allocation, credit notes/write-offs, statement. **Verify:** debtors tie to in-debt figure, unapplied credit not netted, parity.
- **W4-03 · Payables, payouts, utilities accrual and schedules** — **Design:** `17 Payables`, `29 Payment voucher`, `30 Post a payout`, `88` choice, `56 Utilities`, `114`–`116`, `87`. **Build:** supplier bills/payouts, utility service-period accrual/reversal/schedule, payables tie. **Verify:** payables = 2100, accrual reversal, double-post refusal; parity.
- **W4-04 · Tax return, tax register and filing lock** — **Design:** `39 Tax return`, `41 Tax register`. **Build:** ordered tax parts, return from documents, register tie, filing lock. **Verify:** parts never blended, register = return, duplicate filing refusal; parity.
- **W4-05 · Day close, period close and audit trail** — **Design:** `04 Day close`, `36 Day close · blocked`, `40 Day close · closed`, `51 Period close`, `67 Audit trail`. **Build:** both identities, blockers, accepted differences, signatures, period snapshot/reopen, append-only audit. **Verify:** day-close identities, close refuses open trip, restore audit; parity.
- **W4-06 · Owner view, ledger, trial balance, statements and report documents** — **Design:** `01 Owner money view`, `13 Reports`, `14`–`16`, `69`–`70`. **Build:** money positions, derived double-entry projections, statements/trial balance, HTML/CSV/PDF report documents via external renderer. **Verify:** trial balance ties, report totals tie, PDF/CSV parity.

## W5 — Rider offline

- **W5-01 · Rider handset, PIN vault and offline stop capture** — **Design:** `08 Rider · settlement offline`, `100`/`101` PIN, `102` credit pending. **Build:** encrypted local cache/outbox, PIN gate and wrong-PIN wipe, stop outcomes, skip reasons, offline credit pending. **Verify:** offline launch, wrong-PIN wipe, stop capture; parity.
- **W5-02 · Rider sync, conflicts, pause and device wipe** — **Design:** `103` sync paused, `104` device revoked, `105` stop conflict, `66 Devices`. **Build:** Durable Object sync queue/idempotency, `client_version`, 401 pause, conflict receipts, device revoke/wipe ack. **Verify:** duplicate replay, queue kept during pause, wipe clears queue/cache; parity.

## W6 — Edge companions and operations

- **W6-01 · Public batch/recall passport** — **Design:** new `Public batch passport` frame. **Build:** KV/R2 read-only batch status page with cache invalidation on release/recall. **Verify:** no PII or ledger responses cached; recall state updates immediately; parity.
- **W6-02 · Cron/Queues reminders and external watchdog** — **Design:** new `Ops · alerts` and `Ops · health` states. **Build:** Cron/Queues for due bills, recall follow-ups, revocation expiry, health/SSL checks and notifications. **Verify:** idempotent schedules, no ledger writes from cron; parity.
- **W6-03 · Factory-floor telemetry intake** — **Design:** new `Ops · telemetry` frame. **Build:** WebSocket/Queue/DO ingestion for sealing-machine counts, film kg and water/ECG pulses into append-only production events. **Verify:** duplicate telemetry rejected, film g/bag updates; parity.
- **W6-04 · Backup, export, restore and retention admin** — **Design:** `60 Retention`, new `Ops · backup`. **Build:** tenant DO export/import, restore into a fresh object, retention blank/statutory settings, audit export. **Verify:** restore preserves both identities, blank retention blocks purge; parity.
- **W6-05 · Accessibility, copy and frame parity gate** — **Design:** all frames. **Build:** fix frames/screens from axe, contrast, keyboard, reduced-motion and copy findings; complete parity records. **Verify:** zero blocking axe findings, copy audit holds, no missing/invented parity rows, full Ashaiman Tuesday acceptance passes.

**Recommended gates:** W0-05 is the first go/no-go point; W6-05 is the final gate. Start each numbered phase top-to-bottom; do not begin a feature task until W0-05 has passed.
