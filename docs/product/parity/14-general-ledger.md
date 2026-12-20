# 14 General ledger — parity with `14 General ledger` (frame 8806)

**Frames:** `14 General ledger` (frame 8806; `designs/renders/14.png`)

**Project:** Chiga · **Slice:** W4-06 · **Scope:** design-slice plus the derived
general ledger read contract: account list, account movement rows, control
checks and the empty-movement note. Nothing is posted as a journal.

**Frame evidence:** per-frame `design.audit` + `design.assert --failOn high` on
id 7210 (page `04 Accountant`) — 0 findings; PNG `designs/renders/14.png`
(2896 × 2048, scale 2; frame 1448 × 1024) re-exported and inspected 2026-12-18.
**Source:** `designs/build.py` → `build.json` → `figcraft-cli run --out
designs/nsuosika.figcraft`.
**Worker evidence:** `GET /api/v1/tenants/:tenant/ledger/accounts?asOf=2026-12-01`
and `GET /api/v1/tenants/:tenant/ledger/accounts/1200?from=2026-12-01&to=2026-12-01`
(alias under `/reporting/ledger/...`) backed by `ReportingStore.ListLedgerAccounts`
and `GetLedgerAccount`; `Reporting.Ledger.Read` (accountant; owner refused `403
Access · not permitted`; anonymous `401 Session · signed out`); smoke
`node scripts/smoke-reporting.mjs`; test
`ReportingTests.Owner_View_Ledger_Trial_Balance_And_Statements_Tie_On_The_Fixture_Day`.

## Frame own words

| Section | Frame's own words |
| --- | --- |
| Page head | `General ledger · 1200 Receivables` · `1200 Receivables · 1 December 2026` · chip `1 Dec 2026 · opening GH¢0.00` |
| Controls | `Account` `1200 Receivables`; `Party` `All 2`; `Range` `1 Dec – 1 Dec 2026` |
| Movement table | Columns `Date`, `Document`, `Party`, `Due`, `Debit`, `Credit`, `Balance`; rows `1 Dec` `INV-0891` `Maame Serwaa Provisions` `8 Dec 2026` `144.00` `—` `144.00`; `1 Dec` `INV-0892` `Golden Spoon Chop Bar` `8 Dec 2026` `96.00` `—` `240.00`; foot `Total` `2 documents` `240.00` `0.00` `240.00` |
| Account panel | `Account 1200 · GH¢`; `Type` `asset · control`; `Opening` `0.00`; `Debits` `240.00`; `Credits` `0.00`; `Closing` `240.00`; `Control check` — `Sum of open items` `240.00` (held), `Aging · oldest open` `7 days` |
| Note | `— no movement · 0.00 moved nothing` |

## Verdict

| Section / field / action | Frame | Worker contract | Verdict |
| --- | --- | --- | --- |
| Head, controls and ledger identity | yes | `code: 1200`, `name: Receivables`, `title: General ledger · 1200 Receivables`, `subtitle: 1200 Receivables · 1 December 2026`, `openingLabel: Opening GH¢ 0.00`, `rangeStart`/`rangeEnd`: `2026-12-01`, `rangeLabel: 1 December 2026`, `partyCount: 2`, `partyLabel: All 2` | present; the frame's control `Range 1 Dec – 1 Dec 2026` combines the start and end dates |
| Movement rows and running balance | yes | `rows[]`: `INV-0891` (`1 Dec`, `8 Dec 2026`, debit 14400, credit 0, balance 14400) and `INV-0892` (`1 Dec`, `8 Dec 2026`, debit 9600, credit 0, balance 24000); each row comes from posted sale documents; foot labels `2 documents`, `240.00`, `0.00`, `240.00` | present |
| Account panel and controls | yes | `typeLabel: asset · control`, `openingMinor: 0`, `debitsMinor: 24000`, `creditsMinor: 0`, `closingMinor: 24000`; controls include `Sum of open items` `240.00` with `holds: true` and `Aging · oldest open` `7 days` | present; control tie reads open invoices from the receivables projection |
| Empty state note | yes | `emptyNote: — no movement · 0.00 moved nothing` (rendered literally with the em dash via `EmDash`; the audit sees the interpolated form); an account with no movement returns `200` with zero rows and the same note | present; smoke proves `2200` empty ledger and `404 Report · account not found` for `9999` |
| Account list | not drawn | `GET /ledger/accounts?asOf=` returns `accounts[]` with code, name, type, `typeLabel`, debit, credit and closing minor, plus `mappingVersion: v3`, `basis` and `count` | present; smoke proves nine derived accounts |
| Refusals and role gates | no separate frame | invalid `from`/`to`/`asOf` `422 Report · date invalid`; `from > to` `422 Report · period invalid`; unknown account `404 Report · account not found`; anonymous `401 Session · signed out`; owner `403 Access · not permitted`; accountant `200` | present; smoke proves owner 403 and anonymous 401 |
| Mapping | not on this frame | mapping version `v3`; the ledger is a projection of posted documents, money movements, payouts, payables and cost allocations; no journal table exists | present; frame 15 carries the seven-rule map |

- **Missing:** interactive account/party/range selectors and row links are the
  UI slice; the account list is available through the JSON endpoint.
- **Invented:** none. The frame's two rows are the two posted credit invoices;
  running balances come from the derived postings, not a stored balance.
- **Divergences recorded:** for a single-day range `rangeLabel` is
  `1 December 2026` while the frame's control draws the span form
  `1 Dec – 1 Dec 2026` from `rangeStart`/`rangeEnd`. The frame's `Control
  check` uses green text for the tied sum; the live control carries `holds`
  so the UI can apply the same tone. The frame does not draw the
  zero-movement state, but the note is part of the contract and is proved by
  the smoke.
- **Rework this forced:** `ReportingStore` added the derived account ledger,
  running balances and control checks; W4-06 design checks assert the
  receivables control tie; frame 14 was re-audited, re-measured, re-rendered
  and inspected.
