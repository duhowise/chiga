# 40 Day close · closed — parity with `40 Day close · closed` (frame 8204)

**Frames:** `40 Day close · closed` (frame 8204; `designs/renders/40.png`)

**Project:** Chiga · **Slice:** W4-05 · **Scope:** design-slice plus the closed
day contract: frozen closure, proof, signatures, reopen history and pack
export boundary. Pack documents and interactive controls are the UI/W4-06
slices.

**Frame evidence:** per-frame `design.audit` + `design.assert --failOn high` on
id 6877 (page `04 Accountant`); PNG `designs/renders/40.png` (2896 × 2720,
scale 2; frame 1448 × 1360) exported and inspected 2026-12-18.
**Source:** `designs/build.py` → `build.json` → `figcraft-cli run --out
designs/nsuosika.figcraft`.
**Worker evidence:** `POST /api/v1/tenants/:tenant/close/day-close/:date/close`,
`POST …/:date/reopen`, `GET …/:date/proof`, `GET …/:date/signatures` and
`POST …/:date/signatures/prepare|approve` backed by
`src/Chiga.Core/CloseStore.cs` and append-only `day_closes`,
`day_close_attempts`, `day_close_reopens` and `report_signatures`; smoke
`node scripts/smoke-close.mjs`; tests `CloseAuditTests`.

## Frame own words

| Section | Frame's own words |
| --- | --- |
| Head | `Day close · 1 December 2026` · `Production · stock · cash · debt` · `Closed 18:52 · period locked` |
| Report bar | `Period` `1 Dec – 1 Dec 2026`; `Basis` `Documents as posted`; `Status` `Closed · locked` |
| Bags table | `Bags · this day` `BALANCED` — `Sold to customers` `475`; `Back in the depot` `45`; `Rejected at the machine` `22`; `On the vehicles` `none`; `Waste` `none`; `Still in the depot` `458`; `Produced` `1,000` |
| Money table | `Money · GH₵` `BALANCED` — `Cash collected` `3,880.00`; `MTN MoMo confirmed` `1,495.00`; `On credit` `240.00`; `Unsold stock returned` `540.00`; `Discounts` `—`; `Accounted` `6,155.00`; `Variance · 85.00 short` `85.00`; `Value loaded out` `6,240.00` |
| Strip | `Closing depot stock` `503`; `Recalled back` `0`; `Cost per good bag` `5.60 / 5.80`; `Gross profit → Net profit` `3,036.80 → 2,951.80`; `Trips · vehicles` `2 · 2` (`planned 21 · served 19 · skipped 2`) |
| Blockers | `Trips not settled` `none`; `MoMo awaiting confirmation` `none`; `Variances awaiting approval` `none`; `Uninvoiced credit sales` `none`; `Debtors list vs in debt` `240.00 = 240.00`; `Cash box counted` `1 of 1 · 18:45`; `Counted differences · accepted` `−1.00 · Auntie Akos` |
| Actions and accepted table | `Reopen the day` → `04 Day close`; `Export the pack` → `69 Day-close pack · 1 December 2026`; accepted table `Cash box` `3,879.00` / `3,880.00` / `−1.00` `Notes short at the counter` `Auntie Akos` `18:46` |

## Verdict

| Section / field / action | Frame | Worker contract | Verdict |
| --- | --- | --- | --- |
| Closed state | yes | `CloseDay` returns `status: closed`, `statusLabel: Closed HH:mm · period locked`, `statusBarLabel: Closed · locked`, `closedBy` `Auntie Akos`, `attempt: 1`, `canClose: false`; the attempt row is append-only and the day row stores the frozen snapshot | present; smoke asserts label regex, actor, attempt and disabled close |
| Identities and positions | yes | `bags` `1000/1000/0`, `money` `624000/624000/0`, `positions` `424340` in stock / `537500` cash / `24000` debt and `debtorsTieLabel: 240.00 = 240.00`; all derived from the stored day and documents read | present |
| Counted difference | yes | `acceptedDifferences[]` returns the locked cash-book accepted difference with account, counted, ledger, difference, reason, acceptor and time; `acceptedDifferenceMinor` sums it; smoke proves `MTN MoMo 2` −1.00 accepted by `Auntie Akos` | present |
| Duplicate close | yes | a second close returns `409 Day close · already closed`; an unbalanced day returns `409 Day close · not balanced`; a blocked day returns `409 Day close · blocked` | present; duplicate refusal proved in `CloseAuditTests` and smoke |
| Proof and attempt numbering | yes | `GET …/proof` returns `Bags · attempt 1` / `0 · Balanced`, `Money · attempt 1` / `0.00 · Balanced`, `mappingVersion: v2`, `documentsRead: Runs 2 · trips 2 · receipts 19 · invoices 2`, `closedByLabel`, shop name and reopen history; a reopened/re-closed day increments to attempt 2 while keeping history | present; smoke proves attempt 1, reopen, attempt 2 and retained reopen |
| Signatures | not drawn in 40 | `GET …/signatures` reads signatures; `POST …/signatures/prepare` records the preparer and `POST …/signatures/approve` records the approver; same-actor approval refuses `409 Report signature · same actor`, unprepared approval `409 Report signature · not prepared`; repeated prepare/approve is idempotent and rows are append-only with sequential `SIG-0001` numbers | present (contract); the frame's pack signature card is the report-document/UI slice |
| `Reopen the day` | yes | `POST …/reopen` with `{ reason }` requires a non-empty reason (`422 Day close · reason required`, too long `422 Day close · reason too long`), marks the day open, records `day_close_reopens` and appends audit; the prior attempt remains | present (contract); navigation UI deferred |
| `Export the pack` | yes | design target `69 Day-close pack · 1 December 2026`; the printable pack and pack endpoint are W4-06 report documents/UI | present (design; export document contract in reporting) |
| Append-only audit | not drawn | close, reopen, proof and signatures append `audit_trail` rows; `day_close_attempts` and `day_close_reopens` refuse update/delete via triggers | present |

- **Missing (recorded, owning slice):** interactive `Reopen the day` /
  `Export the pack` controls and pack document renderer (UI/W4-06 report
  documents).
- **Invented:** none. The closed report is computed from the stored day,
  documents, cash book and accepted differences; closing stores only the
  evidence snapshot and attempt row.
- **Divergences recorded:** frame 40's header time `18:52` is the design
  snapshot; runtime formats the actual close clock as `HH:mm`. The frame shows
  the day's accepted cash difference (`Cash box` `−1.00`); the fresh smoke seeds
  the same mechanic on `MTN MoMo 2` to prove the accepted difference is read
  from the locked reconciliation, while `CloseAuditTests`/design retain the
  frame's cash-box row. Signature prepare is allowed by the accountant bridge
  (`Reporting.ReportSignatures.Prepare` or `Reporting.TrialBalance.Read`) and
  approval requires `Reporting.ReportSignatures.Approve` (owner), without
  changing the 75-permission catalog or default bundle counts.

## Rework this forced

- Migration `0024 · close audit` adds `day_closes`, append-only
  `day_close_attempts`/`day_close_reopens`, `period_snapshots`/`period_reopens`,
  `report_signatures` and `audit_trail` with update/delete triggers (schema
  24 / 90 tables).
- `CloseStore.CloseDay` stores an append-only attempt and frozen day snapshot;
  `ReopenDay` appends a reasoned reopen; `GetDayProof` joins the latest attempt
  and shop name. `smoke-close.mjs` and `CloseAuditTests` prove duplicate
  refusal, attempt numbering, signature separation and reopen history.
