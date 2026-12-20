# 87 Record a utility schedule — parity with `87 Record a utility schedule` (frame 13508)

**Frames:** `87 Record a utility schedule` (frame 13508; `designs/renders/87.png`)

**Project:** Chiga · **Slice:** W4-03 · **Scope:** design-slice plus the live
utility schedule write contract. The interactive form is the UI slice.

**Frame evidence:** per-frame `design.audit` + `design.assert --failOn high` on
id 12458 (page `06 Documents`); PNG `designs/renders/87.png` (2432 × 1312,
scale 2; frame 1216 × 656) exported and inspected 2026-12-18.
**Worker evidence:** `POST/GET /api/v1/tenants/:tenant/utilities/schedules`
backed by `PayablesStore.PostSchedule`; smoke `node scripts/smoke-payables.mjs`;
tests `PayablesTests`.

## Frame own words

| Section | Frame's own words |
| --- | --- |
| Head and banner | `Record a utility schedule` · `Accountant · 1 December 2026 · draft` · `Draft · nothing posted`; `DRAFT` · `On submit · GWCL 04-1182 · water · 10 Jan 2027` |
| Schedule card | `Schedule`: `Supplier` `GWCL`; `Account` `GWCL 04-1182`; `Cost kind` `water`; `Next due` `10 Jan 2027`; `Frequency` `monthly`; `State` `active` |
| Actions | `Record the schedule` → `56 Utilities · bills`; `Cancel` → `56 Utilities · bills` |

## Verdict

| Section / field / action | Frame | Worker contract | Verdict |
| --- | --- | --- | --- |
| Form fields | yes | `UtilitySchedulePostRequest` maps `Supplier → supplierCode`, `Account → accountRef`, `Cost kind → costKind`, `Next due → nextDue`, `Frequency → frequency`, `State → state`; supplier must exist and kind is `water`/`electricity`/`raw_water` | present (contract); draft form UI deferred |
| Banner | yes | response `submitLine: On submit · GWCL 04-1182 · water · 10 Jan 2027`; `scheduleNo: US-0001`; `nextDueLabel: 10 Jan 2027` | present |
| Schedule cadence, never a bill | yes | `POST /utilities/schedules` appends only a schedule row; it never creates a bill, accrual or payout; `GET /utilities?month=&asOf=` derives an `Expected` row until a bill/accrual exists and a `Missing` row once the period has closed | present |
| `Record the schedule` | yes | returns `201 UtilityScheduleResponse`; malformed `400 Utility schedule · unreadable`; missing supplier `422 Utility schedule · supplier required` / `not found`; invalid kind/date/frequency/state `422 Utility schedule · …` | present (contract); button UI deferred |
| `Cancel` | yes | no write; targets `56 Utilities · bills` | present (design); UI deferred |
| Permissions and refusals | no separate frame | reads use the payables read bridge; writes use `Payables.Bills.Write` / `Receivables.CreditNotes.Write` + CSRF; anonymous 401, wrong role/CSRF 403 | present |

- **Missing:** interactive form controls, `Cancel` navigation (UI slice).
- **Invented:** none. A schedule names the next expected bill; it never posts
  an expense or a payable.

## Rework this forced

- Migration `0022 · payables_utilities` adds `utility_schedules` (append-only);
  `PayablesStore.PostSchedule` numbers `US-0001` and derives the exact submit
  line; `smoke-payables.mjs` proves malformed/schedule/US-0001/submit line and
  the derived `Missing` state.
