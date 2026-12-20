# 89 Open a money account — parity with `89 Open a money account` (frame 15442)

**Frames:** `89 Open a money account` (frame 15442; `designs/renders/89.png`)

**Project:** Chiga · **Slice:** W4-01 · **Scope:** design-slice plus the live
account-opening write contract. Draft fields and interactive controls are the
UI slice.

**Frame evidence:** per-frame `design.audit` + `design.assert --failOn high` on
id 12595 (page `06 Documents`); PNG `designs/renders/89.png` (2432 × 1312,
scale 2) exported and inspected 2026-12-17.
**Source:** `designs/build.py` → `build.json` → `figcraft-cli run --out
designs/nsuosika.figcraft`.
**Worker evidence:** `GET`/`POST /api/v1/tenants/:tenant/money/accounts` in
`src/Chiga.Worker/TenantDurableObject.cs` → `src/Chiga.Core/CashBookStore.cs`;
smoke `node scripts/smoke-cashbook.mjs`; tests
`CashBookTests.Account_Open_Movement_And_Difference_Acceptance_Follow_Frame_Checks`.

## Frame own words

| Section | Frame's own words |
| --- | --- |
| Head | `Open a money account` · `Accountant · 1 December 2026 · draft` · chip `Draft · nothing posted` |
| Banner | `DRAFT` `On submit · MTN-02 · Momo · 0244000001` |
| Account card | `Account`: `Code` `MTN-02`, `Name` `MTN MoMo 2`, `Kind` `Momo`, `MSISDN` `0244000001`, `Float target` `200.00`, `Currency` `GHS` |
| Actions | `Open the account` · `Cancel` |

## Verdict

| Section / field / action | Frame | Worker contract | Verdict |
| --- | --- | --- | --- |
| Code, name, kind, MSISDN, float target and currency | yes | `POST /money/accounts` body `{ code, name, kind, msisdn, floatTargetMinor, currency }`; `kind` is `cash`/`momo`/`bank`; MoMo requires a 9–15 digit MSISDN; float target must be ≥ 0; currency is three letters | present |
| Frame values and banner | yes | response `code` `MTN-02`, `kind` `momo`, `kindLabel` `Momo`, `label` `MoMo · MTN MoMo 2 0244000001`, `submitLine` `On submit · MTN-02 · Momo · 0244000001`, opening balance 0 | present (smoke asserts every value) |
| Account list and one-account read | not drawn | `GET /money/accounts` returns accounts ordered cash, momo, bank then code, each with derived balance; `GET /money/accounts/:code` returns one or `404 Money account · not found` | present (contract) |
| Duplicate code and validation | no separate frame | duplicate code (case-insensitive) `409 Money account · already open`; malformed JSON `400 Money account · unreadable`; missing/invalid kind, MSISDN, float or currency `422 Money account · …` | present |
| `Open the account` | yes | `Cash.CashBook.Write` + CSRF (accountant bundle); owner has read + accept but not write; supervisor has no cash-book read (`403 Access · not permitted`); anonymous `401 Session · signed out` | present |
| `Draft · nothing posted`, inputs and `Cancel` | yes | no draft row or account mutation exists before submit; `Cancel` returns to `10 Cash book` | present (design; interactive UI deferred) |
| Role, session and refusals | no separate frame | read `Cash.CashBook.Read`; write `Cash.CashBook.Write`; anonymous `401 Session · signed out`; wrong role/CSRF `403 Access · not permitted` | present |

- **Missing (recorded, owning slice):** draft form persistence, field-level
  disabled/loading/error presentation and cancel navigation (UI slice).
- **Invented:** none. Account rows use the existing `money_accounts` table; no
  second account list or balance store is created.
- **Rework this forced:** none in frame text/geometry; the response exposes the
  exact banner and account label so the frame's own words are testable.

## Interactive UI (2026-12-18)

The interactive form or action for this frame is now wired in
`src/Chiga.Worker/public/screens.js` and covered by
`tests/e2e/specs/product-ui-actions.spec.mjs`; see
`docs/product/parity/product-ui-actions.md`. Earlier "UI deferred" notes in
this record describe the pre-UI contract slice only.
