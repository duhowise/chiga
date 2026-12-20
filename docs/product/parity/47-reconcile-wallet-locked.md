# 47 Reconcile wallet · MTN 0244000001 — parity with `47 Reconcile wallet · MTN 0244000001` (frame 10019)

**Frames:** `47 Reconcile wallet · MTN 0244000001` (frame 10019; `designs/renders/47.png`)

**Project:** Chiga · **Slice:** W4-01 · **Scope:** design-slice plus the
locked zero-difference wallet reconciliation read contract. Interactive
controls are the UI slice.

**Frame evidence:** per-frame `design.audit` + `design.assert --failOn high` on
id 9594 (page `06 Documents`); PNG `designs/renders/47.png` (2432 × 1416,
scale 2) exported and inspected 2026-12-17.
**Source:** `designs/build.py` → `build.json` → `figcraft-cli run --out
designs/nsuosika.figcraft`.
**Worker evidence:** `GET /api/v1/tenants/:tenant/money/reconciliations/:no`
in `src/Chiga.Worker/TenantDurableObject.cs` → `src/Chiga.Core/CashBookStore.cs`;
fixture seed in `FixtureStore.Load`; smoke `node scripts/smoke-cashbook.mjs`
(`RC-0004` locked zero); tests
`CashBookTests.Paired_Transfer_Keeps_Total_Cash_And_Refuses_Locked_Period_And_Overlap`.

## Frame own words

| Section | Frame's own words |
| --- | --- |
| Head | `Reconcile wallet · MTN 0244000001` · `MTN MoMo · 1 December 2026 · Comfort Boateng` · chip `Reconciled 18:58 · locked` |
| Report bar | `Period` `1 Dec – 1 Dec 2026`; `Basis` `Movements as posted`; `Status` `Locked · difference 0.00` |
| Lines | `Opening float` `CONFIG-01` `—` `—` `0.00`; `MM-4471 · sale · Musah` `T-1201-A` `1,020.00` `—` `1,020.00`; `MM-4488 · sale · Kofi` `T-1201-B` `475.00` `—` `1,495.00`; foot `Closing float` `3 lines` `1,495.00` `0.00` `1,495.00` |
| Counted card | `Counted · GH¢`: `Statement closing` `1,495.00`; `Device closing` `1,495.00`; `Difference` `0.00`; `Check 1,495.00 − 1,495.00 = 0.00` |
| Float card | `Against the target · GH¢`: `Float target` `200.00`; `Above target` `1,295.00`; `Sweep due` `1,295.00`; `Sweep document` `registered · not drawn` |
| Actions | `Lock the reconciliation` · `Open the cash book` |

## Verdict

| Section / field / action | Frame | Worker contract | Verdict |
| --- | --- | --- | --- |
| Title, period, basis and locked status | yes | `title`, `periodLabel`, `basis`, `status` `locked`, `statusLabel` `Locked · difference 0.00` | present (smoke `RC-0004` bank lock and fixture momo lock) |
| Opening and movement lines | yes | `lines[]` starts with `Opening float` (`CONFIG-01` or prior reconciliation number), then each movement's `label`, `reference`, in/out and running balance; foot is closing/line count/in/out | present: fixture momo lines are `MM-4471`/`MM-4488`; smoke bank period shows `Opening float` + `TR-0001` |
| Statement/device closes and difference | yes | `statementClosingMinor`, `deviceClosingMinor`, `observedClosingMinor`, `differenceMinor`; check label `Check 1,495.00 − 1,495.00 = 0.00` when equal | present: fixture rec-01 has no statement/device fields so the seed sets both to closing 1,495.00; smoke bank passes both 1,295.00 explicitly |
| Float target, above target and sweep due | yes | `float.floatTargetMinor` 200.00, `float.closingFloatMinor` 1,495.00, `float.differenceMinor` 1,295.00; sweep due equals difference | present |
| Sweep document | yes | `sweepDocument` is the covering transfer number if one exists, otherwise `sweepDocumentLabel` `registered · not drawn` | present |
| Header reconciled chip and actor/time | yes | `lockedBy`, `lockedAt`, `status` produce the actor/time; fixture rec-01 has no timestamp so the actor displays without a time | present; `18:58` is illustrative |
| `Open the cash book` | yes | `10 Cash book` read contract exists | present (design): link targets Cash book |
| `Lock the reconciliation` on a locked record | yes | lock endpoint refuses repeat `409 Reconciliation · already locked`; an open record locks at `POST .../lock` | present: the frame's button target is wired to the difference view; the live endpoint locks only an open reconciliation |
| Role, session and refusals | no separate frame | reads `Cash.CashBook.Read`; lock `Cash.CashBook.Write` + CSRF; anonymous `401`; wrong role/CSRF `403`; unknown `404 Reconciliation · not found` | present |

- **Missing (recorded, owning slice):** interactive navigation controls (UI
  slice).
- **Invented:** none. The reconciliation snapshots opening/in/out/closing and
  derives lines from the one movement ledger; locks are a separate append-only
  row.
- **Rework this forced:** none in frame text/geometry; fixture reconciliation
  seeding and bank zero-difference smoke prove the locked zero state.

## Interactive UI (2026-12-18)

The interactive form or action for this frame is now wired in
`src/Chiga.Worker/public/screens.js` and covered by
`tests/e2e/specs/product-ui-actions.spec.mjs`; see
`docs/product/parity/product-ui-actions.md`. Earlier "UI deferred" notes in
this record describe the pre-UI contract slice only.
