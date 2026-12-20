# 69 Day-close pack — parity with `69 Day-close pack · 1 December 2026` (frame 11731)

**Frames:** `69 Day-close pack · 1 December 2026` (frame 11731; `designs/renders/69.png`)

**Project:** Chiga · **Slice:** W4-06 · **Scope:** design-slice plus the
day-close pack report document rendered from the day-close contract into HTML,
CSV and PDF (and JSON for the model).

**Frame evidence:** per-frame `design.audit` + `design.assert --failOn high` on
id 11306 (page `06 Documents`) — 0 findings; PNG `designs/renders/69.png`
(2432 × 3304, scale 2; frame 1216 × 1652) re-exported and inspected 2026-12-18.
**Source:** `designs/build.py` → `build.json` → `figcraft-cli run --out
designs/nsuosika.figcraft`.
**Worker evidence:** `GET /api/v1/tenants/:tenant/reports/day-close-pack/2026-12-01?format=html|csv|pdf|json`
(alias `/reporting/reports/...`, and `/reports/documents/day_close_pack?date=…`)
backed by `ReportingStore.GetDayClosePackDocument` and
`ReportDocumentRenderer`; `Reporting.Reports.Read`; fresh-tenant smoke
`node scripts/smoke-reporting.mjs`; test
`ReportingTests.Report_Documents_Render_Html_Csv_And_Pdf_From_The_Same_Model`.

## Frame own words

| Section | Frame's own words |
| --- | --- |
| Masthead | `Adom Nsuo Pure Water` · `Sachet water · Ashaiman · GH¢` · `DAY-CLOSE PACK` · `1 December 2026` · `Closed 18:52 · page 1 of 1` |
| Control strip | `Period` `1 Dec 2026`; `Basis` `Documents as posted`; `Status` `Closed`; `Currency` `GH¢` |
| Banner | `CLOSED` · `Auntie Akos · 18:52 · period locked` |
| Checks · Bags | `Bags · this day` `BALANCED`: `Sold to customers` `475`; `Back in the depot` `45`; `Rejected at the machine` `22`; `On the vehicles` `none`; `Waste` `none`; `Still in the depot` `458`; `Produced` `1,000` |
| Checks · Money | `Money · GH¢` `BALANCED`: `Cash collected` `3,880.00`; `MoMo confirmed` `1,495.00`; `On credit` `240.00`; `Unsold stock returned` `540.00`; `Discounts` `—`; `Price overrides` `—`; `Accounted` `6,155.00`; notes `Variance · 85.00 short` `85.00` and `Value loaded out` `6,240.00` |
| Money positions | `In stock` `4,243.40` at batch cost; `In cash` `5,375.00` cash + MoMo; `In debt` `240.00` debtors list |
| Dispatch | `Trips · vehicles` `2 · 2`; `Stops planned · served · skipped` `21 · 19 · 2`; `Bags loaded · delivered · returned` `520 · 475 · 45` |
| Accepted differences | Columns `Account`, `Counted`, `Ledger`, `Difference`, `Reason`, `Accepted by`, `At`; row `Cash box` `3,879.00` `3,880.00` `−1.00` `Notes short at the counter` `Auntie Akos` `18:46`; foot `1 accepted` `−1.00` `18:46` |
| Sign-off | `Closed by` `Auntie Akos` `18:52`; `Prepared by` `Comfort Boateng` `18:55`; `Approved by` `Not recorded` `append-only signature pending` |
| Footer | `NsuoSika · Adom Nsuo Pure Water` · `Day-close pack · 1 Dec 2026 · page 1 of 1` |

## Verdict

| Section / field / action | Frame | Worker contract | Verdict |
| --- | --- | --- | --- |
| Masthead, control strip and banner | yes | `kind: day_close_pack`, `title: Day-close pack`, `subject: 1 December 2026`, `asOf: Closed 18:52 · page 1 of 1` (or status label when open), `shopName`, `shopSubtitle`, `period`, `basis: Documents as posted`, `status: Closed` (after close), `currency: GHS`, `bannerLabel: Closed`, `bannerText: Auntie Akos · 18:52 · period locked`; read from `CloseStore.GetDayClose` and close timestamps | present; timestamps are tenant runtime values |
| Bags section | yes | `sections[Bags · this day]` note `Produced · 1000`, rows from the close terms (`none` for zero), inserts `Waste` after `On the vehicles`, totals `Produced` `1000`, footer `Balanced` | present; the model has `Bags · this day` footer note and row values matching the frame |
| Money section and variance | yes | `sections[Money · GH¢]` rows `Cash collected`, `MoMo confirmed`, `On credit`, `Unsold stock returned`, `Discounts —`, `Price overrides —`; totals `Accounted 6,155.00`; `footerNote` `Variance · 85.00 short · Value loaded out 6,240.00` | present; frame draws variance and loaded value as two aligned note rows while the document model carries the same words in one `FooterNote`; HTML/CSV/PDF all render that note |
| Money positions and dispatch | yes | `Money positions` rows with basis `at batch cost`, `cash + MoMo`, `debtors list`; `Dispatch` rows `Trips · vehicles`, `Stops planned · served · skipped`, `Bags loaded · delivered · returned` | present |
| Accepted differences | yes | `Accepted differences` rows from locked reconciliations; frame row `Cash box` `3,879.00` / `3,880.00` / `−1.00` / reason / acceptor / at `18:46`; zero state is `None accepted` | present; the W4-05 close contract proves accepted differences (`CloseAuditTests` −100) and the document maps those rows into the section |
| Sign-off | yes | `Closed by` from `CloseStore`, `Prepared by` / `Approved by` from `CloseStore.GetReportSignatures("day_close_pack", date, null)`; unsigned actors show `Not recorded` and `append-only signature pending`; after close, prepare and approve the smoke reads `Auntie Akos`, `Comfort Boateng`, `Auntie Akos` | present; frame is the closed/signed state, runtime defaults to unsigned until signatures exist |
| Formats and parity | not drawn | `format=json` (default), `html` (`text/html; charset=utf-8`), `csv` (`text/csv; charset=utf-8`, header `Section,Kind,Item,Value,Detail`), `pdf` (`application/pdf`, `%PDF-1.4`); all three derive from the same `ReportDocumentResponse`; `content-disposition: attachment; filename="day-close-2026-12-01.{ext}"`; `cache-control: no-store` | present; smoke checks content types, disposition, PDF header and `6,155.00`, `6,240.00`, `Variance · 85.00 short` across formats; unit test normalizes PDF encoding and proves parity |
| Refusals and role gates | no separate frame | invalid date `422 Report · date invalid`; missing fixture day `404 Report · day not found`; unsupported format `422 Report · format invalid`; anonymous `401 Session · signed out`; supervisor `403 Access · not permitted`; owner/accountant `200` with `Reporting.Reports.Read` | present; smoke proves unsupported-format refusal and owner/accountant export; supervisor 403 is proved on the same permission's catalogue route |
| Renderer | external renderer | `ReportPdfRenderer` writes PDF 1.4, Helvetica/WinAnsiEncoding, pagination and `Page N of M` footer; `ReportDocumentRenderer` writes HTML print styles and CSV rows from one model | present; PDF bytes are produced in Core without a native dependency |

- **Missing:** printing, opening from the UI and interactive signature controls
  are the UI slice; the signature endpoints are W4-05 already.
- **Invented:** none. Every bag, money, position, dispatch and accepted
  difference line comes from `CloseStore.GetDayClose`, the fixture day and
  locked reconciliations; the document adds no independent numbers.
- **Divergences recorded:** the frame's `Closed 18:52` and signature timestamps
  are the inspected closed/signed snapshot; the live document before closing
  shows the open status label and `Not recorded` sign-off, and after close
  with signatures reads the real recorded actors and times. The frame's two
  note rows (variance and value loaded out) map to one `FooterNote` carrying
  the same words. The frame masthead subtitle includes the place name
  `Ashaiman` while the live document subtitles as `Sachet water · GH¢` from
  the tenant currency; the shop name itself comes from the tenant.
- **Rework this forced:** `ReportingStore.GetDayClosePackDocument` builds the
  five sections and sign-off from the close contract; `ReportDocumentRenderer`
  and `ReportPdfRenderer` render HTML/CSV/PDF from the same model; W4-06 design
  checks cover the closed state and frame 69 was re-audited, re-measured,
  re-rendered and inspected.
