# Statement imports · bank and MoMo — parity with `Statement imports · bank and MoMo` (frame 1717)

**Frames:** `Statement imports · bank and MoMo` (frame 1717; `designs/renders/statement-imports-bank-momo.png`)

**Project:** Chiga · **Slice:** R-47 (go-live queue) · **Scope:** owner Money
screen for bank and MoMo statement imports: the batches, every imported line
with its match, state, movement and reject reason, the open-line Accept /
Reject controls, and the import card.

**Frame evidence:** per-frame `design.audit` + `design.assert --failOn high` on
id 1717 — score 100, 0 findings; PNG
`designs/renders/statement-imports-bank-momo.png` (2896 × 2992, scale 2;
frame 1448 × 1496) exported and inspected 2026-12-20 (three stats, the
nine-column batches table with its footer, the eleven-column lines table, the
ledger note and the `Import statement` card with its six-column line editor).
**Source:** `designs/build.py` → `build.json` → `figcraft-cli run --out
designs/nsuosika.figcraft`; page `01 Owner`; owner rail.
**Worker evidence:** `GET /api/v1/tenants/:tenant/statement-imports`,
`POST /api/v1/tenants/:tenant/statement-imports`,
`GET /api/v1/tenants/:tenant/statement-imports/:batchNo`,
`POST /api/v1/tenants/:tenant/statement-imports/:batchNo/lines/:lineNo/accept`,
`POST /api/v1/tenants/:tenant/statement-imports/:batchNo/lines/:lineNo/reject`
in `src/Chiga.Worker/Worker.cs` → `HandleStatementImportAsync` in
`src/Chiga.Worker/TenantDurableObject.cs` → `StatementImportStore`; unit
coverage in `tests/Chiga.Tests/StatementImportTests.cs`; UI in
`src/Chiga.Worker/public/screens.js` (`renderStatementImports`) and the owner
`Money` rail item in `src/Chiga.Worker/public/app.js` (`ROLES`).
**UI evidence:** `tests/e2e/specs/product-ui-actions.spec.mjs` test
`Statement imports match a bank charge, accept an unmatched fuel line and
reject an unknown transfer` — posts a bank charge, imports three lines (one
matches `MV-0001`, two are unmatched), accepts the matched line (no new
movement) and one unmatched line (`SI-0002`), imports a second batch
(`STMT-0003`), rejects its line with `Not ours`, and checks the API
(`batchNo` `STMT-0003`, two movements `MV-0001` and `SI-0002`, the rejected line
never posts).

## Frame sections and labels

| Section | Frame's own words |
| --- | --- |
| Title | `Statement imports` |
| Subtitle | `Owner · bank and MoMo statement import · accept or reject lines` |
| Chip | `2 batches · 4 lines · 2 accepted` |
| Rail | Owner: Money `Overview`, `Approvals`, `Debtors`, `Cash book`, `Statement imports` (active), `Day close`, `Reports` · Operations `Production`, `Batches`, `Goods received`, `Load-out`, `Dispatch`, `Settlement` · Books `Statements`, `Stock`, `Rider variance` · Setup `Product lines`, `Price list`, `Pricing guardrails`, `Tax rates`, `Customers`, `Routes`, `Riders`, `Retention`, `Shop settings`, `Roles`, `Opening balances` · Staff `Payroll` · `Not in this role · ledger reports · accountant` |
| Stats | `Batches` `2` (`1 account · 1 source`) · `Lines` `4` (`0 duplicates · 4 added`) · `Accepted` `2` (`1 linked · 1 posted`) |
| Batches table | Columns `Batch`, `Account`, `Source`, `Statement ref`, `Imported`, `Added`, `Duplicates`, `Accepted`, `Rejected`; rows `STMT-0001 · CASH-01 · GCB statement · ST-12 · 12 Dec 2026 · 3 · 0 · 2 · 0`, `STMT-0003 · CASH-01 · GCB statement · ST-12b · 12 Dec 2026 · 1 · 0 · 0 · 1`; footer `2 batches` · `4` · `0` · `2` · `1` |
| Lines caption | `Lines · 4 lines · 2 accepted · 1 unmatched · 1 rejected` |
| Lines table | Columns `Batch`, `Line`, `Date`, `Narration`, `Payee`, `Amount`, `Direction`, `State`, `Movement`, `Reason`, `Action`; rows `STMT-0001 · 1 · 10 Dec 2026 · Bank charges · GCB · 50.00 · Out · Accepted · MV-0001 · — · —`, `STMT-0001 · 2 · 11 Dec 2026 · Diesel for generator · GOIL · 20.00 · Out · Accepted · SI-0002 · — · —`, `STMT-0001 · 3 · 11 Dec 2026 · Fuel top-up · GOIL · 30.00 · Out · Unmatched · — · — · Accept · Reject`, `STMT-0003 · 1 · 12 Dec 2026 · Unknown transfer · Unknown · 10.00 · Out · Rejected · — · Not ours · —` |
| Ledger note | `Original narration and payee are kept · duplicates are dropped by fingerprint · nothing posts until a line is accepted` |
| Import statement card | `Import statement`; fields `Account code`, `Source name`, `Statement ref`; `Lines` editor with `Add line` and columns `Value date`, `Narration`, `Payee`, `Amount`, `Direction`, `Reference`; rows `10 Dec 2026 · Bank charges · GCB · 50.00 · Out · ST-12-1`, `11 Dec 2026 · Diesel for generator · GOIL · 20.00 · Out · ST-12-2`, `11 Dec 2026 · Fuel top-up · GOIL · 30.00 · Out · ST-12-3`; action `Import statement` |

## Verdict

| Section / column / state | Frame | Worker surface | Verdict |
| --- | --- | --- | --- |
| Title, subtitle | yes | shell header title is the rail label `Statement imports`; the screen subtitle line is `Statement imports · bank and MoMo` | present |
| Chip `2 batches · 4 lines · 2 accepted` | yes | `StatementImportBatchListResponse.count`, `lineCount` and the accepted count over `lines[].state` | present |
| Rail item | yes | `Statement imports` is the fifth owner `Money` item, after `Cash book` (`ROLES` in `app.js`, `NAV["owner"]` in `designs/build.py`); withheld note unchanged | present |
| `Batches` stat | yes | `count` with note `{n} account(s) · {n} source(s)` over the batches | present |
| `Lines` stat | yes | `lineCount` with note `{n} duplicates · {n} added` summed from `duplicateCount` / `addedCount` | present |
| `Accepted` stat | yes | accepted lines with note `{n} linked · {n} posted`: linked when `postedMovementNo` equals `matchedMovementNo`, posted when it does not | present |
| Batches table — `Batch`, `Account`, `Source`, `Statement ref` | yes | `batchNo` (`STMT-0001`), `accountCode`, `sourceName`, `statementRef` (`—` when null) | present |
| Batches table — `Imported` | yes | `importedAt` through `dateLabel` | present |
| Batches table — `Added`, `Duplicates`, `Accepted`, `Rejected` | yes | `addedCount`, `duplicateCount`, `acceptedCount`, `rejectedCount`; footer `{n} batches` and the four sums | present |
| Lines caption `Lines · …` | yes | line count, accepted, unmatched and rejected counted from `lines[].state` | present |
| Lines — `Batch`, `Line`, `Date`, `Narration`, `Payee` | yes | the batch's `batchNo`, `lineNo`, `valueDate` through `dateLabel`, `narration` (kept verbatim), `payee` (`—` when null) | present |
| Lines — `Amount`, `Direction` | yes | `amountMinor`, `direction` `in` / `out` rendered `In` / `Out` | present |
| Lines — `State` | yes | `stateLabel` `Matched` / `Unmatched` / `Accepted` / `Rejected` | present |
| Lines — `Movement` | yes | `postedMovementNo ?? matchedMovementNo ?? '—'` (`MV-0001` linked, `SI-0002` posted) | present |
| Lines — `Reason` | yes | `rejectReason` (`Not ours`), `—` when unset | present |
| Lines — `Action` | yes | an open line (`matched` / `unmatched`) renders `Accept`, a reject-reason input and `Reject`; decided lines render `—`; controls only with `Configuration.Settings.Write` | present |
| Ledger note | yes | `StatementImportStore` header: narration and payee are retained, duplicates are dropped by fingerprint, candidates match without auto-posting, rejected lines never post | present |
| `Import statement` card | yes | `StatementImportRequest`: `accountCode` (select over `/money/accounts`), `sourceName`, `statementRef`, `lines[{lineNo, valueDate, narration, payee, amountMinor, direction, reference}]` → `POST /statement-imports`; `lineNo` is the editor row order | present |
| Refusals | yes | `Statement import · unreadable`, `account required`, `account not found`, `source required`, `reference too long`, `lines required`, `line required`, `line number invalid`, `date invalid`, `narration required`, `payee too long`, `amount required`, `direction invalid`, `reason too long`, `nothing to import` (409), `batch not found` (404), `line not found` (404), `already accepted` (409), `already rejected` (409), `line invalid`; acceptance also surfaces `Opening · period locked` and the cash-book period refusal; all render in the feedback banner | present |
| Empty states | yes | `No statement batches`, `No statement lines`; the Import card renders for a write grant even when no batch exists | present |
| Permissions and CSRF | yes | `Configuration.Settings.Read` on every GET, `Configuration.Settings.Write` on every POST and the `X-CSRF-Token` header on mutations; the Import card and the line Accept / Reject controls render only with the write grant | present |

- **Missing:** none at R-47 scope; the live screen draws every section, column,
  field and action on frame 1717.
- **Invented:** none literal. Three live states are derived from the contract
  rather than drawn on the frame: the empty register (`0` counts, `—` dates),
  plural notes (`{n} batches`, `{n} account(s)`), and the `In` / `Out`
  direction labels (the API sends `in` / `out`). The frame leaves one
  `STMT-0001` line (`Fuel top-up · GOIL · 30.00`, column shape identical to the
  test's fuel line) in `Unmatched` so the open-line `Accept · Reject` controls
  are drawn next to an accepted and a rejected line. `StatementImportBatchResponse`
  also carries `accountName`, `importedBy` and the batch-level `matchedCount` /
  `unmatchedCount`; those are not drawn as columns (the lines table shows each
  line's state instead).
- **Batch numbers jump:** `statement_import.sequence` is shared between batch
  numbers and posted movements (`STMT-{n}` and `SI-{n}`), so after `SI-0002`
  the second import is `STMT-0003` — the frame and the Playwright flow both
  show that, not `STMT-0002`.

## Rework this forced

- Adding `Statement imports` to the owner `Money` group moves the owner rail
  one row: the seventeen rail-driven owner frames (`01`, `02`, `13`, `21`, `31`,
  `32`, `33`, `42`, `48`, `57`, `60`, `64`, `65` and the shell frames) grew
  1416 → 1456, `00 Roles and navigation` grew 1196 → 1224 and the three shell
  frames (`111`, `112`, `113`) grew 1136 → 1180 after the rail clip at 1148
  (`Rail` 232 × 1140 held children reaching 192 × 1115) failed the audit; all
  18 renders were re-exported (`2896 × 2912`, `2432 × 2448`, `2896 × 2360`) and
  their parity records follow the new dimensions and frame ids. All 132 frames
  were re-audited and the 116 parity records citing frame ids were re-synced to
  the shifted ids.
- `00-map.md` still quoted the pre-R-44 owner rail (no `Staff` group, no
  `Opening balances`), the pre-R-45 supervisor rail (no `Consignments`) and the
  pre-R-46 accountant rail (no `Returnables`); its role rows now quote the map
  frame's words as drawn. The `111` record's rail counts moved 16 → 17 and
  26 → 27.
- The screen sits on the owner rail because every statement-import write route
  requires `Configuration.Settings.Write`, which the owner role holds and no
  other role seed does; the frame sits after `02 Debtors` in the build order,
  matching its rail rank 4 on `01 Owner`.
