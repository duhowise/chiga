# 52 Approval decision — parity with `52 Approval decision · AD-0001` (frame 12308)

**Frames:** `52 Approval decision · AD-0001` (frame 12308; `designs/renders/52.png`)

**Project:** Chiga · **Slice:** W3-04 · **Scope:** design-slice plus the live
append-only credit-override decision document. Interactive navigation is the UI
slice.

**Frame evidence:** per-frame `design.audit` + `design.assert --failOn high` on
`52 Approval decision · AD-0001` (page `06 Documents`); PNG
`designs/renders/52.png` (2432 × 1280, scale 2) exported and inspected
2026-12-17.
**Source:** `designs/build.py` → `build.json` → `figcraft-cli run --out
designs/nsuosika.figcraft`.
**Worker evidence:** `GET /api/v1/tenants/:tenant/approvals/decisions/:decisionNo`
and `POST /api/v1/tenants/:tenant/approvals/credit/:requestNo/decision` backed
by `src/Chiga.Core/ApprovalStore.cs`; smoke `node scripts/smoke-approvals.mjs`;
tests `ApprovalTests`.

## Frame own words

| Section | Frame's own words |
| --- | --- |
| Head | `Approval decision · AD-0001` · `Credit override · Maame Serwaa Provisions · T-1208-A` · `Decided 09:20 · 2 December 2026` |
| Banner | `Declined` · `Auntie Akos · owner · limit unchanged` |
| Left card | `Request · GH₵` — `Customer` `Maame Serwaa Provisions`, `Trip` `T-1208-A · 8 Dec 2026`, `Request` `13 bags on credit`, `Amount` `156.00`, `Asked by` `Yaw Mensah · 06:40`, `Over the limit` `100.00` |
| Right card | `Effect · GH₵` — `Reason` `Unpaid invoice`, `Limit` `200.00`, `Headroom` `56.00`, `Load · 13 bags` `cash at the stop`, `Receivables` `240.00`, `Override used` `none` |
| Checks | `Check · 156.00 − 56.00 = 100.00 over limit` `100.00`; `Check · limit 200.00 unchanged` `200.00` |
| Actions | `Open the request` · `Open the load` |

## Verdict

| Section / field / action | Frame | Worker contract | Verdict |
| --- | --- | --- | --- |
| Decision document and number | yes | append-only `approval_decisions` row formatted `AD-0001` onward; `GET /approvals/decisions/:decisionNo` returns the document or `404 Approval · not found` | present (contract) |
| Request identity and amounts | yes | `subject` `CR-0001`, `customerName`, `tripNo`, `requestedBags` 13, `requestedMinor` 15600, `limitMinor` 20000, `headroomMinor` 5600, `overLimitMinor` 10000, requester and time from the credit request row | present (contract) |
| Outcome and effect | yes | `outcome` `declined` (or `approved`), `reason` required for decline, `effect` `cash at the stop`, `overrideUsed` false on decline / true on approval, `state` from decision outcome | present (contract) |
| Checks | yes | `Check · 156.00 − 56.00 = 100.00 over limit` value `100.00`, `Check · limit 200.00 unchanged` value `200.00`; both hold | present (contract) |
| `Open the request` / `Open the load` | yes | `GET /approvals` and `GET /dispatch/load-outs/:tripNo` are readable; interactive navigation is the UI slice | present (contract); UI deferred |
| Append-only and self-approval | no separate frame | `approval_decisions` triggers reject update/delete; a decision by the request creator is `422 Approval · self approval`; a repeat decision is `409 Approval · already decided` | present |
| Legacy fixture note | not shown | the frame uses the W0-05 `T-1208-A` example; the live smoke exercises `T-1201-A`/`CR-0001` and the same decision fields and checks | present (design fixture vs live example) |

- **Missing:** none at W3-04 contract scope; interactive links are the UI slice.
- **Invented:** none. The decision is an append-only document over the request
  and load-out snapshot; it never rewrites the limit or the request.

## Rework this forced

- `ApprovalStore.DecideCredit` validates outcome/reason/actor, refuses
  self-approval, allocates the next `AD-` number and writes one append-only row
  with the request amount; `ReadDecision` recomputes headroom and the two checks
  from the stored request.
- `node scripts/smoke-approvals.mjs` proves `AD-0002` declined with reason
  `Unpaid invoice`, the load-out's 10 bags cash-at-stop projection, the
  unchanged `1000` minor limit / `1000` headroom / `200` over-limit values and
  the repeat-decision refusal.
