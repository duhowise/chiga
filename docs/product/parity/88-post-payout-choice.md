# 88 Post a payout · choose a bill — parity with `88 Post a payout · choose a bill` (frame 14779)

**Frames:** `88 Post a payout · choose a bill` (frame 14779; `designs/renders/88.png`)

**Project:** Chiga · **Slice:** W4-03 · **Scope:** design-slice plus the live
open-bill choice list. Interactive row links and Cancel are the UI slice.

**Frame evidence:** per-frame `design.audit` + `design.assert --failOn high` on
id 12505 (page `06 Documents`); PNG `designs/renders/88.png` (2432 × 1512,
scale 2; frame 1216 × 756) exported and inspected 2026-12-18.
**Worker evidence:** `GET /payables/bills/outstanding?asOf=` backed by
`PayablesStore.GetChoice`; smoke `node scripts/smoke-payables.mjs`; tests
`PayablesTests`.

## Frame own words

| Section | Frame's own words |
| --- | --- |
| Head | `Post a payout` · `Choose a bill` · `1 December 2026 · 9 bills` |
| Banner | `OPEN BILLS` · `9 bills · 6,906.60 due` |
| Table | Columns `Payable`, `Bill`, `Due`, `Ageing`, `Balance`; same nine rows as `17 Payables` in oldest-due order; foot `9 bills` `9 bills` `6,906.60` |
| Actions | every row → `30 Post a payout`; `Cancel` → `17 Payables` |

## Verdict

| Section / field / action | Frame | Worker contract | Verdict |
| --- | --- | --- | --- |
| Head and banner | yes | `asOf: 2026-12-01`, `billsCount: 9`, `totalMinor: 690660`, `choiceSubtitle: 9 bills · 6,906.60 due` | present |
| Rows and foot | yes | `rows[]` sorted by due date then bill number; `payable`, `bill`, `due`, `dueLabel`, `ageing`, `balanceMinor`; total 6,906.60 | present; after a payout the paid bill leaves the choice list |
| Row link to `30 Post a payout` | yes | `POST /payables/payouts` takes the selected `billDocNo`; the open bill supplies the amount | present (contract); navigation UI deferred |
| `Cancel` | yes | no write; targets `17 Payables` | present (design); UI deferred |
| Refusals | no separate frame | read bridge permissions + 401/403; invalid date `422 Payables · date invalid` | present |

- **Missing:** interactive row links and Cancel (UI slice).
- **Invented:** none. The list is the same open-bill projection as the payables
  register, not a second list.

## Rework this forced

- `PayablesStore.GetChoice` reuses `GetRegister` and exposes
  `choiceSubtitle`; `smoke-payables.mjs` proves `9 bills · 6,906.60 due` and
  the same nine rows.
