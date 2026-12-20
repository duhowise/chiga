# 21 Approvals — parity with `21 Approvals` (frame 1376)

**Frames:** `21 Approvals` (frame 1376; `designs/renders/21.png`)

**Project:** Chiga · **Slice:** W3-04 · **Scope:** design-slice plus the live
owner approvals queue and decision actions. Interactive wiring is the UI slice.

**Frame evidence:** per-frame `design.audit` + `design.assert --failOn high` on
`21 Approvals` (page `01 Owner`); PNG `designs/renders/21.png` (2896 × 2832,
scale 2) exported and inspected 2026-12-17.
**Source:** `designs/build.py` → `build.json` → `figcraft-cli run --out
designs/nsuosika.figcraft`.
**Worker evidence:** `GET /api/v1/tenants/:tenant/approvals` in
`src/Chiga.Worker/TenantDurableObject.cs` → `src/Chiga.Core/ApprovalStore.cs`;
decisions `POST .../approvals/credit/:requestNo/decision` and
`POST .../approvals/variance/:tripNo/resolve`; smoke
`node scripts/smoke-approvals.mjs`; tests `ApprovalTests`.

## Frame own words

| Section | Frame's own words |
| --- | --- |
| Head | `Approvals · 1 December 2026` · `Owner approvals · 1 December 2026` · `1 waiting · 1 approved today` |
| Banner | `Two requests` · `Held · 1 request blocks a load-out` |
| Table | columns `Request`, `Detail`, `Asked by`, `State`, `Amount`; rows `Credit override · Maame Serwaa Provisions` `13 bags · 100.00 over the limit` `Yaw Mensah · 06:40` `pending` `156.00`; `Variance · T-1201-B` `cash short against Kofi Ansah` `Kofi Ansah · 18:05` `approved 18:12` `85.00`; foot `2 requests` |
| Actions | `Approve · 13 bags` · `Decline with a reason` · `Raise the limit instead`; note `Override · 1 stop · limit 200.00 unchanged` |
| Ask card | `Request · Maame Serwaa Provisions` — `Credit limit` `200.00`, `Already on credit · 12 bags` `144.00`, `Requested now · 13 bags` `156.00`, `Limit used after` `300.00`, `Over the limit` `100.00` |
| Decline sheet | `Decline · reason codes`: `Over the limit`, `Unpaid invoice`, `Credit hold`, `Route closed`; action `Decline and notify the supervisor` |

## Verdict

| Section / field / action | Frame | Worker contract | Verdict |
| --- | --- | --- | --- |
| Approvals queue | yes | `GET /approvals` requires `Approvals.Read` / `Dispatch.CreditOverride.Read` / `Settlement.Variance.Approve`; returns `items[]` from pending/resolved `dispatch_credit_requests` and posted non-zero-variance settlements, plus `pending`, `decided`, `held`, `decidedToday` and two count checks | present (contract) |
| Credit-override row | yes | `kind: credit_override`, `reference: CR-0001`, `title: Credit override · Maame Serwaa Provisions`, `detail: 13 bags · 100.00 over the limit`, `askedBy` from creator + time, `state: pending`, `amountMinor: 15600`, limit/requested/over-limit fields | present (contract) |
| Variance row | yes | `kind: variance`, `reference: T-1201-B`, `title: Variance · T-1201-B`, `detail: cash short against Kofi Ansah`, `askedBy` from rider + settled time, `state: pending/charged/written_off/resolved`, `amountMinor` absolute variance, signed `varianceMinor` and reason | present (contract) |
| Ask card | yes | `limitMinor` 20000, `alreadyOnCreditBags` 12, `alreadyOnCreditMinor` 14400, `requestedBags` 13, `requestedMinor` 15600, `limitUsedAfterMinor` 30000, `overLimitMinor` 10000 | present (contract) |
| `Approve · 13 bags` | yes | `POST .../approvals/credit/CR-0001/decision { outcome: approve }` writes append-only `AD-0001` and projects the blocked 13 bags to cash at the stop; load-out becomes `ready`/confirmable | present (contract; interactive button UI deferred) |
| `Decline with a reason` | yes | decline requires a reason (`422 Approval · reason required`) and writes an append-only `declined` decision; the load-out still loads the 13 bags cash at the stop with limit unchanged | present (contract; interactive button UI deferred) |
| `Raise the limit instead` | yes | the design links to `42 Customers`; the credit decision does not mutate the limit (`Check · limit 200.00 unchanged` holds) | present (design link; limit edit remains customer UI slice) |
| Decline reason codes | yes | the four design words are UI choices; the live decision stores the supplied reason text and returns it on `GET /approvals/decisions/:decisionNo` | present (contract) |
| Self-approval refusal | no separate frame | `ApprovalStore` refuses when decision actor equals the request creator (`422 Approval · self approval`) for credit and variance | present |
| Role, session and CSRF | no separate frame | anonymous `401 Session · signed out`; QA/other roles without the permission `403 Access · not permitted`; missing CSRF `403 Access · not permitted`; malformed `400 Approval · unreadable` | present |

- **Missing:** none at W3-04 contract scope; interactive action wiring is the UI
  slice.
- **Invented:** none. The queue reads the credit request and settlement rows
  directly; decisions are separate append-only documents, never mutations of the
  request or settlement.

## Rework this forced

- `ApprovalStore.List` projects credit requests and non-zero-variance settlements
  with their latest append-only decision; the two checks recompute pending +
  decided = items and held credit requests = pending load-out blockers.
- `ApprovalStore.DecideCredit` requires `Dispatch.CreditOverride.Decide` + CSRF,
  records `AD-0001`-style append-only decisions, refuses a second decision
  (`409 Approval · already decided`), and refuses self-approval.
- `node scripts/smoke-approvals.mjs` proves the queue, approve and decline
  decisions, the load-out cash-at-stop projection, the self-approval refusal
  with a delegated custom role, and that the limit is unchanged.
