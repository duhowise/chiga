# 11 QA release queue — parity with `11 QA release queue` (frame 5237)

**Project:** Chiga · **Slice:** W2-03 contract; W6-05 parity closure · **Scope:**
design-slice plus the QA release, hold and QC-spec contract that feeds the
queue; the interactive QA queue screen remains the UI slice.

**Frames:** `11 QA release queue` (frame 5237; `designs/renders/11.png`)

**Frame evidence:** per-frame `design.audit` + `design.assert --failOn high` on
id 5237 — score 100, 0 findings; PNG `designs/renders/11.png` (2896 × 1720,
scale 2) inspected 2026-12-18 for the W6-05 parity closure.
**Source:** `designs/build.py` → `build.json` → `figcraft-cli run --out
designs/nsuosika.figcraft`; page `03 QA`.
**Worker evidence:** `GET /api/v1/tenants/:tenant/production/runs` and
`GET …/production/batches` expose the released/held batches, good bags, sample
reference, expiry, decision and release stamp; `POST …/runs/:runNo/release`,
`POST …/runs/:runNo/hold` and `POST …/runs/:runNo/reject` are QA-only
(`Production.Releases.Manage`); `GET …/production/qc-specs`, `POST …/qc-specs`
and `POST …/qc-specs/:id/corrections` supply the spec controls; the
`production/reject-reasons` and `production/qa-reasons` routes supply the hold
reason words. Rules in `src/Chiga.Core/QaStore.cs` and `QaDtos.cs`; coverage
in `QaReleaseTests` and the `smoke-qa.mjs` smoke.

## Frame sections and labels

| Section | Frame's own words |
| --- | --- |
| Head | `QA release · 2 batches · 1 December 2026` · `1 December 2026 · released and held today` · chip `2 released · 0 held · 0 waiting` |
| Rail | QA: `Release queue` selected; `Quality` (`Release queue`, `Batches`); `Read only` (`Production`); footer `Not in this role · load-out · dispatch · money` |
| Counters | `Awaiting release` `0` `0 runs waiting`; `Released today` `978` `2 batches · micro due 2 Dec`; `In quarantine` `0` `0 bags held`; `Machine rejects` `22` `6 seal leak · 16 underfill` |
| Batch table | Columns `Batch`, `Run`, `Machine`, `Shift`, `Good bags`, `Sample`, `Result`, `Best before`, `Decision`, `Released`; rows `B-0412-A` · `R-0411` · `M-01` · `A` · `489` · `LAB-2026-1201-01` · `pass` · `1 Mar 2027` · `released` · `12:30 · Auntie Akos`; `B-0412-B` · `R-0412` · `M-02` · `B` · `489` · `LAB-2026-1201-04` · `pass` · `1 Mar 2027` · `released` · `16:00 · Auntie Akos`; foot `Total` `978` `2 released` |
| Hold card | `Hold B-0412-B · 489 bags`; reasons `Seal leak`, `Underfill`, `Turbidity`, `Coliform`, `Weight below spec`; action `Hold and quarantine 489 bags` |
| `Release controls` card | `Released today` `2`; `Held today` `0`; `Shelf life` `90 days from release`; `Next batch due` `R-0501 · 2 Dec 06:00` |
| Footer actions | `Record a QC spec`; `Correct a QC spec` |

## Verdict

| Section / element | Frame | Worker contract | Verdict |
| --- | --- | --- | --- |
| Head, chip, rail | yes | frame words in the design; QA navigation matches `app.js` and `NAV` | present (design) |
| Counters | yes | released/held/waiting batch counts and rejects derive from the run/batch/QA reads; `6 seal leak · 16 underfill` is the frame's fixture snapshot | present (contract) |
| Batch table and foot | yes | batch rows carry run, machine, shift, good bags, sample reference, result, expiry, decision and release stamp; totals sum from the rows | present (contract) |
| Hold card | yes | `POST …/runs/:runNo/hold` requires `reason` from the canonical QA vocabulary and holds/quarantines the batch; the five labels are the frame's QA reason presets | present (contract) |
| `Release controls` | yes | release/hold counts and shelf life come from the QA decisions and product shelf life; next batch due is derived from the run plan | present (contract) |
| Footer actions | yes | `Record a QC spec` → `92 Record a QC spec`; `Correct a QC spec` → `93 Correct a QC spec`; both endpoints exist under `Production.Releases.Manage` | present (contract) |

- **Missing:** none at the W6-05 design-and-contract scope; the interactive QA
  queue screen is the UI slice.
- **Invented:** none. No extra action or column is drawn; the fixture numbers
  match the Ashaiman Tuesday contract.
- **Rework:** the frame was re-audited and its render inspected for this parity
  closure; no frame text changed.
