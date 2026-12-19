# 13 Reports — parity with `13 Reports` (frame 1650)

**Frames:** `13 Reports` (frame 1650; `designs/renders/13.png`)

**Project:** Chiga · **Slice:** W4-06 · **Scope:** design-slice plus the report
document catalogue and the HTML/CSV/PDF export routes. The interactive report
selectors and Export button remain the UI slice.

**Frame evidence:** per-frame `design.audit` + `design.assert --failOn high` on
id 1569 (page `01 Owner`) — 0 findings; PNG `designs/renders/13.png`
(2896 × 2672, scale 2; frame 1448 × 1336) re-exported and inspected 2026-12-18.
**Source:** `designs/build.py` → `build.json` → `figcraft-cli run --out
designs/nsuosika.figcraft`.
**Worker evidence:** `GET /api/v1/tenants/:tenant/reports?date=2026-12-01`
(alias `/reporting/reports`) backed by `ReportingStore.GetCatalogue`;
`Reporting.Reports.Read` (owner and accountant; supervisor and QA refused `403
Access · not permitted`; anonymous `401 Session · signed out`); document
exports under `/reports/customer-statement`, `/reports/day-close-pack`,
`/reports/trial-balance` and `/reports/documents/:kind`; fresh-tenant smoke
`node scripts/smoke-reporting.mjs`; test
`ReportingTests.Owner_View_Ledger_Trial_Balance_And_Statements_Tie_On_The_Fixture_Day`.

## Frame own words

| Section | Frame's own words |
| --- | --- |
| Page head | `Reports · 1 December 2026` · `Report documents · period · context` · chip `3 report documents` |
| Report documents panel | `Report documents` · `PDF · CSV`; controls `Report` `Customer statement`, `Period` `1–31 Dec 2026`, `Customer` `Maame Serwaa Provisions`, `Format` `PDF`, `Export` |
| Available reports | Columns `Report`, `Content`, `Period`, `Context`, `Output`; rows `Customer statement` / `Invoices · aging · payment` / `Month` / `Customer` / `PDF · CSV`; `Day-close pack` / `Bags · Money · positions` / `Day` / `Close` / `PDF · CSV`; `Trial balance` / `Accounts · debit · credit` / `Month` / `—` / `PDF · CSV` |
| Footer | `3 report documents` · `PDF · CSV` |

## Verdict

| Section / field / action | Frame | Worker contract | Verdict |
| --- | --- | --- | --- |
| Head, subtitle and chip | yes | `businessDate` `2026-12-01`, `dateLabel` `1 December 2026`, `title` `Reports · 1 December 2026`, `subtitle` `Report documents · period · context`, `chip` `3 report documents`, `count: 3`, `footerLeft` `3 report documents`, `footerRight` `PDF · CSV` | present |
| Report rows | yes | `reports[]` in order `customer_statement`, `day_close_pack`, `trial_balance` with `report`, `content`, `period`, `context`, `output: PDF · CSV`, `defaultPeriod`, `defaultCustomer` (`Maame Serwaa Provisions`), `defaultFormat: pdf` | present; `formats: ["html", "csv", "pdf"]` and `formatsLabel: "PDF · CSV"` are additive contract fields for the export renderer |
| Panel controls | yes | `customers[]` from posted sale documents (includes `Maame Serwaa Provisions`) and `periods[]` (last 12 month labels) support the selectors; the export route resolves a customer code or an exact customer name, so the catalogue's displayed name is accepted | present (contract); controls and Export click are the UI slice |
| Export | yes | `GET /reports/documents/:kind?format=html|csv|pdf|json` renders the same `ReportDocumentResponse` model through `ReportDocumentRenderer`; `format` defaults to `json`; `html`/`csv`/`pdf` return attachments with `content-disposition` and `cache-control: no-store` | present; smoke uses `format=html`, `format=csv`, `format=pdf` and checks parity |
| Errors and refusals | implied | invalid date `422 Report · date invalid`; unknown document kind `404 Report · document not found`; unsupported format `422 Report · format invalid`; anonymous `401 Session · signed out`; supervisor/QA `403 Access · not permitted`; non-GET `405 Method · not available` | present; smoke proves invalid date, unknown kind, unsupported format, anonymous 401 and supervisor 403; the 405 guard is in the reporting handler |
| Download filenames | not drawn | `customer-statement` → `statement-{lowercase customerCode}-{to}.pdf`/`.html`/`.csv` (e.g. `statement-c-001-2026-12-13.pdf`); `day-close-pack` → `day-close-{date}.pdf`; `trial-balance` → `trial-balance-{monthEnd}.pdf` | present |

- **Missing:** interactive selector and Export-button wiring are the UI slice;
  the frame has no preview pane and the contract serves no preview HTML (the
  renderer returns a complete print document).
- **Invented:** none. The three catalogue rows are exactly the three document
  builders: customer statement, day-close pack and trial balance. No fourth
  report is advertised.
- **Divergences recorded:** the frame shows `Period 1–31 Dec 2026` and
  `Customer Maame Serwaa Provisions` as selected values; the live catalogue
  returns the full customer list and offers PDF, CSV and HTML through the same
  route. The frame's `Export` action is visual only in this slice.
- **Rework this forced:** `ReportingStore.GetCatalogue` and
  `ReportDocumentRenderer` were added; `designs/build.py` gained W4-06 checks
  for the three-document catalogue and its page placement; frame 13 was
  re-audited, re-measured, re-rendered and inspected.

## Document template parity (frames 68/69/70, 2026-12-18)

The exported statement, day-close pack and trial balance are drawn by the
report document frames `68 Customer statement`, `69 Day-close pack` and
`70 Trial balance` (`designs/renders/68.png`, `69.png`, `70.png`, inspected).
`ReportDocumentRenderer.RenderHtml` and `ReportPdfRenderer.Render` render the
same `ReportDocumentResponse` through the frame's template: shop header with
uppercase `STATEMENT OF ACCOUNT` / `DAY-CLOSE PACK` / `TRIAL BALANCE` title at
right, period and as-of line, thick rule, four-cell meta strip, optional
banner, section title + note + rule, uppercase table header band, right-aligned
numeric columns (money, counts, ratios, times), bold total row with strong
rule and band, footer note, sign-off cards and page footer.

- **Frame evidence:** PNG renders `68.png`, `69.png`, `70.png` inspected
  2026-12-18; live worker outputs re-rendered (`qlmanage` PDF → PNG, Chrome
  print HTML) and inspected: statement, pack and trial balance are each one
  page with the header, meta strip, table bands, total row, sign-off card and
  footer on the frame's geometry (`Prepared by` card label sentence case as
  drawn).
- **Present:** header title/period/as-of, meta strip, banner, sections with
  notes, tables with header band and total rows, numeric alignment, sign-off
  cards, footer, uppercase table headers.
- **Missing (recorded divergence):** the frames draw the statement `Account`
  and pack `Checks` sections as side-by-side columns/cards (account key/value
  beside a summary card; bags beside money), while the shared linear document
  model renders each section as a full-width table; frames also show the
  `Accepted differences` example row (fixture has `None accepted`).
- **Invented:** none. Every label, section and sign-off value comes from
  `ReportDocumentResponse`; the statement sign-off card carries no basis line
  (previously the API's `PreparedLabel` repeated the label).
- **Rework this forced:** `ReportPdfRenderer` rewritten from plain text lines
  to a page-layout renderer (AFM measurement, table fitting, fills, rules,
  pagination, continuation header, `page N of M`); `RenderHtml` gained the
  frame template (`<header>`, `.meta`, `.banner`, `.section-head`, numeric
  cells, sign-off cards, print CSS); `ReportingStore` stopped passing
  `PreparedLabel` as sign-off basis; test
  `ReportingTests.Report_Documents_Preserve_Template_Formatting_In_Html_And_Pdf`
  asserts both formats.
