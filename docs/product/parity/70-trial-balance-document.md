# 70 Trial balance document — parity with `70 Trial balance · December 2026` (frame 14356)

**Frames:** `70 Trial balance · December 2026` (frame 14356; `designs/renders/70.png`)

**Project:** Chiga · **Slice:** W4-06 · **Scope:** design-slice plus the trial
balance report document rendered into HTML, CSV and PDF (and JSON for the
model) from the derived trial balance, with signature read.

**Frame evidence:** per-frame `design.audit` + `design.assert --failOn high` on
id 11504 (page `06 Documents`) — 0 findings; PNG `designs/renders/70.png`
(2432 × 2568, scale 2; frame 1216 × 1284) re-exported and inspected 2026-12-18.
**Source:** `designs/build.py` → `build.json` → `figcraft-cli run --out
designs/nsuosika.figcraft`.
**Worker evidence:** `GET /api/v1/tenants/:tenant/reports/trial-balance?month=2026-12&format=html|csv|pdf|json`
(alias `/reporting/reports/trial-balance`; also
`/reports/documents/trial_balance?month=…`) backed by
`ReportingStore.GetTrialBalanceDocument`; `Reporting.Reports.Read`; smoke
`node scripts/smoke-reporting.mjs`; tests
`ReportingTests.Report_Documents_Render_Html_Csv_And_Pdf_From_The_Same_Model`
and `ReportingTests.Payout_Keeps_The_Derived_Trial_Balance_Tied_And_Removes_Cash_And_Payables`.

## Frame own words

| Section | Frame's own words |
| --- | --- |
| Masthead | `Adom Nsuo Pure Water` · `Sachet water · Ashaiman · GH¢` · `TRIAL BALANCE` · `December 2026` · `As of 31 Dec 2026 · page 1 of 1` |
| Control strip | `Period` `December 2026`; `Basis` `Documents as posted`; `Status` `Balanced`; `Currency` `GH¢` |
| Accounts | Note `Mapping v3 · derived on read`; columns `Account`, `Debit`, `Credit`; rows `1100 Cash on hand` `3,880.00` `—`; `1110 MTN MoMo 0244000001` `1,495.00` `—`; `1200 Receivables` `240.00` `—`; `1300 Finished goods` `2,911.40` `—`; `1310 Film on hand` `1,332.00` `—`; `2100 Payables` `—` `6,906.60`; `4000 Sales` `—` `5,700.00`; `5000 Cost of bags sold` `2,663.20` `—`; `5100 Rider variance` `85.00` `—`; foot `9 accounts` `12,606.60` `12,606.60` |
| Checks | `Double entry · both sides` `12,606.60`; `Difference` `0.00`; `Mapping` `v3 · unproven`; note `Derived on read · no journal posted` |
| Sign-off | `Prepared by` `Comfort Boateng` `31 Dec 2026`; `Approved by` `Not recorded` `append-only signature pending` |
| Footer | `NsuoSika · Adom Nsuo Pure Water` · `Trial balance · December 2026 · page 1 of 1` |

## Verdict

| Section / field / action | Frame | Worker contract | Verdict |
| --- | --- | --- | --- |
| Masthead and controls | yes | `kind: trial_balance`, `title: Trial balance`, `subject: December 2026`, `asOf: As of 31 Dec 2026 · page 1 of 1`, `period: December 2026`, `basis: Documents as posted`, `status: Balanced`, `currency: GHS`, `bannerLabel`/`bannerText` null | present; `asOf` uses the short date of the period end so it matches the frame |
| Account table | yes | `sections[Accounts]` note `Mapping v3 · derived on read`, columns `Account`, `Debit`, `Credit`, nine rows with code + name and `—` for the zero side, totals `9 accounts`, `12,606.60`, `12,606.60` | present; totals sum the closing-side rows of the same snapshot as frame 15 |
| Checks and mapping | yes | `sections[Checks]` rows from `TrialBalanceResponse.checks` (double entry, difference, revenue, payables, rider variance, receivables, derived, mapping), footer note `Derived on read · no journal posted`; `sections[Mapping]` carries seven rules | present; frame draws the three summary checks on the document while the HTML/CSV/PDF carry the full check list and mapping rules |
| Sign-off | yes | `Prepared by` / `Approved by` from `CloseStore.GetReportSignatures("trial_balance", null, periodKey)`; unsigned shows `Not recorded` with `append-only signature pending`; frame shows the prepared snapshot and pending approval | present; the frame's `Comfort Boateng · 31 Dec 2026` is a design snapshot, runtime reflects stored signatures |
| Formats and parity | not drawn | `format=json` default, `html`, `csv`, `pdf`; same `ReportDocumentResponse` model; `content-disposition: attachment; filename="trial-balance-2026-12-31.pdf"`; `application/pdf` starts `%PDF-1.4`; CSV header `Section,Kind,Item,Value,Detail`; HTML print table | present; smoke checks `12,606.60` and `6,906.60` in CSV, HTML and PDF, and `ReportingTests` proves model→HTML/CSV/PDF parity |
| Refusals and role gates | no separate frame | invalid month `422 Report · month invalid`; invalid date `422 Report · date invalid`; unsupported format `422 Report · format invalid`; anonymous `401 Session · signed out`; supervisor/QA `403 Access · not permitted`; owner/accountant `200` via `Reporting.Reports.Read` | present; smoke proves invalid month and unsupported format refusals; supervisor 403 is proved on the trial balance read with the same permission |
| Document link | yes (`Export the trial balance` on frame 15) | document route is the target of the trial balance export action | present |

- **Missing:** interactive print/open controls and signature capture UI are the
  UI slice; signature posting lives on W4-05 routes.
- **Invented:** none. Every account row is a closing-side balance derived from
  posted tenant documents; the document carries no second set of numbers.
- **Divergences recorded:** the pre-W4-06 frame showed an illustrative ten
  accounts totalling `1,281,020.00` (cash `5,375.00` combined differently,
  `1150 Cash with riders`, `1300 Work in progress`, `2200 VAT payable`,
  `3000 Owner equity`, COGS `2,951.80`). The live December trial balance is
  nine accounts totalling `12,606.60` on both sides, with COGS `2,663.20` and
  variance `85.00`; frame 70 was corrected to those live values, its check
  lane updated to `Double entry · both sides` / `Difference` / `Mapping v3 ·
  unproven`, and its `AsOf` aligned to `31 Dec 2026`. The frame masthead
  subtitle includes `Ashaiman` while the live document subtitles as
  `Sachet water · GH¢`; the frame's prepared sign-off is a snapshot and
  runtime is unsigned until `report_signatures` has a prepared entry.
- **Rework this forced:** `designs/build.py` frame 70 was rebuilt from `DAY`,
  `FG_ON_HAND`, `RM_ON_HAND`, `PAYABLES` and the canonical trial balance;
  W4-06 design checks assert both trial totals; frame 70 was re-audited,
  re-measured, re-rendered and inspected; smoke and unit tests prove the live
  document matches the corrected frame.
