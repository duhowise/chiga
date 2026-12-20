# Public batch passport — parity with `Public batch passport` (frame 274)

**Frames:** `Public batch passport` (frame 274; `designs/renders/public-batch-passport.png`)

**Project:** Chiga · **Slice:** W6-01 · **Frame:** `Public batch passport`
(id 249) on page `00 Map` (1216 × 720; scale-2 render
`designs/renders/public-batch-passport.png` 2432 × 1440).
**Frame evidence:** added to `designs/build.py`, audited, measured and
overlap-checked per frame in the W6-01 design gate; exported at scale 2 and
inspected 2026-12-18.
**Surface:** `src/Chiga.Core/PassportDtos.cs` (`BatchPassportResponse`,
`PassportCache`, `PassportPage.RenderHtml`), `BatchStore.GetPassport` /
`FindBatchCodeForRun`, `src/Chiga.Worker/Worker.cs` (`ServePassportAsync`, KV
`PASSPORTS` + DO fallback), `TenantDurableObject.cs` (`/public/passport/` and
`InvalidatePassportAsync` on QA release and recall raise), `ShellPolicy`
(`/passport` bypass).

## Frame sections and labels

| Frame section | Frame's own words |
| --- | --- |
| Page head | `Batch passport` · `Adom Nsuo Pure Water · public batch status` · `Public · no sign-in` |
| Released card | `Released` · `Batch — B-0412-B` · `Product — Sachet water · bag` · `Best before — 1 Mar 2027` · `Status — Released` · `Released — 1 December 2026 · 16:00` |
| Recalled card | `Recalled` · `Batch — B-0412-A` · `Product — Sachet water · bag` · `Best before — 1 Mar 2027` · `Status — Recalled` · `Recall — RC-0001` · `Reason — Coliform after release` · `Raised — 1 December 2026` · `Action — Do not sell · return to the shop` |
| Route line | `Public page · /passport/adom-nsuo/B-0412-A · no sign-in` |
| Rule note | `No customer · rider · price · ledger field · status updates on QA release and recall` |

The frame draws both states on one page; a live page renders one batch, so a
batch shows the released card or the recalled card, never both.

## Verdict

| Section / field / action / state | Frame | Code | Verdict |
| --- | --- | --- | --- |
| Page head | `Batch passport` / `{shop} · public batch status` / `Public · no sign-in` | the JSON path carries `shopName`; the HTML page renders the same title, shop line and chip | present |
| Released state | `Batch`, `Product`, `Best before`, `Status — Released`, `Released` | `BatchStore.GetPassport` maps a batch with no recall to `status: released`, `statusLabel: Released`, `releasedLabel` `d MMMM yyyy · HH:mm`, and null recall fields; HTML omits the recall rows | present |
| Recalled state | `Status — Recalled`, `Recall`, `Reason`, `Raised`, `Action` | a `production_recalls` row maps to `status: recalled`, `statusLabel: Recalled`, `recallNo`, `recallReason`, `recallRaisedOnLabel`, `actionLabel: Do not sell · return to the shop` | present |
| Route line | `/passport/adom-nsuo/B-0412-A` | `publicPath` is `PassportCache.PathFor(shopCode, batchCode)`; the HTML page prints `Public page · {path} · no sign-in` | present |
| Rule note | `No customer · rider · price · ledger field · status updates on QA release and recall` | `PassportCache.Note` is the same string in JSON and HTML; copy audit passes | present |
| No PII or ledger field | `No customer · rider · price · ledger field` | the projection reads only batch code, product, expiry, release time, recall number/reason/raised date and shop name; JSON keys are exactly the 15 allow-listed fields; tests assert the serialized body has no cost/money/cash/credit/receivable/bags/customerCode/riderCode/releasedBy/`GH¢` | present |
| Public read-only | `Public · no sign-in` | both public routes answer with no session cookie; they are `GET` only, carry no write action, and `/passport` bypasses the shell | present |
| Cache and immediate recall | `status updates on QA release and recall` | `PASSPORTS` KV key `passport:v1:<tenant>:<batchCode>` (TTL 300 s) answers `x-passport-cache: hit`; a miss asks the tenant DO and stores the JSON; QA release and recall raise delete the key so the next read re-projects (`miss` → `Recalled`) | present |
| Unknown batch | not drawn | blank or unknown batch `404 Passport · not found` on both JSON and HTML routes | present (contract) |
| No script on the public page | not drawn | `PassportPage.RenderHtml` emits no `<script>`, escapes `& < > " '` and leaves the frame's `·` text intact | present |
| Two cards on one frame | both released and recalled cards are drawn | one live batch answers one state; the two drawings are the two states | divergence, kept — the frame documents both states; the page renders the one that is true |

## What the network proves

`node scripts/smoke-passport.mjs` (`PASSPORT SMOKE PASS`) on a fresh tenant:

- `POST /api/v1/public/onboarding`, a released `R-0411` / `B-0412-A`, then
  `GET /api/v1/public/tenants/adom-passport/batches/B-0412-A/passport` with no
  session returns `200`, `x-passport-cache: miss`, `shopCode`
  `adom-passport`, `shopName` `Adom Nsuo Pure Water`, `batchCode` `B-0412-A`,
  `productName` `Sachet water · bag`, `status` `released`, `statusLabel`
  `Released`, `recallNo`/`recallReason`/`recallRaisedOnLabel`/`actionLabel`
  `null`, `publicPath` `/passport/adom-passport/B-0412-A`, and exactly the 15
  allow-listed JSON keys. A second call is `x-passport-cache: hit` with the
  identical body; neither body contains cost/money/cash/credit/receivable/
  bags/customerCode/riderCode/releasedBy or `GH¢`.
- `GET /passport/adom-passport/B-0412-A` returns `200 text/html` with
  `Batch passport`, the shop, `B-0412-A`, `Public · no sign-in`, `Released`
  and the rule note, no `<script>` and no ledger token.
- `GET .../batches/B-NOPE/passport` and `/passport/adom-passport/B-NOPE` return
  `404 Passport · not found`.
- QA raises `RC-0001` (`Coliform after release`); the next public JSON read is
  `x-passport-cache: miss` with `status: recalled`, `statusLabel: Recalled`,
  `recallNo: RC-0001`, `recallReason: Coliform after release`, a raised label
  and `actionLabel: Do not sell · return to the shop`; the next read is `hit`
  with the recalled body. The HTML page shows `Recalled`, `RC-0001`,
  `Coliform after release` and `Do not sell · return to the shop` with no
  ledger token; health reads `26/0 · 93 tables · SQLite 1112 KB`.

`tests/Chiga.Tests/PublicPassportTests.cs` (7 tests, 130 total) covers the
released projection and its exact JSON key allow-list, the recalled projection,
unknown/blank `404 Passport · not found`, HTML escaping (`<b>` becomes
`&lt;b&gt;`, no `<script>`), the released HTML omitting recall rows, the
`passport:v1:…` key shape, and `FindBatchCodeForRun`.

## Divergences and deferred deliberately

- The frame's `B-0412-B` / `B-0412-A` dates are the Ashaiman Tuesday snapshot;
  the smoke releases a batch on the current clock, so it asserts the date shape
  and labels rather than a fixed day.
- The page is rendered server-side with inline CSS and no JavaScript; the
  public origin carries the same security headers as the app origin (inline
  style is allowed by `style-src 'self' 'unsafe-inline'`).
- No batch search field is drawn: the passport is opened from a batch code
  (`07 Batch traceability` links its batch chip to `Public batch passport`).

## Missing and invented

- **Missing:** none at the W6-01 scope; no interactive batch-search field is drawn in the frame.
- **Invented:** none. The page exposes exactly the allow-listed passport projection with no script and no ledger token.
