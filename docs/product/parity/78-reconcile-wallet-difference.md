# 78 Reconcile wallet · MTN 0244000001 · difference — parity with `78 Reconcile wallet · MTN 0244000001 · difference` (frame 11704)

**Frames:** `78 Reconcile wallet · MTN 0244000001 · difference` (frame 11704; `designs/renders/78.png`)

**Project:** Chiga · **Slice:** W4-01 · **Scope:** design-slice plus the
locked difference and owner-acceptance contract. Interactive controls are the
UI slice.

**Frame evidence:** per-frame `design.audit` + `design.assert --failOn high` on
id 9687 (page `06 Documents`); PNG `designs/renders/78.png` (2432 × 1352,
scale 2) exported and inspected 2026-12-17.
**Source:** `designs/build.py` → `build.json` → `figcraft-cli run --out
designs/nsuosika.figcraft`.
**Worker evidence:** `POST /api/v1/tenants/:tenant/money/reconciliations` →
lock → `POST .../accept` in `src/Chiga.Worker/TenantDurableObject.cs` →
`src/Chiga.Core/CashBookStore.cs`; smoke `node scripts/smoke-cashbook.mjs`
(`RC-0006`, 1,483.00 counted, −12.00); tests
`CashBookTests.Account_Open_Movement_And_Difference_Acceptance_Follow_Frame_Checks`.

## Frame own words

| Section | Frame's own words |
| --- | --- |
| Head | `Reconcile wallet · MTN 0244000001` · `MTN MoMo · 1 December 2026 · Comfort Boateng` · chip `Reconciled 18:58 · locked` |
| Report bar | `Period` `1 Dec – 1 Dec 2026`; `Basis` `Movements as posted`; `Status` `Locked · difference −12.00` |
| Lines | `Opening float` `CONFIG-01` `—` `—` `0.00`; `MM-4471 · sale · Musah` `T-1201-A` `1,020.00` `—` `1,020.00`; `MM-4488 · sale · Kofi` `T-1201-B` `475.00` `—` `1,495.00`; foot `Closing float` `3 lines` `1,495.00` `0.00` `1,495.00` |
| Counted card | `Counted · GH¢`: `Counted closing` `1,483.00`; `Difference` `−12.00`; `Check 1,483.00 − 1,495.00 = −12.00` |
| Acceptance card | `Acceptance`: `Reason` `Counted the drawer twice; 12.00 missing`; `Accepted by` `—`; hairline; `The difference stays in the day close` |
| Actions | `Accept the difference` · `Open the cash book` |

## Verdict

| Section / field / action | Frame | Worker contract | Verdict |
| --- | --- | --- | --- |
| Locked difference status and arithmetic | yes | `statusLabel` `Locked · difference −12.00`; `differenceMinor` −1200; check label `Check 1,483.00 − 1,495.00 = −12.00` holds | present: smoke `RC-0006` on `MTN-02` has counted 1,483.00, ledger 1,495.00, difference −12.00 |
| Movement lines and closing | yes | period snapshot opening/in/out/closing and lines from the one ledger | present: fixture momo period lines are `MM-4471`/`MM-4488`; smoke `MTN-02` shows its opening + `MV-0001` lines |
| Counted closing and note | yes | `countedClosingMinor`, `differenceMinor`, `note` (non-zero difference requires a note at post time: `422 Reconciliation · note required`) | present |
| Acceptance reason and acceptor | yes | `POST .../accept` `{ reason }`; requires owner `Cash.Reconciliation.Accept`; writes append-only acceptance row with `acceptanceReason`, `acceptedBy`, `acceptedAt`; accountant `403 Access · not permitted`; second acceptance `409 Reconciliation · already accepted` | present: frame shows `Accepted by —` before acceptance; smoke accepts as the owner (`Ama Mensah`) with the frame reason |
| Counter cannot accept own count | no separate frame | store refuses when acceptor equals `counted_by`/`locked_by` (`422 Reconciliation · counter cannot accept`) | present (unit test) |
| Difference stays in day close | yes | difference is stored on the locked reconciliation and never edited or netted; day close consumes it in W4-05 | present as stored immutable state; day-close surface W4-05 |
| `Accept the difference` | yes | owner-only accept endpoint; interactive control deferred | present (contract), UI deferred |
| `Open the cash book` | yes | `10 Cash book` read contract exists | present (design): link targets Cash book |
| Role, session and refusals | no separate frame | reads `Cash.CashBook.Read`; owner accept permission; anonymous `401`; wrong role/CSRF `403`; malformed `400 Reconciliation · unreadable` | present |

- **Missing (recorded, owning slice):** interactive controls and day-close
  presentation (UI slice / W4-05).
- **Invented:** none. Counts, locks and acceptances are three append-only rows;
  the difference is never rewritten.
- **Rework this forced:** none in frame text/geometry; the smoke proves the
  exact 1,483.00 − 1,495.00 = −12.00 state and owner acceptance end to end.

## Interactive UI (2026-12-18)

The interactive form or action for this frame is now wired in
`src/Chiga.Worker/public/screens.js` and covered by
`tests/e2e/specs/product-ui-actions.spec.mjs`; see
`docs/product/parity/product-ui-actions.md`. Earlier "UI deferred" notes in
this record describe the pre-UI contract slice only.
