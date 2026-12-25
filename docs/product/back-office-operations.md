# Chiga — back-office operations design

**Status:** proposed · 2026-12-23 · gate **BO-G0** pending
**Prepared by:** Water PM Orchestrator
**Task:** research how a SaaS back office runs, then design the operator's
back-office capabilities into Chiga as the water-factory domain dictates.
**Related:** `worker-contract.md` (platform section), `production-runbook.md`,
`decision-log.md` CHIGA-D-141 · CHIGA-D-143, `build-plan.md` (BO-01–BO-09 job
sheets), design frames `designs/backoffice/chiga-backoffice.figcraft`.

This design is operator-side only. It does not change a shop's screens,
permissions, ledgers or day-close rules. Every capability below is a platform
route, a platform screen or a platform record; the shop's books are read as
states and counts, never as amounts, customers or riders.

---

## 1. What the research says

### 1.1 The back office is defined by function

Investopedia splits a firm into three offices: the **front office** is the
customer-facing divisions (customer service, marketing, sales, advisory), the
**middle office** manages risk and corporate strategy, and the **back office**
is analytical, technical and administrative support. For a SaaS product the
back office is the operator team around the product — onboarding, support,
billing, reliability, privileged access and compliance — and its tools serve
the customer without doing the customer's work.

### 1.2 Six back-office jobs and the evidence

| Job | What the back-office team does | Source |
| --- | --- | --- |
| Onboarding | Move a new account through welcome → setup → first value → adoption; handoff between sales, implementation, customer success and support; milestones and time-to-value; high-touch vs low-touch | HubSpot, *Customer onboarding* |
| Support | Triage, answer, escalate (L1 → L2 → L3); set SLAs; measure first response time, average resolution time, first contact resolution, SLA compliance, backlog, ticket volume, contact rate, CSAT | Intercom, *Customer service metrics* |
| Billing and revenue recovery | Run the subscription lifecycle (trialing → active → past due → unpaid → paused/canceled); tie entitlements to subscription state; retries, reminder emails, automation and recovery analytics | Stripe docs: *How subscriptions work*, *Entitlements*, *Revenue recovery* |
| Reliability and incidents | Severity levels SEV1–SEV5; incident roles (commander, operations, communications, planning); one live incident document; mitigate first; blameless postmortem with owned action items | Google SRE, *Managing incidents* and *Postmortem culture*; Atlassian, *Severity levels* and *Incident postmortem* |
| Privileged access and audit | Least privilege, deny by default, checks on every request; just-in-time, time-bound, approval-based privileged access with justification, notifications, access reviews and audit history; log who/what/when/where; audit trails for modification and export | OWASP Authorization and Logging cheat sheets; Microsoft Entra *Privileged Identity Management* |
| Tenant lifecycle | Keep commercial state separate from tenant state: pending activation → active → plan change → payment problem/grace → suspended/deactivated → canceled → retention expiry → offboarded; never delete immediately; keep an audit trail; reconcile tenant, entitlement and subscription state | Azure Architecture Center, *Tenant lifecycle considerations in multitenant solutions* |

### 1.3 What the standard playbook assumes that this domain refuses

Generic SaaS operations playbooks were written for card-billed dashboards. A
sachet-water factory's books are a statutory record of physical events, so
several standard moves are refused here (the full list is §3): no
impersonation or "view as customer", no operator editing customer data, no
paywalling controls, no automatic suspension from a cron job, no card vault,
and no deletion on suspension or cancellation.

---

## 2. The domain frame

From the water-industry skill and the existing product contract:

- **Four parallel lives** — production run and traceability, stock by batch
  and expiry, consignment/custody, money (cash, plural MoMo wallets, bank,
  credit) — plus the waste lane. The day is closed on two identities: the bag
  partition and value loaded = cash + MoMo + credit + unsold − signed variance.
- **Bookkeeping is a projection of physical events.** Stock movements, close
  attempts, approvals, credit notes and audit rows are append-only; corrections
  are new documents with a reason, never silent edits. **Day close is the
  crown jewel** and its blockers are hard gates.
- **Ghana operating reality** — GHS, mobile money is the money rail (MTN MoMo,
  Telecel Cash, AT), cash and bank; Data Protection Act, 2012 (Act 843) with
  the Data Protection Commission (DPC): controllers and processors register,
  and data subjects have the right to be informed, access, correct, object and
  complain; statutory retention floor (72 months) in the shop's retention
  register.
- **The privacy line already in the contract** — platform reads carry no
  amount, cost, customer or rider name; errors are counts only; telemetry
  carries no money or customer token; the public passport is allow-listed.

---

## 3. Ten domain refusals

The generic playbook is followed where it does not collide with the domain.
Where it collides, the domain wins:

1. **No operator impersonation or "view as shop".** The shop is the data
   controller for its books; the platform does not sign in as its users.
2. **No browsing or editing shop ledger rows from the platform.** Platform
   reads are states, counts, health, alerts, verification and backup status.
   An owner who wants a second pair of eyes invites a shop user with the right
   role; the platform does not need to read the books.
3. **No platform-posted corrections.** Write-offs, credit notes, variance
   resolutions and stock counts are the shop's own append-only documents with
   a reason. The platform never posts to a tenant ledger.
4. **No paywall on a bookkeeping control.** Every plan includes day close,
   recall notices, the public batch passport, the credit-limit gate, the audit
   trail, export and the retention register. Plans may differ in amount, seats
   or machines; never in correctness or safety.
5. **No card vault and no automatic debits.** Ghana's shops pay by MoMo, bank
   or cash; the platform records a shop bill and its payment with method and
   reference, confirmed by a second operator. No payment credentials are
   stored.
6. **Suspension never deletes or edits books.** Suspension blocks new
   activity; the shop's records stay readable and exportable, and the public
   batch passport stays live. Recall and passport reads outrank a billing
   dispute.
7. **Day close is never closed, unblocked or overridden by the platform.**
   Operators explain a blocker; the shop resolves it in its own books.
8. **Billing never blocks the public passport or recall reads.** A suspended
   shop still answers `/passport/:tenant/:batchCode` and
   `/api/v1/public/tenants/:tenant/batches/:batchCode/passport`.
9. **No automatic write-freeze and no automatic suspension.** Maintenance is
   switched by a person; a scheduled window is a published date, not a cron
   job. Grace enters itself when a shop bill passes its due date (no access
   change); restriction and suspension need a person, and suspension needs a
   second operator.
10. **Public status carries no shop names, amounts or operator names.** It
    carries severity, state and public update text.

---

## 4. Gap analysis: today's platform vs the model

Today the platform rail has 9 items — `Tenants`, `Alerts`, `Errors`, `Health`,
`Telemetry`, `Backup`, `Verification`, `Mail`, `Settings` — served by 25
`/api/v1/ops/*` routes, 3 public reads (`onboarding-policy`,
`platform-notice`, `onboarding/email`) and the public passport. The design
renames the rail in the trade's words (§6); route paths and record names keep
their current spelling.

| Capability | Today | Missing |
| --- | --- | --- |
| Operator identity | Named operators in OPS KV `platform:operator:<login>` with prehash sign-in, active flag, last-operator guard, `Sign out all sessions`, 12 h session, CSRF; env operator is the break-glass fallback (CHIGA-D-138) | A role on the operator; per-route capability checks; last sign-in; access review |
| Operator audit | Shop-side: `TenantStore.UpdateAdmin` writes a `Platform admin` row to the shop's append-only `audit_trail` (CHIGA-D-131) | A platform-side audit ledger across tenants; filters; record of every ops mutation |
| Shop state | `suspended` boolean + free-text `plan`; `POST …/suspend` and `POST …/resume`; `TenantDurableObject` refuses every tenant route except `/internal/*` and `/health` with `403 Tenant · suspended` — the public passport included | Shop states (`grace`, `restricted`, `canceled`, `closed`); reason codes; audit trail; approval; `createdAt`; owner contact; status strip; passport exception |
| Shop bills | `plans` list of strings + `defaultPlan`; `PUT /ops/tenants/:tenant` accepts any plan string | Plan catalogue with GHS amount; shop bills; payments; promises; grace/restrict automation; dunning templates; payments never touch the shop's ledgers |
| Shop setup | `open` / `invite` / `closed`, one shared invite code, default plan (CHIGA-D-138); `/setup` confirms the owner email (CHIGA-D-140) | Setup pipeline with stages; invite code ledger; checklist mail; time-to-first-close |
| Shop queries | None | Query ledger `SC-0001`; categories, urgency, reply targets; internal vs shop messages; metrics |
| Service issues | Manual `maintenance` switch + `maintenanceNotice`, `announcement` strip, public notice read (CHIGA-D-138) | Service-issue record `INC-0001`; severity; updates; notify; public status page; postmortem; window dates |
| Data rights | None | Register `DR-0001` (Act 843 kinds, due date, authority check, outcome); offboarding checklist |
| Backup / restore | `GET /ops/backup`, `POST /ops/backup/:tenant/import` (target-empty, format 2), tenant export, retention gate `Retention gate · no rows removed` | Approval requirement for restore/import; export-delivered record on offboarding |
| Mail | Branded `AccessMail` layout and `Chiga · Verify email`, `Chiga · Reset password`, `Chiga · Test email`; platform `Mail` screen; dev sink (CHIGA-D-136/139) | Operational notification templates (query, setup, shop bill, service issue) and a masked notification log |
| Approvals | None | Two-operator approval for suspend, cancel, restore, import |

---

## 5. The Chiga back-office operating model

### 5.1 Operator roles

An operator record gains **`role`**: `support`, `billing`, `engineer` or
`owner`. The env break-glass operator is `owner`. Existing named operators
migrate to `owner` (no lockout). A route that needs a capability the role does
not hold answers `403 Access · not permitted`.

| Role | The person who | Can | Cannot |
| --- | --- | --- | --- |
| `support` | answers the shop's questions and watches shop setup | Shop queries (all), shop setup read, shop directory reads (shops, health, alerts, errors, verification, backup status, service issues read), send query or shop mail | Change shop state, shop bills, platform settings, operators, backup, mail settings |
| `billing` | keeps shop bills and payments | Shop bills (bills, payments recorded, promises, restrict), plan change, shop directory reads, shop queries read | Suspend, cancel, platform settings, operators, backup, mail |
| `engineer` | runs the platform and backup | Health, alerts, errors, telemetry, verification, service-issue updates, backup read/create, request restore/import | Shop bills, shop state, platform settings write, operators, mail, shop queries write |
| `owner` | runs the company account | Everything: platform settings, operators, mail, shop state, approvals, service issues, audit trail, data rights | Remove the last active owner; approve their own request |

Capability map (route group × role). Route groups keep their route names —
`tenants` is the `Shops` screen, `onboarding` is `Shop setup`, `cases` is
`Shop queries`, `billing` is `Shop bills`, `incidents` is `Service issues`,
`data-requests` is `Data rights`, `audit` is `Audit trail` and `settings` is
`Platform settings`:

| Route group | `support` | `billing` | `engineer` | `owner` |
| --- | --- | --- | --- | --- |
| `sessions` (sign in, session, sign out) | ✓ | ✓ | ✓ | ✓ |
| `tenants` read (directory, detail, status reads) | ✓ | ✓ | ✓ | ✓ |
| `onboarding` read · `cases` read | ✓ | ✓ | ✓ | ✓ |
| `cases` write | ✓ | — | — | ✓ |
| `onboarding` write (invite codes, checklist mail) | ✓ | — | — | ✓ |
| `health`, `alerts`, `errors`, `telemetry`, `verification` | ✓ | — | ✓ | ✓ |
| `incidents` read | ✓ | ✓ | ✓ | ✓ |
| `incidents` write | — | — | ✓ | ✓ |
| `billing` write (invoices, receipts, promises) | — | ✓ | — | ✓ |
| `billing` plan change · `lifecycle.restrict` | — | ✓ | — | ✓ |
| `lifecycle.suspend`, `lifecycle.cancel`, `lifecycle.resume` | — | — | — | ✓ |
| `backup` read/create · `backup` restore/import request | — | — | ✓ | ✓ |
| `approvals` decide | — | — | backup actions | all |
| `data-requests` | — | — | — | ✓ |
| `audit` read | — | — | — | ✓ |
| `settings` read | ✓ | ✓ | ✓ | ✓ |
| `settings` write, `operators`, `mail`, `sign-out-all` | — | — | — | ✓ |

**Sensitive actions — two-operator approval.** `tenant.suspend`,
`tenant.cancel`, `backup.restore` and `backup.import` need an approval record
first:

1. Operator A requests: `POST /api/v1/ops/approvals` with
   `{ action, subject, reason }` → `AP-0001` (`Pending`, valid 30 minutes,
   one use).
2. Operator B (a different login with the deciding capability) approves or
   declines: `POST /api/v1/ops/approvals/:no/decide`. Same login →
   `422 Approval · self approval`; expired → `422 Approval · expired`; already
   decided or used → `409 Approval · already decided`.
3. Operator A applies the action with `approvalNo`; the server checks action,
   subject, approval state, expiry and single use, then marks it used.
4. Both records land in the platform audit ledger.

The env break-glass operator is a distinct login and may act as the second
key; the runbook documents it.

### 5.2 Shop states (lifecycle)

Shop state is stored on the tenant meta as `tenant.lifecycle` with
`tenant.lifecycle.since`, `.reason`, `.invoice`, `.grace_ends`, `.close_on`.
`tenant.suspended` stays as a compatibility mirror (`1` only while
`suspended`), and `TenantAdminResponse` gains `lifecycle`, `lifecycleLabel`,
`lifecycleSince`, `createdAt`, `ownerName`, `ownerEmail`.

| State | Label | Shop API | Entered by |
| --- | --- | --- | --- |
| `active` | `Active` | Reads + writes | Default; payment confirmed; resume |
| `grace` | `Grace period · ends {date}` | Reads + writes; strip notice | Cron when an open shop bill passes its due date (no access change) |
| `restricted` | `Restricted · read only` | Reads + export; writes `403 Shop · restricted` | `billing`/`owner`: `Restrict shop` after the grace period ends |
| `suspended` | `Suspended` | Reads + export; writes `403 Shop · suspended` | `owner` + approval; reason code |
| `canceled` | `Canceled · closes {date}` | Reads + export until `closeOn`; writes `403 Shop · canceled` | `owner` + approval; checklist complete |
| `closed` | `Closed` | Tenant API off: `403 Shop · closed` | Cron at `closeOn`, or `owner` |

Rules in every state:

- `/health`, `/internal/*`, the public passport
  (`/api/v1/public/tenants/:tenant/batches/:batchCode/passport` and
  `/passport/:tenant/:batchCode`) and the public status page stay allowed.
  This changes today's gate, which refuses the passport while suspended.
- Export (`GET /api/v1/tenants/:tenant/backup/export`) stays allowed for a
  signed-in owner in `active`, `grace`, `restricted`, `suspended` and
  `canceled` — a shop must be able to produce its books.
- No shop-state transition deletes or edits a ledger row. The retention
  register still governs eventual purge (`Retention gate · no rows removed`).
- Each transition appends a platform shop-state event **and** a shop
  `audit_trail` row (`Platform admin`, `Shop state`, `Suspended · bill SB-0001 · payment overdue` style, reason code included).
- Reason codes: `invoice_overdue`, `abuse`, `legal`, `security`,
  `owner_request`.

```mermaid
stateDiagram-v2
    [*] --> active
    active --> grace: bill due date passes (cron)
    grace --> active: payment confirmed
    grace --> restricted: Restrict shop (billing/owner)
    restricted --> active: payment confirmed / owner grant
    restricted --> suspended: Suspend (owner + approval)
    active --> suspended: Suspend (owner + approval)
    suspended --> active: Resume (owner)
    active --> canceled: Cancel (owner + approval)
    grace --> canceled: Cancel (owner + approval)
    restricted --> canceled: Cancel (owner + approval)
    suspended --> canceled: Cancel (owner + approval)
    canceled --> active: Reactivate before closeOn
    canceled --> closed: closeOn reached (cron)
    closed --> [*]
```

Shop strip. `GET /api/v1/tenants/:tenant/status` (any signed-in shop user)
returns `{ lifecycle, stateLabel, invoiceNo, amountLabel, graceEndsOn,
closeOn, paymentInstructions }`. The shell prepends a `.platform-notice` strip
above content:

- Grace: `Grace period · ends 12 Jan 2027` · `Bill SB-0001 · GH¢ 450.00` ·
  `MoMo · MTN 024 000 0000 · reference SB-0001`
- Restricted: `Restricted · read only` · bill line · payment line
- Suspended: `Suspended` · `Bill SB-0001 · payment overdue`
- Canceled: `Canceled · closes 24 Jan 2027` · `Export backup in Shop settings`

**Built in CHIGA-D-156 (2026-12-25).** The six states, the transition table,
the shop gate, `POST /internal/platform/lifecycle`,
`GET /api/v1/tenants/:tenant/status`, the shop strip and the platform actions
(role-gated, two-operator approval for suspend and cancel) are shipped. Until
BO-05, `POST /api/v1/ops/tenants/:tenant/grace` is the platform's way into
grace and `restrict` is a platform click after it; the bill-driven cron,
`amountLabel`, the reminder mails and an automatic `closed` at `closeOn` are
not built yet.

### 5.3 Shop queries

A shop query is an append-only platform record, numbered `SC-0001` — one
question the shop asked, and the ledger of how the operator answered it.

| Field | Values |
| --- | --- |
| `caseNo` | `SC-0001` sequential |
| `tenant` | Registered shop (`Query · shop required`, `Query · shop not found`) |
| `subject` | ≤ 120 characters (`Query · subject required`) |
| `category` | `Access`, `Setup`, `Books`, `Shop bills`, `Telemetry`, `Rider`, `Recall`, `Data`, `Other` |
| `priority` | `Urgent`, `High`, `Normal`, `Low` — shown as `Urgency` |
| `state` | `Open`, `Waiting` (on the shop), `Resolved`, `Closed` |
| `assignee` | Operator login (defaults to the creator) |
| `resolution` | `Answered`, `Guidance`, `Fixed`, `Duplicate`, `Withdrawn` — required to resolve |
| `linkedIncident` | Optional `INC-0001` |
| Times | `openedAt`, `firstResponseAt`, `firstResponseDueAt`, `resolvedAt`, `closedAt`, `reopenedCount`, `dueAt` |

```mermaid
stateDiagram-v2
    [*] --> Open
    Open --> Waiting: Reply to shop
    Waiting --> Open: Shop message recorded
    Open --> Resolved: Resolve (resolution required)
    Waiting --> Resolved: Resolve (resolution required)
    Resolved --> Closed: Close
    Resolved --> Open: Reopen
    Closed --> Open: Reopen
```

Messages are append-only `ShopQueryMessage` rows: `channel` `internal` (never
mailed) or `shop` (mailed to the owner through the branded template
`Chiga · Query update · SC-0001`, recorded as a `platform_notifications` row
with masked recipient). There is no inbound mail parsing; the operator records
the shop's answer as a `shop`-channel message. A first `shop` message sets
`firstResponseAt`; resolving sets `resolvedAt`.

Reply targets default (operator-editable in `Platform settings → Reply
targets`):

| Urgency | First reply | Resolution |
| --- | --- | --- |
| Urgent | 4 h | 24 h |
| High | 8 h | 3 d |
| Normal | 1 d | 7 d |
| Low | 3 d | 14 d |

### 5.4 Shop setup pipeline

The setup pipeline is read from shop facts — counts and states only. A new
internal read `GET /internal/onboarding` returns:

`createdAt`, `openingLocked`, `openingLockedOn`, `runsCount`, `batchesCount`,
`loadOutsCount`, `settlementsCount`, `closedDaysCount`, `firstClosedOn`,
`lastClosedOn`.

Stage (first unfinished step):

| Stage | Next step the shop takes | Fact that clears it |
| --- | --- | --- |
| `Opening` | Lock opening balances | `openingLocked` |
| `First run` | First production run and batch | `batchesCount > 0` |
| `First trip` | First load-out settled | `settlementsCount > 0` |
| `First close` | First closed day | `closedDaysCount > 0` |
| `Routine` | Close every day | all of the above |

A separate attention chip `Quiet · {n} d` shows when `lastClosedOn` is older
than 2 days. **First closed day is the time-to-value moment** — the operator
metric is median days from `createdAt` to `firstClosedOn`.

**Invite codes.** The single shared `inviteCode` in settings is joined by a
ledger of codes (`platform_invite_codes`): `code` (unambiguous alphabet,
e.g. `ASH-7K2Q`), `label`, `expiresOn`, `state` (`Unused`, `Used`, `Revoked`),
`usedByTenant`, `usedOn`. `POST /api/v1/public/onboarding` accepts either the
settings code or an unused, unexpired ledger code and marks it used with the
new tenant. An invitation is a shop relationship, so the code is issued with a
label; revoking is recorded.

**Checklist mail.** `Send checklist` sends `Chiga · Setup checklist` to the
owner: the remaining stages as a short table plus the sign-in address as
text (no link, no button — the shared no-link mail rule).

**Setup attempts (CHIGA-D-142, landed ahead of this queue).** A code request
that never opens a shop is kept for 30 days as `signup:attempt:<sha256(email)>`
in OPS KV and listed on the `Shops` screen in the `Setup attempts` panel:
masked email, trading name, code time, codes sent, state (`Waiting` while the
code is still valid, `Expired` afterwards) and the last follow-up, with a
`Send follow-up` action that mails `Chiga · Finish setup` at most once a day
per attempt. Opening the shop clears the attempt. BO-04's `Shop setup`
pipeline builds on the same record for shop stages.

### 5.5 Shop bills, payments and reminders

Plans become a catalogue: `{ code, label, amountMinor }` in GHS, edited on the
`Platform settings` screen. `defaultPlan` must be a plan code; `PUT
/ops/tenants/:tenant` refuses a plan not in the catalogue (`Shop · plan
invalid`). A plan with no amount refuses billing (`Shop bill · plan amount
required`). **Plans set the amount and support level only** — entitlements
that limit seats or telemetry machines are deferred, and no entitlement may
gate the controls listed in §3.4.

| Record | Shape |
| --- | --- |
| Shop bill `SB-0001` | `tenant`, `plan`, `label` (`Standard · January 2027`), `amountMinor`, `paidMinor`, `periodStart`, `periodEnd`, `issuedOn`, `dueOn`, `state` (`Open`, `Part paid`, `Paid`, `Void`), `issuedBy`, `voidReason` |
| Shop payment `SP-0001` | `invoiceNo`, `amountMinor`, `method` (`MoMo`, `Bank`, `Cash`), `reference`, `receivedOn`, `state` (`Recorded`, `Confirmed`, `Void`), `recordedBy`, `confirmedBy`, `note` |
| Promise | `invoiceNo`, `amountMinor`, `promisedOn`, `note`, `by`, `at` |

Rules:

- One `Open` or `Part paid` shop bill per shop at a time (`Shop bill · open
  bill exists`).
- `Issue bills` creates shop bills for active and grace shops with no open
  bill, after a preview (`Shop bill · none to issue`).
- A payment is recorded by one operator and **confirmed by another**
  (`Payment · confirm same operator`); the same operator may not confirm
  their own record. Confirming more than the balance refuses (`Payment ·
  exceeds due`). Partial payments leave the bill `Part paid`.
- A confirmed payment that clears the bill sets it `Paid` and returns
  `grace`, `restricted` or `suspended` to `active`.
- A promise extends `graceEndsOn` to `promisedOn` (`Shop bill · promise in
  past`).
- Voiding a bill or payment needs a reason (`Payment · void reason
  required`); nothing is deleted.

```mermaid
flowchart LR
    open[Open] -->|due date passes · cron| grace[Grace period]
    grace -->|payment confirmed| active[Active]
    grace -->|grace ends · Restrict shop| restricted[Restricted]
    restricted -->|payment confirmed| active
    restricted -->|restrict ends · Suspend + approval| suspended[Suspended]
    suspended -->|Resume or payment| active
```

Dunning is **reminder-only automation**: the daily cron moves an overdue shop
bill into `grace`, raises a billing alert when the grace period ends, and
sends one branded mail per bill per step — `Chiga · Shop bill · SB-0001`,
`Chiga · Payment reminder · SB-0001` (due in 3 days, due today, grace ends in
2 days), `Chiga · Payment · SP-0001`, `Chiga · Account restricted`,
`Chiga · Account suspended`, `Chiga · Account resumed`. Every send is
recorded once in `platform_notifications` (kind, bill, masked recipient,
sentAt); replay is idempotent. Restrict shop and suspend are operator actions,
not cron actions.

Billing settings: `graceDays` (default 7), `restrictDays` (default 14 after
grace), `exportWindowDays` (default 30), `paymentInstructions` (one line,
e.g. `MoMo · MTN 024 000 0000 · reference SB-0001`). No card data, no stored
payment method, no automatic debit.

### 5.6 Service issues, public status and notices

A service issue is a platform record `INC-0001`:

| Field | Values |
| --- | --- |
| `severity` | `SEV1` Critical · `SEV2` Major · `SEV3` Minor · `SEV4` Low |
| `state` | `Investigating`, `Identified`, `Monitoring`, `Resolved` |
| `title` | Public-safe, no tenant, amount or operator |
| `summary` | Internal only |
| `components` | `Sign in`, `Shop app`, `Rider handset`, `Telemetry`, `Public passport`, `Mail`, `Backup`, `Platform` |
| `affected` | `all` or a tenant list (never public) |
| `commander` | Operator login |
| `updates[]` | Append-only: `at`, `by`, `state`, `publicText`, `internalText`, `notified` |
| `postmortem` | Cause, action items (`text`, `owner`, `dueOn`, `state`), `Final` by/at |

Severity (Atlassian-style, domain examples; the screen shows the word, the record keeps the code):

| Severity | Shown as | Definition | Response | Domain examples | Notify |
| --- | --- | --- | --- | --- | --- |
| SEV1 | Critical | All shops unable to record or close; data-loss or security risk | 24/7, commander now | Sign-in down; shop data loss; wrong books on close | All shops |
| SEV2 | Major | A core function down for many shops or a safety surface | 24/7 | Day close failing; recall notices not saving; passport stale | Affected |
| SEV3 | Minor | Minor function degraded, workaround exists | Business hours | Telemetry lag; mail delayed | Affected |
| SEV4 | Low | Cosmetic or single-shop | Queued as a query | Label typo | None |

- Publishing an update with `notify` sends `Chiga · Service update · INC-0001`
  to the affected owners (all non-closed shops for `all`).
- SEV1 and SEV2 must have a `Final` postmortem before the service issue can be
  marked `Postmortem · Final` (`Service issue · postmortem required`); the
  issue itself resolves without it, the postmortem is a tracked follow-up.
- Public status: `GET /api/v1/public/status` returns `checkedAt`,
  `maintenance`, `maintenanceNotice`, `announcement`, active service issues and
  those resolved in the last 7 days — `ref`, `severity`, `state`, `title`,
  `updatedAt`, public updates only. `GET /status` renders the same as a plain
  HTML page (no script, escaped), styled like the passport page.
- Maintenance window: settings gain `maintenanceFrom` and `maintenanceTo`
  (UTC). The notice and status page show `Maintenance · 02 Jan 2027 01:00–03:00
  GMT`; the `maintenance` switch itself stays manual — no cron flips it.

### 5.7 Data rights and offboarding

The shop is the data controller for its books; the platform is controller for
the operator, shop bill, query and mail records it holds in its own right.
The platform keeps a request register, `DR-0001`:

| Field | Values |
| --- | --- |
| `kind` | `Access`, `Correction`, `Objection`, `Complaint`, `Export`, `Erasure` |
| `requester` | Name + contact |
| `onBehalfOf` | `Shop` (referred to the owner) or `Platform` (fulfilled from platform records) |
| `tenant` | Required when `Shop` |
| `receivedOn`, `dueOn` | Default `receivedOn + dataRequestDays` (30) |
| `state` | `Received`, `Verifying`, `Referred`, `Fulfilling`, `Answered`, `Closed` |
| Authority | Verification steps recorded as an event (who, how, when) |
| `outcome` | `Export delivered`, `Correction done`, `Referred to shop`, `No record`, `Withdrawn`, `Complaint answered` — required to close |

- Requests about a shop's customers, staff or books are **referred to the
  shop** (`Referred` + a shop query or mail to the owner); the platform never
  reads or edits the books to answer them.
- Platform-held requests are fulfilled from platform records only; the audit
  trail, masked notification log and operator list are the sources.
- Settings gain company details: legal name, address, DPC registration
  number, DPO email.

**Offboarding** is the cancellation checklist on the `Shop · detail` screen:

1. `Bill settled` — no open shop bill, or a voided/written-off final bill with
   a reason.
2. `Export delivered` — format 2 package date and checksum label recorded
   (`backup/export`).
3. `Owner confirmed` — date and channel recorded.
4. `Approval` — second operator approval (`tenant.cancel`).

Once all four hold, `owner` cancels → `Canceled · closes {date}`
(`closeOn = today + exportWindowDays`). The owner can reactivate before
`closeOn`; when `closeOn` passes the cron sets `closed` (shop API off,
passport kept, data retained per the shop's six retention classes). The
platform never deletes books and has no purge action.

### 5.8 Platform audit trail and access governance

A new append-only **`platform_audit`** ledger in the platform DO records every
ops mutation: `at`, `actor`, `role`, `action`, `subjectKind`, `subjectId`,
`tenant?`, `reasonCode?`, `note?`, `before?`, `after?`, `requestId`.

Actions: `operator.create`, `operator.update`, `operator.role`,
`operator.disable`, `operator.reset`, `operator.signout-all`,
`settings.update`, `mail.update`, `mail.clear`, `mail.test`, `tenant.plan`,
`tenant.rename`, `lifecycle.grace`, `lifecycle.restricted`,
`lifecycle.suspended`, `lifecycle.resumed`, `lifecycle.canceled`,
`lifecycle.closed`, `backup.import`, `backup.restore`, `backup.export`,
`case.create`, `case.assign`, `case.message`, `case.resolve`, `case.reopen`,
`billing.invoice`, `billing.invoice.void`, `billing.receipt`,
`billing.receipt.confirm`, `billing.receipt.void`, `billing.promise`,
`incident.create`, `incident.update`, `incident.resolve`,
`incident.postmortem`, `data-request.create`, `data-request.event`,
`data-request.close`, `approval.request`, `approval.decide`,
`access-review.record`, `invite.create`, `invite.revoke`, `audit.export`.

- `Audit trail` screen: filters actor, action, shop, day; columns `At`, `Actor`,
  `Role`, `Action`, `Subject`, `Reason`. Action column shows the plain name
  (`Setting changed`, `Payment recorded`, `Shop suspended`, `Query reply`,
  `Backup restored`, `Bills issued`); the ledger row keeps the dotted key.
- Access review: `Review access` on `Platform settings → Operators` records
  `access-review.record` with a snapshot of the operator list (logins, roles,
  active). `Alerts` raises `access_review_due` when no review exists in the
  last 90 days. The review never edits roles silently.
- Operator records gain `lastSeenAt` (written on sign-in) for the review list.
- Sessions keep the 12 h TTL, CSRF on mutations and `Sign out all sessions`;
  approvals are time-bound (30 min), single-use and never self-approved.

### 5.9 Shop query and service metrics

Computed from platform records — counts and durations only, never ledger
amounts:

| Metric | Formula | Source |
| --- | --- | --- |
| Open | `Open` + `Waiting` queries | `Shop queries` header |
| First reply | Average (`firstResponseAt` − `openedAt`) in hours | Shop queries |
| Resolution | Average (`resolvedAt` − `openedAt`) in hours | Shop queries |
| Replied on time | On-time resolved ÷ resolved × 100 | Shop queries |
| Reopened | Queries with `reopenedCount > 0` | Shop queries |
| Contact rate | Queries opened in 7 days ÷ active shops × 100 | Shop queries + shops |
| Time to first close | Median (`firstClosedOn` − `createdAt`) in days | Shop setup |
| Outstanding | `Open` + `Part paid` balance in GHS | Shop bills |
| Service-issue MTTR | Average (`resolvedAt` − `startedAt`) by severity | Service issues |

Each figure carries its unit (`h`, `d`, `%`, `GH¢`) and a `Check` line where a
partition exists, e.g. `Check · 3 Open + 1 Waiting = 4 queries`.

### 5.10 Platform settings model (configs)

Today every platform setting is one mutable blob: `PlatformSettingsRecord` at
OPS KV `ops:platform:settings`, saved by a read-modify-write section form that
keeps only the last `updatedAt` and `updatedBy`. That does not match the
standard the shop side already holds (`configuration_settings` is
effective-dated; corrections are new rows with a reason), and BO-02…BO-07
would add a dozen more fields to the same blob.

Platform settings become **append-only, effective-dated versions** in the
platform DO table `platform_setting_versions`:

| Column | Meaning |
| --- | --- |
| `key` | Dotted key, e.g. `onboarding.mode`, `plans.catalogue`, `billing.graceDays` |
| `value_json` | Value in the key's schema |
| `effective_from` | UTC date from which the value applies; default today |
| `recorded_at`, `recorded_by` | When and by which operator the version was appended |
| `reason` | Required for a correction (same key and date) and for a non-today or past `effective_from` |

- **Read at a date.** `GET /api/v1/ops/settings[?as_of=yyyy-MM-dd]` returns
  the value in force on that date for every key: the latest recorded row per
  key with `effective_from` ≤ the date. An auditor or a postmortem can ask
  what the grace period or reply target was on the day of a service issue.
- **Append, never edit.** A section save (`PUT /api/v1/ops/settings`) or a
  single key (`PUT /api/v1/ops/settings/:key`) appends one row per changed
  key. Same key and same `effective_from` appends a superseding row and
  requires a `reason` — the earlier row stays in history (no silent edits). An
  `effective_from` earlier than an existing row for that key refuses
  `422 Settings · effective date invalid`. Nothing deletes a version.
- **Schema per key.** Each key has one schema — enum (`onboarding.mode`), plan
  catalogue (`plans.catalogue`: `[{ code, label, amountMinor }]`, codes
  unique, `defaultPlan` must be in the catalogue), bounded integers
  (`billing.graceDays` 0–90 and so on), dates, bounded one-line text.
  Refusals `Settings · key invalid`, `Settings · value invalid`,
  `Settings · effective date invalid`, `Settings · reason required`,
  `Settings · not saved`.
- **Secrets stay out.** The mail provider key remains write-only at
  `ops:mail:settings` (CHIGA-D-136) and never appears in a version read; only
  the non-secret sender is versioned here.
- **Ownership by role** (§5.1):

| Key group | Keys | Write capability |
| --- | --- | --- |
| `onboarding` | `mode`, `inviteCode`, `defaultPlan` | `owner` |
| `plans` | `catalogue` | `owner` |
| `billing` | `graceDays`, `restrictDays`, `exportWindowDays`, `paymentInstructions` | `billing`, `owner` |
| `support` | `sla` (per urgency), `waitingDays`, `onboardingQuietDays` | `owner` |
| `mail` | `from` | `owner` |
| `monitoring` | `tlsHost`, `tlsExpiresOn` | `engineer`, `owner` |
| `notice` | `maintenance`, `maintenanceNotice`, `announcement`, `maintenanceFrom`, `maintenanceTo` | `owner` |
| `company` | `legalName`, `legalAddress`, `dpcRegistration`, `dpoEmail` | `owner` |
| `data-protection` | `dataRequestDays` | `owner` |

- **Audit and history.** Every appended version also writes one
  `platform_audit` row (`settings.update`, subject `setting:<key>`, before,
  after, reason, `effectiveFrom`); `GET /api/v1/ops/settings/history?key=`
  lists the versions of one key for the `Platform settings` screen and the
  `Audit trail` screen is the cross-key view. Each settings section shows
  `Changed · {date} · {by}` from the latest version.
- **Migration.** The first platform read after BO-01 copies the stored
  `ops:platform:settings` record into versions at `effective_from` of the
  stored `updatedAt` (or the deploy date when blank), recorded as `system`,
  and retires the blob; old values keep working with no operator action.
- `maintenance` remains an immediate switch: its version is appended with
  `effective_from` today and no future date is accepted
  (`Settings · effective date invalid`), so a scheduled window can never
  freeze the shops on its own (§3.9).

### 5.11 Due list (derived work queue)

The back office's first screen is one due list, not five lists. A due item is
a **projection** of a record the operator already owns — a shop query without
a first reply, an approval waiting, a shop bill in grace, a payment awaiting a
second operator, a quiet shop in setup, a setup attempt waiting on the shop, a
data-rights request coming due, a postmortem due, an overdue access review.
The due list stores nothing of its own: acting on an item posts the action on
the record it points to, and the item disappears in the same read that changes
the record. It cannot drift from the ledgers and cannot delete anything.

| Due item | Source record | Due | Action |
| --- | --- | --- | --- |
| `query.firstReply` | query `Open` without `firstResponseAt` | `firstResponseDueAt` | `Reply to shop` |
| `query.resolve` | query `Open` / `Waiting` | `dueAt` | `Resolve` |
| `query.waiting` | query `Waiting` past `support.waitingDays` (default 3) | last shop mail + 3 d | `Reopen` |
| `approval.decide` | `AP-0001 Pending`, not requested by the caller | `expiresAt` | `Approve` |
| `bill.due` | `Open` / `Part paid` shop bill due within 3 d or past | `dueOn` | `Record payment` |
| `bill.paymentConfirm` | shop payment `SP-0001` `Recorded` by another operator | recorded + 1 d | `Confirm payment` |
| `bill.graceEnds` | `grace` shop, `graceEndsOn` within 3 d or past | `graceEndsOn` | `Restrict shop` |
| `bill.suspend` | `restricted` shop past `restrictEndsOn` | `restrictEndsOn` | `Request suspension` |
| `setup.quiet` | shop before `Routine`, `lastClosedOn` older than `onboardingQuietDays` (default 2) | last close + 2 d | `Send checklist` |
| `setup.attempt` | setup attempt (CHIGA-D-142), never followed up or followed up over a day ago | `lastCodeAt + 1 d` | `Send follow-up` |
| `dataRights.due` | request not `Closed`, `dueOn` within 7 d or past | `dueOn` | `Open request` |
| `issue.postmortem` | `SEV1` / `SEV2` resolved, postmortem not `Final` | `resolvedAt + 3 d` | `Write postmortem` |
| `routine.bills` | first of the month: active/grace shops without an open bill | month start + 1 d | `Issue bills` |
| `routine.accessReview` | last `access-review.record` in the audit trail older than 90 d | last review + 90 d | `Review access` |
| `routine.setupReview` | open setup attempts older than 1 d with no follow-up | `lastCodeAt + 1 d` | `Send follow-up` |

- **Roles filter the due list.** Every kind carries the capability that can
  act on it (§5.1); the read returns only the kinds the caller's role holds, so
  `support` sees queries, setup and setup attempts, `billing` sees bills,
  payments, grace and suspension requests, `engineer` sees postmortems, and
  `owner` sees all. The `owner`-only kinds (`approval.decide`,
  `routine.accessReview`) never leak to other roles.
- **Routines are derived too.** The last occurrence of a routine is the latest
  matching `platform_audit` row (`billing.invoice`, `access-review.record`);
  no separate schedule table until a routine needs one.
- **Read shape.** `GET /api/v1/ops/tasks` →
  `OpsTaskListResponse { asOf, overdue, today, later, routine, tasks[] }`; a
  row is `{ kind, ref, tenant, title, dueAt, stateLabel, priority, capability,
  actionLabel, actionPath }`. `stateLabel` is `Overdue`, `Today` or `Later`;
  `priority` is `Urgent`, `High`, `Normal` or `Low` (inherited from the query
  or bill) and drives the `Urgency` column; `routine` drives the `Recurring`
  stat. The read carries no shop ledger amount, cost, customer or rider.
- **No stale item.** `approval.decide` for a decided approval, a payment
  already confirmed, a query already resolved or a paid bill never appear:
  the projection reads the record state. Acting twice answers the record's own
  refusal (`Approval · already decided`, `Payment · confirm same operator`,
  `Query · closed`).
- **Empty state.** `Nothing due` with the four counts `0`; a read failure
  answers `503 Due list · unreadable` and leaves each screen's own list
  working.

---

## 6. Screens

Platform rail becomes four groups (the rail already supports `groups`):

```
Desk         Due list
Shops        Shops · Shop setup · Shop bills · Shop queries
Operations   Service issues · Alerts · Errors · Health · Telemetry · Verification · Backup
Platform     Audit trail · Data rights · Mail · Platform settings
```

The rail badge reads `BACK OFFICE` over `Chiga operator`. `Due list` is the
first platform rail item and the default platform screen after sign-in; every
screen stays reachable by rail item and by a due item's `actionPath`.

**Screen labels are the trade's words.** A water shop is a `shop`, never a
"tenant"; the bill the platform sends it is a `shop bill`; its question is a
`shop query`; an outage is a `service issue`; a date that needs a person is a
`due item`. Route paths, table names, JSON keys and record-number prefixes
keep the code spelling so nothing churns for a label:

| Screen label | Record / route | Number |
| --- | --- | --- |
| `Due list` | derived from open records (`GET /api/v1/ops/tasks`), nothing stored | — |
| `Shops`, `Shop · detail` | tenant directory (`TenantAdminResponse`, `/api/v1/ops/tenants`) | shop code |
| `Shop setup` | `/api/v1/ops/onboarding`, `platform_invite_codes` | invite `ASH-7K2Q` |
| `Shop bills` | `platform_invoices`, `platform_receipts`, `platform_promises` | shop bill `SB-0001`, shop payment `SP-0001` |
| `Shop queries` | `platform_cases`, `platform_case_messages` | `SC-0001` |
| `Service issues` | `platform_incidents`, `platform_incident_updates`, `platform_postmortems` | `INC-0001` |
| `Data rights` | `platform_data_requests`, `platform_data_request_events` | `DR-0001` |
| `Audit trail` | `platform_audit` | — |
| `Platform settings` | `platform_setting_versions`, `ops:mail:settings` | — |
| `Setup attempts` | `signup:attempt:<sha256>` in OPS KV (CHIGA-D-142) | masked address |

Where a legacy screen label still says `Tenants` (the shipped screen and the
shipped `Tenant · suspended` refusal), BO-02 renames it with the shop-state
work; the `Setup attempts` panel already ships under its domain name.

**Design frames.** `designs/backoffice/chiga-backoffice.figcraft` (built by
`designs/backoffice/build.py`, renders in `designs/backoffice/renders/`,
CHIGA-D-143) draws the screens of this section: `01 · Due list`, `02 · Shops`
(with the `Setup attempts` panel), `03 · Shop · detail`, `04 · Shop bills`,
`05 · Shop queries`, `06 · Platform settings · effective dating`,
`07 · Shop setup`, `08 · Audit trail` and `09 · Status · public` — 1448-wide
platform screens over the 232 px rail from the `app.css` tokens, and the
760-wide plain public status page. `Service issues` and `Data rights` have
specs here but no frame yet.

Every new screen follows the shell rules: panel headings are nouns; states are
one word (`Open`, `Active`, `Paid`); numbers carry units and denominators
(`2 Open + 1 Part paid`, `1 overdue`); empty states are nouns (`No queries`,
`No shop bills`, `No service issues`); only buttons are imperatives; one
concept carries one name across every screen; no sentence copy; the copy audit
applies to every literal.

### 6.1 `Shops` (register and detail)

Register columns: `Trading name`, `Shop code`, `Plan`, `State`, `Last close`,
`Owner`. Filters: `All`, `Active`, `Suspended`, growing with the shop states
(`Grace`, `Restricted`, `Canceled`). Foot check:
`Check · 2 Active + 1 Suspended = 3 shops`. Search placeholder
`Search shop, code or plan`; panel note `Suspended · every shop sign-in
refused · no shop data deleted`. The `Setup attempts` panel sits under the
register (§5.4, CHIGA-D-142).

Detail sections (all reads are counts and states — no ledger rows):

- `Shop` — trading name, shop code, owner name and email, plan, opened date.
- `Shop state` — state label (`Active · since 01 Dec 2026`), reason, bill;
  actions `Restrict`, `Request suspension`, `Cancel`, `Resume`; approval
  reference when pending. Note: `Writes refused in Restricted and Suspended ·
  reads and export stay`.
- `Shop setup` — stage, last close, closed days; `Open shop setup`.
- `Shop bills` — bill, amount, due; `Open shop bills`.
- `Shop queries` — open count, last query; `New query`.
- `Health` — health, alerts, verification, backup state (`Healthy`,
  `1 open`, `Verified`); `Open verification`.
- `Audit trail · this shop` — append-only shop-state events and platform
  audit rows for this shop (`22 Dec 2026 · Payment SP-0002 recorded ·
  billing@chiga.local`).

### 6.2 `Shop setup`

Header stats: `Opening 2` · `First run 1` · `First trip 1` · `Routine 3`.
Checks: `Check · 2 Opening + 1 First run + 3 Routine = 6 shops`.
Tabs: `All`, `Opening`, `First run`, `First trip`, `First close`, `Routine`.
Columns: `Shop`, `Stage`, `Days`, `Last close`, `Owner`, `Next step`,
`Actions` (`Open`). Note: `Quiet · 2 d when the last close is older than two
days`. Actions: `Send checklist`, `New query`, `Open shop setup`.
`Invite codes` panel: `Code`, `Label`, `Expires`, `State`, `Used by`;
`New invite code` (label, expiry), `Revoke`.

### 6.3 `Shop bills`

Header stats: `Outstanding GH¢ 1,200.00` (`2 Open + 1 Part paid`) ·
`Grace period 1` (`GH¢ 600.00`) · `Received · Dec GH¢ 900.00`
(`2 payments`) · `Payments to confirm 1` (`recorded by another operator`).
Checks: `Check · 450.00 + 150.00 + 600.00 = 1,200.00 outstanding` and
`Check · 1 Grace + 0 Restricted · GH¢ 600.00`.
Sections:

- `Due and overdue` — `Bill`, `Shop`, `Plan`, `Amount`, `Due`, `State`,
  action `Record payment`. Note: `One open or part paid bill per shop`.
- `Grace period` — `Shop`, `Bill`, `Amount`, `Grace ends`, `Promise`,
  actions `Promise`, `Restrict shop`. Note: `Restrict shop after grace ends ·
  suspension needs an approval`.
- `Payments` — `Payment`, `Bill`, `Shop`, `Method`, `Reference`, `Amount`,
  `State`, actions `Confirm payment`, `Void`. Note: `Recorded by one operator
  · confirmed by another`.
- `Issue bills` — preview list, `Issue bills` button.
- `Request suspension` — appears when a restricted shop passes
  `restrictEndsOn`; opens an approval request.

### 6.4 `Shop queries`

Header stats: `Open 4` (`3 Open + 1 Waiting`) · `First reply 2.4 h`
(`average · 7 days`) · `Replied on time 92%` (`11 on time · 1 overdue`) ·
`Reopened 1` (`7 days`); foot `Check · 3 Open + 1 Waiting = 4 queries`.
Filters: state, urgency, category, assignee; search by query no, shop,
subject.
List columns: `Query`, `Shop`, `Category`, `Urgency`, `Assignee`, `Due`,
`State`. Note: `Internal notes never leave the platform · shop replies are
mailed`.
Detail: subject, shop link, category, urgency, assignee, due, linked service
issue; message timeline with `Internal` and `Shop` chips; `Reply to shop`
(text + send), `Internal note`, `Assign`, `Urgency`, `Resolve` (resolution
required), `Reopen`, `Link service issue`. Empty: `No queries`.

### 6.5 `Service issues`

Header: `Open 1` · `Major 1` · `Resolved 7 d 4`; check
`Check · 1 Critical + 2 Major = 3 open`.
List columns: `Service issue`, `Severity`, `State`, `Title`, `Commander`,
`Started`, `Updated`.
Detail: title, severity, state, components, affected count, commander, start;
append-only update timeline (public text + internal text + `Notified` chip);
`Publish update` (state, public text, internal text, `Notify owners`),
`Resolve`, `Postmortem` (cause, action items, `Finalise`). Empty:
`No service issues`.

### 6.6 `Data rights`

Header: `Open 2` · `Due 7 d 1`; check `Check · 1 Received + 1 Verifying = 2
open`.
List columns: `Request`, `Kind`, `Requester`, `On behalf of`, `Shop`,
`Received`, `Due`, `State`.
Detail: authority events, state timeline, outcome, `Request referral` (shop
controller), `Record outcome`, `Close`. Empty: `No requests`.

### 6.7 `Audit trail`

Filters: `Actor`, `Action`, `Shop`, `Day`. Columns: `At`, `Actor`, `Role`,
`Action`, `Subject`, `Reason`; the action column reads plain
(`Setting changed`, `Payment recorded`, `Shop suspended`, `Query reply`,
`Backup restored`, `Bills issued`). Read-only; `Export CSV` records
`audit.export`. Empty: `No rows`.

### 6.8 `Platform settings` (extended)

- `Operators` — role column and `Role` select, `Active`, `Last sign-in`,
  `Review access`, `Review due` chip.
- `Plans` — code, label, monthly amount (GHS) rows; `Save plans`.
- `Shop bills` — grace days, restrict days, export window days, payment
  instructions line; `Add reason`, `Effective dating`, `Save changes`.
- `Reply targets` — first reply, resolution and waiting days per urgency
  (`Urgent`, `High`, `Normal`, `Low`); setup quiet days.
- `Data protection` — legal name, address, DPC registration number, DPO
  email, data request days.
- `Notice` — existing checkbox and lines plus window `From` / `To` (UTC).
  Note: `Immediate switch · no future-dated maintenance`.

Each section shows `Changed · {date} · {by}` and opens its `Effective dating`
panel in §5.10.

### 6.9 `Backup` (extended)

A restore or import asks for an approval reference. The `Restore check` card
shows `Approval AP-0001 · Approved by {login} · 14:02` before the action is
enabled; without a matching approved reference the action answers
`422 Approval · required`. Existing target-empty, format 2, checksum and
retention gates are unchanged.

### 6.10 Public `/status`

Plain HTML like `/passport/...`: `Chiga`, `Status`, `Checked {datetime}`,
`Maintenance` line when set (`Maintenance · 02 Jan 2027 01:00–03:00 GMT`),
active service issues (`Major · Monitoring · {title}` with public updates),
recently resolved (`Resolved 21 Dec 2026 16:40 · Minor`), footer
`Chiga · shop bookkeeping · status`. No script, no shop name, no amount, no
operator name.

### 6.11 `Due list` (work queue)

Header stats: `Overdue 2` (`past due`), `Today 3` (`due by 18:00`),
`Next 7 days 4` (`this week`), `Recurring 1` (`month start`); foot
`Check · 1 overdue + 3 today + 1 later = 5 due`.
Filter chips by kind group: `All 9`, `Queries 3`, `Bills 4`, `Setup 1`,
`Access review 1`.
Columns: `Record`, `Shop`, `Due`, `State`, `Urgency`, `Actions` — the action
button carries the due item's `actionLabel` and opens `actionPath` (or posts
the single-step action, such as `Send follow-up` on a setup attempt). The
record column reads `<subject> · <ref>` (`Shop reply · SC-0003`,
`Payment confirm · SP-0002`, `Grace period · SB-0004`,
`Setup follow-up · a***@adomnsuo.gh`, `Postmortem · INC-0002`). States
`Overdue` (warning), `Today`, `Later`; urgency as text or chip; empty state
`Nothing due`; a failed read shows `Due list · unreadable` with `Retry`.

---

## 7. Data and API

### 7.1 New platform Durable Object

A singleton `PLATFORM` Durable Object (binding `PLATFORM`, name `platform`)
holds the operational ledgers; SharpFlare DO + SQLite migrations like the
tenant DO, append-only tables with no-update/no-delete triggers:

| Table | Holds |
| --- | --- |
| `platform_audit` | Append-only audit trail ledger |
| `platform_setting_versions` | Append-only effective-dated config versions (§5.10) |
| `platform_cases`, `platform_case_messages` | Shop query row + append-only message ledger |
| `platform_invoices`, `platform_receipts`, `platform_promises` | Shop bills and payments ledger |
| `platform_incidents`, `platform_incident_updates`, `platform_postmortems` | Service-issue ledger |
| `platform_lifecycle_events` | Shop-state transition ledger |
| `platform_data_requests`, `platform_data_request_events` | Data-rights request register |
| `platform_approvals` | Sensitive-action approvals |
| `platform_access_reviews` | Access review snapshots |
| `platform_invite_codes` | Shop setup invite ledger |
| `platform_notifications` | Masked send log (kind, ref, tenant, masked to, at, ok) |

OPS KV keeps what it already holds: sessions (`platform:session:<sha256>`),
operators (`platform:operator:<login>`, now with `role`), mail settings
(`ops:mail:settings`), shop registration (`ops:tenant:<tenant>`),
verification (`ops:verification:<tenant>`), sign-up codes, setup attempts
(CHIGA-D-142) and the dev mail sink. `ops:platform:settings` is read
once during BO-01 and retired into `platform_setting_versions` (§5.10).

### 7.2 Platform settings versions (`platform_setting_versions`)

```sql
platform_setting_versions(
  id INTEGER PRIMARY KEY,
  key TEXT NOT NULL,              -- onboarding.mode, plans.catalogue, billing.graceDays …
  value_json TEXT NOT NULL,
  effective_from TEXT NOT NULL,   -- yyyy-MM-dd (UTC)
  recorded_at TEXT NOT NULL,
  recorded_by TEXT NOT NULL,
  reason TEXT NOT NULL DEFAULT '')
-- index (key, effective_from, id); no-update/no-delete triggers.
```

Read: latest row per key with `effective_from <= as_of` (ties resolved by the
latest `id`). Write: append. Keys: `onboarding.mode`, `onboarding.inviteCode`,
`onboarding.defaultPlan`, `plans.catalogue`, `billing.graceDays`,
`billing.restrictDays`, `billing.exportWindowDays`,
`billing.paymentInstructions`, `support.sla`, `support.waitingDays`,
`support.onboardingQuietDays`, `mail.from`, `monitoring.tlsHost`,
`monitoring.tlsExpiresOn`, `notice.maintenance`,
`notice.maintenanceNotice`, `notice.announcement`, `notice.maintenanceFrom`,
`notice.maintenanceTo`, `company.legalName`, `company.legalAddress`,
`company.dpcRegistration`, `company.dpoEmail`,
`data-protection.dataRequestDays`.

`PlatformSettingsResponse` keeps its current fields (resolved values) and
gains `asOf` and `changed[]` (`{ key, effectiveFrom, recordedAt, recordedBy }`
for the latest version of every key); `PlatformSettingsRequest` stays
all-optional so each section form keeps saving only what it edits, and the
server appends one version per changed key. `GET /api/v1/ops/settings` keeps
returning the resolved values so existing reads (the onboarding policy, the
TLS health fallback, the maintenance guard) need no change.

### 7.3 Shop meta and internal endpoints

New meta keys: `tenant.lifecycle`, `tenant.lifecycle.since`,
`tenant.lifecycle.reason`, `tenant.lifecycle.invoice`,
`tenant.lifecycle.grace_ends`, `tenant.lifecycle.close_on`,
`tenant.lifecycle.restricted_on`, `tenant.lifecycle.canceled_on`,
`tenant.created_at`, `tenant.owner.user_id`. Written at shop setup:
`created_at`, owner user id. `tenant.suspended` mirrors
`lifecycle == suspended`.

- `GET /internal/platform/tenant` response gains `lifecycle`,
  `lifecycleLabel`, `lifecycleSince`, `createdAt`, `ownerName`, `ownerEmail`
  (verified address from `access.email.<ownerId>`).
- `POST /internal/platform/lifecycle` — body `{ lifecycle, reasonCode,
  invoiceNo?, graceEndsOn?, closeOn?, actor, note? }`; validates the transition
  table, writes meta, appends the shop `audit_trail` row (`Platform admin`,
  `Shop state`, reason), returns the admin record.
- `GET /internal/onboarding` — stage facts (`createdAt`, `openingLocked`,
  `openingLockedOn`, counts, `firstClosedOn`, `lastClosedOn`). No amounts.
- `GET /internal/status` — signed-in shop read backing
  `GET /api/v1/tenants/:tenant/status`.

### 7.4 Routes

Every `/api/v1/ops/*` mutation writes one `platform_audit` row. Capability
checked after the platform session and CSRF; refusal `403 Access · not
permitted`. Path segments keep the code spelling (`cases`, `billing`,
`invoices`, `receipts`, `incidents`, `data-requests`, `settings`); the screens
they back are `Shop queries`, `Shop bills`, `Service issues`, `Data rights`
and `Platform settings`.

| Method | Path | Capability |
| --- | --- | --- |
| GET | `/api/v1/ops/audit` | `audit:read` |
| GET | `/api/v1/ops/tasks` | any operator (filtered by capability, §5.11) |
| GET | `/api/v1/ops/settings[?as_of=]` | `settings:read` (resolved values, §5.10) |
| PUT | `/api/v1/ops/settings/:key` | the key group's capability (§5.10) |
| GET | `/api/v1/ops/settings/history?key=` | `settings:read` |
| GET | `/api/v1/ops/onboarding` | `cases:read` |
| POST | `/api/v1/ops/onboarding/:tenant/checklist` | `onboarding:write` |
| GET/POST | `/api/v1/ops/invite-codes` | read any; create `onboarding:write` |
| POST | `/api/v1/ops/invite-codes/:code/revoke` | `onboarding:write` |
| GET/POST | `/api/v1/ops/cases` | read any; create `cases:write` |
| GET | `/api/v1/ops/cases/:caseNo` | `cases:read` |
| POST | `/api/v1/ops/cases/:caseNo/messages` | `cases:write` |
| POST | `/api/v1/ops/cases/:caseNo/assign\|priority\|resolve\|reopen\|link-incident` | `cases:write` |
| GET | `/api/v1/ops/billing` | `billing:read` |
| POST | `/api/v1/ops/billing/invoices` | `billing:write` |
| POST | `/api/v1/ops/billing/invoices/:invoiceNo/void` | `billing:write` |
| POST | `/api/v1/ops/billing/invoices/:invoiceNo/receipts` | `billing:write` |
| POST | `/api/v1/ops/billing/receipts/:receiptNo/confirm` | `billing:write` (different login) |
| POST | `/api/v1/ops/billing/receipts/:receiptNo/void` | `billing:write` |
| POST | `/api/v1/ops/billing/invoices/:invoiceNo/promises` | `billing:write` |
| POST | `/api/v1/ops/billing/tenants/:tenant/restrict` | `billing:write` |
| GET/POST | `/api/v1/ops/incidents` | read any; write `incidents:write` |
| GET | `/api/v1/ops/incidents/:incidentNo` | `incidents:read` |
| POST | `/api/v1/ops/incidents/:incidentNo/updates` | `incidents:write` |
| POST | `/api/v1/ops/incidents/:incidentNo/resolve` | `incidents:write` |
| POST | `/api/v1/ops/incidents/:incidentNo/postmortem` | `incidents:write` |
| GET/POST | `/api/v1/ops/data-requests` | `data-requests:read/write` |
| GET | `/api/v1/ops/data-requests/:requestNo` | `data-requests:read` |
| POST | `/api/v1/ops/data-requests/:requestNo/events` | `data-requests:write` |
| POST | `/api/v1/ops/approvals` | any operator |
| POST | `/api/v1/ops/approvals/:approvalNo/decide` | `approvals:decide` |
| POST | `/api/v1/ops/access-reviews` | `owner` |
| POST | `/api/v1/ops/tenants/:tenant/restrict\|resume\|cancel\|close` | `billing:write` (restrict); `owner` others |
| POST | `/api/v1/ops/tenants/:tenant/suspend` | `owner` + approval |
| POST | `/api/v1/ops/backup/:tenant/import`, `/api/v1/tenants/:tenant/restore` | `engineer:write` + approval |
| GET | `/api/v1/public/status` | public |
| GET | `/status` | public HTML |

Existing routes and their responses stay; `GET /api/v1/ops/operators` rows
gain `role`, `lastSeenAt`, `PlatformOperatorRequest` accepts `role`
(`Operator · role invalid`), and disabling or demoting the last active owner
refuses `422 Operator · last owner`.

### 7.5 Mail templates

All use the shared `AccessMail.Layout` (tables, inline CSS, hidden preheader,
code/detail block, footnotes, footer; no image, link or button; escaped
dynamic text):

| Subject | Detail rows | Sent when |
| --- | --- | --- |
| `Chiga · Query update · SC-0001` | `Shop`, `Query`, `Update` | `Reply to shop` |
| `Chiga · Setup checklist` | `Shop`, `Owner`, `Next step` | `Send checklist` |
| `Chiga · Shop bill · SB-0001` | `Bill`, `Period`, `Amount`, `Due` | Shop bill issued |
| `Chiga · Payment reminder · SB-0001` | `Bill`, `Amount`, `Due`, `Payment` | Due −3 d, due day, grace end −2 d |
| `Chiga · Payment · SP-0001` | `Payment`, `Bill`, `Amount`, `Method`, `Reference` | Payment confirmed |
| `Chiga · Account restricted` | `Shop`, `Bill`, `Payment` | Shop state → restricted |
| `Chiga · Account suspended` | `Shop`, `Bill`, `Reason` | Shop state → suspended |
| `Chiga · Account resumed` | `Shop`, `Plan` | Shop state → active |
| `Chiga · Service update · INC-0001` | `Service issue`, `Severity`, `State`, `Update` | Service-issue update with notify |

Subjects never carry amounts or codes. The recipient is the verified owner
email; the masked address is stored in `platform_notifications`.

### 7.6 Refusals

`Access · not permitted`, `Operator · role invalid`, `Operator · last owner`,
`Query · unreadable`, `Query · shop required`, `Query · shop not found`,
`Query · subject required`, `Query · category invalid`, `Query · urgency
invalid`, `Query · resolution required`, `Query · closed`, `Query · not found`,
`Query · not saved`, `Shop bill · unreadable`, `Shop bill · plan amount
required`, `Shop bill · open bill exists`, `Shop bill · none to issue`,
`Shop bill · not found`, `Shop bill · not open`, `Payment · exceeds due`,
`Payment · confirm same operator`, `Payment · not recorded`, `Payment · void
reason required`, `Shop bill · promise in past`, `Shop bill · not saved`,
`Shop state · reason required`, `Shop state · transition refused`, `Shop state
· already in state`, `Shop state · approval required`, `Service issue ·
severity invalid`, `Service issue · title required`, `Service issue · update
required`, `Service issue · postmortem required`, `Service issue · not found`,
`Data rights · kind invalid`, `Data rights · requester required`, `Data rights
· outcome required`, `Data rights · not found`, `Approval · required`,
`Approval · self approval`, `Approval · expired`, `Approval · already
decided`, `Approval · not found`, `Invite · code required`, `Invite ·
exists`, `Invite · not found`, `Invite · used`, `Shop · state reason
required`, `Shop · plan invalid`, `Shop · not found`, `Shop · restricted`,
`Shop · suspended`, `Shop · canceled`, `Shop · closed`, `Status ·
unreadable`.

The shipped `Tenant · suspended` gate refusal becomes `Shop · suspended` in
BO-02 together with its gate change, tests and smokes.

### 7.7 Check lines

`Check · 3 Open + 1 Waiting = 4 queries` · `Check · 2 on time + 1 overdue = 3
resolved` · `Check · 2 Opening + 1 First run + 3 Routine = 6 shops` ·
`Check · 450.00 + 150.00 + 600.00 = 1,200.00 outstanding` ·
`Check · 1 Grace + 0 Restricted · GH¢ 600.00` · `Check · 1 Critical + 2 Major
= 3 open` · `Check · 1 Received + 1 Verifying = 2 open` ·
`Check · 1 Approved + 1 Pending = 2 approvals` · `Check · 1 overdue + 3 today
+ 1 later = 5 due`.

---

## 8. Build queue

Full job sheets (trigger, evidence, permitted actions, success command,
failure hand-off, never) are in `docs/product/build-plan.md` under the
back-office operations queue. Order and dependencies:

| Row | Slice | Depends on | New rail item / surface |
| --- | --- | --- | --- |
| BO-01 | Operator roles, platform audit trail, sensitive-action approvals, settings versions | — | `Audit trail`; `Platform settings` sections + history |
| BO-02 | Shop states (lifecycle) and the shop register | BO-01 | `Shops` detail; shop status strip |
| BO-03 | Shop queries and metrics | BO-01 | `Shop queries` |
| BO-04 | Shop setup pipeline, invite codes, checklist mail | BO-01 | `Shop setup` |
| BO-05 | Shop bills, payments and reminders | BO-02 | `Shop bills` |
| BO-06 | Service issues, public status and notices | BO-01 | `Service issues`; `/status` |
| BO-07 | Data rights and offboarding | BO-02, BO-05 | `Data rights` |
| BO-08 | Access review, metrics and back-office runbook | BO-01…BO-07 | `Alerts`; runbook |
| BO-09 | Due list and recurring items | BO-01…BO-07 | `Due list`; `Desk` rail group |

Each slice closes with its own checks: xUnit, jsdom `tests/ui`, UI contract
(`scripts/ui-contract.py`), copy audit (`scripts/copy-audit.py`), a runtime
smoke under `npx wrangler dev`, `worker-contract.md`, `production-runbook.md`
and a `CHIGA-D-###` entry. The deployment gates are the `ci.sh all` list; the
jsdom `tests/ui` suite, the UI contract audit and the copy audit are local
gates since CHIGA-D-146 and CHIGA-D-119 (`sh scripts/ci.sh ui`, `copy`).

---

## 9. Gate BO-G0 — design acceptance

**Status: partly accepted (2026-12-25).** The operator directed that platform
access manage tenants across the six shop states; that accepts item 3 (the six
shop states and the gate change) and the parts of item 2 the states need —
operator roles and the capability map, two-operator approval for suspend and
cancel, the platform audit ledger and the `PLATFORM` Durable Object (X-1…X-4).
Built as CHIGA-D-156 (BO-02 plus the BO-01 roles/approvals/audit slice); the
decision log records the deviations (shop bills, the `grace` cron and settings
versions stay queued). Items 1, 4 and 5 (the remaining refusals, the settings
model and due list, the rest of the BO-01…BO-09 queue) remain pending.

The gate passes when the operator approves:

1. The ten domain refusals (§3) — in particular, no impersonation, no ledger
   access from the platform, no paywalled controls, no automatic
   write-freeze, no card vault, and the public passport staying live while
   suspended or restricted.
2. The four operator roles and the capability map (§5.1), with two-operator
   approval for suspend, cancel, restore and import.
3. The six shop states (§5.2) and the change to the suspension gate:
   writes refused, reads and export kept, public passport kept.
4. The settings model (§5.10) — append-only effective-dated versions with
   role ownership — and the derived due list (§5.11) as the first platform
   screen.
5. The queue BO-01…BO-09 (§8) and its order.

Exceptions to record if accepted:

- **X-1** — existing `403 Tenant · suspended` currently refuses every tenant
  route including the public passport; BO-02 changes it to writes-only
  refusal, renames it `Shop · suspended` and keeps health, export, internal
  and passport open. Existing suspension tests and smokes are updated with
  the rule.
- **X-2** — a new `PLATFORM` Durable Object binding (`wrangler.jsonc`) and
  migration set; platform ledgers do not live in OPS KV.
- **X-3** — existing operator records migrate to `role: owner`; the env
  operator is `owner`.
- **X-4** — two-operator actions need a second operator login; the
  break-glass environment operator can act as the second key, documented in
  the runbook.

Go: start BO-01. No-go: revise the model here first; no code changes until
`BO-G0` is accepted.

---

## Sources

- Investopedia — *Front Office: Definition and Duties*:
  https://www.investopedia.com/terms/f/frontoffice.asp
- HubSpot — *Customer onboarding: Strategy & best practices*:
  https://blog.hubspot.com/service/customer-onboarding
- Intercom — *Customer service metrics*:
  https://www.intercom.com/blog/customer-support-metrics/
- Stripe Docs — *How subscriptions work*:
  https://docs.stripe.com/billing/subscriptions/overview
- Stripe Docs — *Entitlements*:
  https://docs.stripe.com/billing/entitlements
- Stripe Docs — *Revenue recovery*:
  https://docs.stripe.com/billing/revenue-recovery
- Google SRE Book — *Managing incidents*:
  https://sre.google/sre-book/managing-incidents/
- Google SRE Book — *Postmortem culture: learning from failure*:
  https://sre.google/sre-book/postmortem-culture/
- Atlassian — *Understanding incident severity levels*:
  https://www.atlassian.com/incident-management/kpis/severity-levels
- Atlassian — *Incident postmortem: process & best practices*:
  https://www.atlassian.com/incident-management/postmortem
- OWASP Cheat Sheet Series — *Authorization*:
  https://cheatsheetseries.owasp.org/cheatsheets/Authorization_Cheat_Sheet.html
- OWASP Cheat Sheet Series — *Logging*:
  https://cheatsheetseries.owasp.org/cheatsheets/Logging_Cheat_Sheet.html
- Microsoft Learn — *What is Privileged Identity Management?*:
  https://learn.microsoft.com/en-us/entra/id-governance/privileged-identity-management/pim-configure
- Microsoft Learn — *Architectural considerations for a multitenant solution*:
  https://learn.microsoft.com/en-us/azure/architecture/guide/multitenant/considerations/overview
- Microsoft Learn — *Tenant lifecycle considerations in multitenant solutions*:
  https://learn.microsoft.com/en-us/azure/architecture/guide/multitenant/considerations/tenant-lifecycle
- AWS Well-Architected — *SaaS Lens*:
  https://docs.aws.amazon.com/wellarchitected/latest/saas-lens/saas-lens.html
- Ghana Data Protection Commission:
  https://dpc.gov.gh/ — Data Protection Act, 2012 (Act 843)
- Bank of Ghana — *Payment systems*: https://www.bog.gov.gh/payment-systems/
- GSMA — *Mobile Money*:
  https://www.gsma.com/solutions-and-impact/connectivity-for-good/mobile-for-development/programme/mobile-money/
- Paystack Support — *What is Paystack and how does it work?*:
  https://support.paystack.com/en/articles/2130562
- Hubtel Developer Docs: https://developers.hubtel.com/docs
