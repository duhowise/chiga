# 77 Recall · RC-0001 · credited — parity with `77 Recall · RC-0001 · credited` (frame 11176)

**Frames:** `77 Recall · RC-0001 · credited` (frame 11176; `designs/renders/77.png`)

**Project:** Chiga · **Slice:** W2-05 · **Scope:** design-slice plus credit
note/refund postings, the money partition, tax inside the value and loss at
cost. The interactive screen is the UI slice; sale documents and payment
ledgers are W3-05/W4; stock custody is W2-06/W2-07.

**Frame evidence:** per-frame `design.audit` + `design.assert --failOn high` on
id 10671 (page `06 Documents`, 1216 × 856 logical); PNG
`designs/renders/77.png` (2432 × 1712, scale 2) re-exported and inspected
2026-12-17.
**Source:** `designs/build.py` → `build.json` → `figcraft-cli run --out
designs/nsuosika.figcraft`.
**Worker evidence:** `POST /api/v1/tenants/:tenant/production/recalls/:recallNo/credit`
and `GET /api/v1/tenants/:tenant/production/recalls/:recallNo` in
`src/Chiga.Worker/TenantDurableObject.cs` → `src/Chiga.Core/BatchStore.cs`;
migration `0013 recall credits` in `src/Chiga.Core/TenantMigrations.cs`; smoke
`node scripts/smoke-recall-credit.mjs`; tests `BatchRecallTests`; copy audit
`python3 scripts/copy-audit.py`.

## Frame own words

| Section | Frame's own words |
| --- | --- |
| Header / report bar | `Recall · RC-0001` · `B-0412-A · 489 good bags · closed 3 December 2026`; meta `Closed 16:20 · Auntie Akos`; `Batch` `B-0412-A · expires 1 Mar 2027`; `Reason` `Coliform after release`; `Status` `Credited · 489 bags` |
| Recovery | `Recovery · bags with customers` — `Returned to quarantine` `401`; `Written off · not recoverable` `58` |
| Money card | `Money · GH¢`; columns `Document · Kind · Bags · Value · Tax · Refunded`; rows `CN-RC-0001-01` `Credit note` `200` `1,120.00` `186.67` `—`; `RF-RC-0001-02` `Refund` `259` `1,450.40` `241.73` `1,450.40`; footer `459 bags` · `2 documents` · `459` · `2,570.40` · `428.40` · `1,450.40`; `Loss at cost` `2,570.40` |
| Checks | `Check · 1 credit note + 1 refund = 2 documents` → `2`; `Check · 1,120.00 credited + 1,450.40 refunded + 0.00 unrecovered = 2,570.40 settled value` → `2,570.40`; `Check · 459 bags × 5.60 = 2,570.40 loss at cost` → `2,570.40` |
| Actions | `Open the batch` · `Open the stock position` |

## Verdict

| Section / field / action | Frame | Worker contract | Verdict |
| --- | --- | --- | --- |
| Header, closed actor/time, credited status | yes | recall status remains `closed`; once credits exist the response carries `money`, which the UI renders as `Credited · 489 bags` (the chip is a display state, not a second stored status) | present (contract); UI deferred |
| Recovery rows | yes | sums notice outcomes `returned` and `written_off`; identical to frame 62 | present |
| Money card columns/rows | yes | `RecallMoneyResponse.rows[]` carries one row per settled stop: `kind` (`credit_note`/`refund`), document number, settled bags, gross, tax, refunded and loss at cost; `kind` is a credit note when the delivered allocation's documents name an invoice (`INV`), otherwise a refund | present (policy recorded) |
| Document numbers | yes | `CN-{recallNo}-{stopSequence:00}` for credit notes and `RF-{recallNo}-{stopSequence:00}` for refunds, numbered in register order; smoke produces `CN-RC-0001-01` and `RF-RC-0001-02` | present |
| Money footer and loss at cost | yes | totals derive from rows: `documents`, `settledBags` (deduplicated by stop), `grossMinor`, `taxMinor`, `refundMinor`, `lossAtCostMinor = settled bags × batch CPGB` | present |
| Partition check | yes | `credited` = credit-note gross; `refunded` = sum refunds; `unrecovered = gross − credited − refunded`; label and value match frame `77` when rows are 1,120.00 credit + 1,450.40 refund and gross 2,570.40 | present |
| Loss-at-cost check | yes | `Check · 459 bags × 5.60 = 2,570.40 loss at cost`, computed from deduplicated settled bags and the recall's CPGB | present |
| Tax inside value | yes | tax is computed from the product's configured inclusive tax rate in force on the recall's business date; with the 20% inclusive rate in smoke, `112,000` carries `18,667` and `145,040` carries `24,173`, summing to `428.40` | present |
| `Open the batch` / `Open the stock position` | yes | trace embeds the recall and credits; stock position is W2-06/W2-07 | present (contract) / missing (W2-06/W2-07) |
| Credit role and refusals | yes | `POST .../credit` requires `Receivables.CreditNotes.Write` + CSRF (accountant); owner/QA 403; anonymous 401; open recall 409 `Recall credit · recall not closed`; repeated credit 409 `Recall credit · already credited`; no settled stops 422 `Recall credit · nothing to credit`; missing document 422 `Recall credit · document missing`; missing value 422 `Recall credit · value missing` | present |
| Append-only postings | backend | `production_recall_credits` carries no update/delete path and SQLite triggers abort UPDATE and DELETE with `recall credits are append-only`; notices carry the same triggers; the recall close timestamp/actor survive credit unchanged | present |

- **Missing (recorded, owning slice):** interactive credited screen and the
  `Credit the customers` transition (UI slice); sale documents, invoices and
  receipts as first-class rows and payment allocation ledgers (W3-05/W4) — the
  current policy uses allocation lineage documents to choose credit note vs
  refund; `Open the stock position` (W2-06/W2-07).
- **Invented:** none. The frame's 200/259 bag split and 1,120.00/1,450.40 values
  are reproduced by invoice and cash allocation lineage; the frame's tax equals
  the 20% inclusive rate in force. No second ledger: `production_recall_credits`
  is an append-only document record attached to one recall; gross is the
  allocation's recorded value (partial allocation rows prorate it), tax is
  derived from configured tax-rate parts, and loss at cost uses the batch CPGB.
- **Divergence recorded:** because the greenfield has no receivables ledger yet,
  `unrecovered` is zero unless recorded value is missing; a single stop produces
  one document kind chosen from its allocation documents rather than a partial
  paid/outstanding split. When W3-05/W4 add sale documents and payments, the
  credit document split can move to actual outstanding/paid amounts without
  changing the frame contract or the credit table shape.

## Rework this forced

- Migration `0013 recall credits` creates `production_recall_credits` per stop
  with doc number, kind, settled bags, gross/tax/refund/loss-at-cost, currency,
  business date and poster, unique `(recall_no, stop_id, kind)` and append-only
  triggers; it also makes `production_recall_notices` append-only.
- `BatchStore.CreditRecall` requires a closed, uncredited recall; builds drafts
  from distinct settled stops and register order; computes gross from the
  allocation's recorded value, tax inside gross from the product's inclusive tax
  rate in force, loss at cost from CPGB; inserts drafts only after all validate;
  reads the recall back with `money`.
- `ReadMoney` builds the frame's exact labels, pluralisation and values; its
  checks recompute the partition and loss identities rather than copying frame
  strings.
- `scripts/smoke-recall-credit.mjs` proves the exact frame 77 rows/totals in a
  fresh workerd, including the 1 credit note + 1 refund = 2 documents check,
  the 1,120.00 + 1,450.40 + 0.00 = 2,570.40 partition and 459 × 5.60 = 2,570.40
  loss at cost; it also exercises tax-rate configuration, close/credit role
  separation, append-only refusal paths and blocker clearing.
- W2-05 design checks add the money columns/rows/footer, check labels,
  loss-at-cost identity and credited actions (461 identities total); `77.png`
  exported at scale 2 and inspected 2026-12-17.

## Observed

- `python3 scripts/design-gate.py design` → `DESIGN GATE PASS` (461 identities,
  118 frames, no painted overlaps).
- `dotnet test Chiga.slnx --no-restore` → 80 passed, including
  `Close_And_Credit_Hold_Money_Checks_Block_Day_Close_And_Refuse_Repeat`,
  `Credit_Without_Tax_Rate_Posts_One_Refund_And_Withholds_No_Zero_Tax`, and
  append-only trigger assertions.
- `node scripts/smoke-recall-credit.mjs` → `RECALL CREDIT SMOKE PASS`; credit
  rows `CN-RC-0001-01` (200 bags, 112,000 gross, 18,667 tax, 0 refunded,
  112,000 loss) and `RF-RC-0001-02` (259 bags, 145,040 gross, 24,173 tax,
  145,040 refunded, 145,040 loss); totals 2 documents, 459 bags, 257,040 gross,
  42,840 tax, 145,040 refunded, 257,040 loss; checks hold; repeat credit 409;
  day close unblocked; health `13/0 · 48 tables · SQLite 496 KB`.
- `python3 scripts/copy-audit.py` → `439 state words · 51 refusal literals · 0
  findings`.

## Interactive UI (2026-12-18)

The interactive form or action for this frame is now wired in
`src/Chiga.Worker/public/screens.js` and covered by
`tests/e2e/specs/product-ui-actions.spec.mjs`; see
`docs/product/parity/product-ui-actions.md`. Earlier "UI deferred" notes in
this record describe the pre-UI contract slice only.
