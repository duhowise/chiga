# 55 Transfer · TR-0001 — parity with `55 Transfer · TR-0001` (frame 11331)

**Frames:** `55 Transfer · TR-0001` (frame 11331; `designs/renders/55.png`)

**Project:** Chiga · **Slice:** W4-01 · **Scope:** design-slice plus the posted
paired-transfer readback contract. Chart codes, device capture and interactive
actions belong to later slices/UI.

**Frame evidence:** per-frame `design.audit` + `design.assert --failOn high` on
id 10835 (page `06 Documents`); PNG `designs/renders/55.png` (2432 × 1312,
scale 2) exported and inspected 2026-12-17.
**Source:** `designs/build.py` → `build.json` → `figcraft-cli run --out
designs/nsuosika.figcraft`.
**Worker evidence:** `GET /api/v1/tenants/:tenant/money/transfers/TR-0001` in
`src/Chiga.Worker/TenantDurableObject.cs` → `src/Chiga.Core/CashBookStore.cs`;
smoke `node scripts/smoke-cashbook.mjs`; tests
`CashBookTests.Paired_Transfer_Keeps_Total_Cash_And_Refuses_Locked_Period_And_Overlap`.

## Frame own words

| Section | Frame's own words |
| --- | --- |
| Head | `Transfer · TR-0001` · `MTN MoMo → bank · 2 December 2026` · chip `Posted 09:05 · 2 December 2026` |
| Banner | `POSTED` `Comfort Boateng · office device · paired movement` |
| Movement card | `Movement · GH¢`: `From` `1110 MTN MoMo`, `To` `1120 bank`, `Amount` `1,295.00`, `Reference` `TR-0001`, `Reason` `above float target`, `Reconciled by` `RC-0001 · 18:58` |
| Money card | `Money · GH¢`: `1110 MTN MoMo` `(1,295.00)`, `1120 bank` `1,295.00`, hairline, `MoMo after` `200.00`, `Total cash after` `5,375.00`, `Cash moved` `0.00` |
| Checks | `Check · 1,495.00 − 1,295.00 = 200.00` `200.00`; `Check · 1,295.00 out = 1,295.00 in` `1,295.00`; `Check · total cash unchanged` `5,375.00` |
| Actions | `Open the reconciliation` · `Open the cash book` |

## Verdict

| Section / field / action | Frame | Worker contract | Verdict |
| --- | --- | --- | --- |
| Header, posted status and actor | yes | `transferNo`, `businessDate`, `postedAt`, `postedBy`, `fromAccountLabel`/`toAccountLabel`, `submitLine` | present: smoke TR-0001 posts 2 Dec by `Comfort Boateng`; `office device` is not captured in W4-01 (no device column) |
| Movement fields | yes | `fromAccountCode`, `fromAccountName`, `toAccountCode`, `toAccountName`, `amountMinor`, `reason`, `note`, two `legs[]` sharing `TR-0001` | present; chart codes `1110`/`1120` are W4-06, so the live labels are `MTN MoMo` and `Bank · GCB 0041` |
| Money posts and total | yes | `fromBefore/AfterMinor` 1,495.00 → 200.00, `toBefore/AfterMinor` 0.00 → 1,295.00, `totalBefore/AfterMinor` 5,375.00 → 5,375.00, `cashMovedMinor` 0 | present (smoke asserts exact values) |
| Paired legs and checks | yes | legs have opposite directions/deltas and equal amounts; checks carry the three exact frame labels with `holds: true` | present |
| Reconciled-by link | yes | readback resolves the covering locked reconciliation for the from account (`RC-0005 · HH:mm` in smoke after locking momo 2 Dec) | present; the frame's `RC-0001 · 18:58` is an illustrative number/time |
| `Open the reconciliation` / `Open the cash book` | yes | destinations exist (`47`/`110` and `10`); no server mutation is required to read them | present (design): link targets exist as frames |
| Role, session and refusals | no separate frame | transfer posting is accountant `Cash.CashBook.Write` + CSRF; reads `Cash.CashBook.Read`; anonymous `401`; locked period `409 Cash book · period locked` | present |

- **Missing (recorded, owning slice):** chart codes `1110`/`1120` (W4-06),
  office-device capture (no W4-01 device field), interactive navigation (UI
  slice).
- **Invented:** none. The posted document is the `money_transfers` header plus
  its two `money_movements` legs; no duplicate balance record is written.
- **Rework this forced:** none in frame text/geometry; W4-01 implements the
  paired transfer previously recorded as deferred in W2-07.
