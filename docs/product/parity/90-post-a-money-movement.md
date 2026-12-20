# 90 Post a money movement — parity with `90 Post a money movement` (frame 14653)

**Frames:** `90 Post a money movement` (frame 14653; `designs/renders/90.png`)

**Project:** Chiga · **Slice:** W4-01 · **Scope:** design-slice plus the manual
money movement write contract. Draft fields and interactive controls are the
UI slice.

**Frame evidence:** per-frame `design.audit` + `design.assert --failOn high` on
id 12641 (page `06 Documents`); PNG `designs/renders/90.png` (2432 × 1312,
scale 2) exported and inspected 2026-12-17.
**Source:** `designs/build.py` → `build.json` → `figcraft-cli run --out
designs/nsuosika.figcraft`.
**Worker evidence:** `GET`/`POST /api/v1/tenants/:tenant/money/movements` in
`src/Chiga.Worker/TenantDurableObject.cs` → `src/Chiga.Core/CashBookStore.cs`;
smoke `node scripts/smoke-cashbook.mjs`; tests
`CashBookTests.Account_Open_Movement_And_Difference_Acceptance_Follow_Frame_Checks`
and `CashBookTests.Settlement_Hook_Posts_Cash_And_Momo_Movements_Once`.

## Frame own words

| Section | Frame's own words |
| --- | --- |
| Head | `Post a money movement` · `Accountant · 1 December 2026 · draft` · chip `Draft · nothing posted` |
| Banner | `DRAFT` `On submit · Cash box +50.00 · Adjustment` |
| Movement card | `Movement · GH¢`: `Account` `Cash box`, `Reason` `Adjustment`, `Direction` `In`, `Business date` `1 Dec 2026`, `Amount` `50.00`, `Note` `Float rounded up` |
| Actions | `Post the movement` · `Cancel` |

## Verdict

| Section / field / action | Frame | Worker contract | Verdict |
| --- | --- | --- | --- |
| Account, reason, direction, date, amount and note | yes | `POST /money/movements` body `{ accountCode, reason, direction, businessDate, amountMinor, note }`; direction `in`/`out`; positive amount; valid `yyyy-MM-dd`; reason required; note optional max 500 | present |
| Frame values and banner | yes | response `submitLine` `On submit · Cash box +50.00 · Adjustment`, `movementNo` `MV-0001`-style, before/after balances, check `Check · 0.00 + 50.00 = 50.00` style | present: the smoke posts the same Cash box +50.00 / Adjustment / In / Float rounded up on 3 December because the fixture day 1 is already locked, and asserts `Check · 3,880.00 + 50.00 = 3,930.00` |
| Movement list and repeat read | not drawn | `GET /money/movements[?accountCode=&date=]` returns movements ordered newest first with in/out totals and check; `GET /money/movements/:movementNo` reads one back or `404 Money movement · not found` | present (contract) |
| One account, derived balance | yes | one movement row in `money_movements`, one account only; before/after are sums of deltas, no balance column is stored outside the movement ledger | present |
| Locked-period refusal | no separate frame | posting on a date inside a locked reconciliation returns `409 Cash book · period locked`; open matching period returns `409 Cash book · period open`; no row is written | present (smoke and unit test) |
| Refusals and role gates | no separate frame | accountant `Cash.CashBook.Write` + CSRF; owner write `403 Access · not permitted`; supervisor read `403`; anonymous `401 Session · signed out`; malformed `400 Money movement · unreadable`; field refusals `422 Money movement · …` | present |
| `Draft · nothing posted`, inputs and `Cancel` | yes | no movement row before submit; `Cancel` returns to `10 Cash book` | present (design; interactive UI deferred) |

- **Missing (recorded, owning slice):** draft field state, disabled/loading
  presentation and cancel navigation (UI slice).
- **Invented:** none. Manual adjustments share the one `money_movements` ledger
  with settlement collections and transfer legs.
- **Rework this forced:** none in frame text/geometry; the response carries the
  exact banner and arithmetic check so the frame words are testable.

## Interactive UI (2026-12-18)

The interactive form or action for this frame is now wired in
`src/Chiga.Worker/public/screens.js` and covered by
`tests/e2e/specs/product-ui-actions.spec.mjs`; see
`docs/product/parity/product-ui-actions.md`. Earlier "UI deferred" notes in
this record describe the pre-UI contract slice only.
