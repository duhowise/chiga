# Chiga design pipeline

The design file `designs/nsuosika.figcraft` is generated, never hand-edited.
`designs/build.py` is the source; FigCraft commands are the output.

## Regenerate

```sh
python3 designs/build.py                                  # verify identities, write build.json
figcraft-cli run build.json --out designs/nsuosika.figcraft
rm -f build.json                                          # scratch output
```

`designs/build.py` loads the pinned `heights.json` from the repo root and
checks the fixture arithmetic before emitting a single command; a broken
identity fails the build.

## Gate

```sh
python3 scripts/design-gate.py            # every check
python3 scripts/design-gate.py design     # identities · audit · measure · overlap
python3 scripts/design-gate.py audit      # per-frame audit/assert only
```

The gate runs each check separately and stops at the first failure:

- **identities** — `designs/build.py` prints `N identities hold`;
- **audit** — `design.audit` + `design.assert --failOn high` for every frame,
  one frame at a time (a page-wide audit hits the measure cap and silently
  skips frames);
- **measure** — converts the file, runs `designs/measure.py` in a temp
  directory and compares the result with the pinned `heights.json`;
- **overlap** — converts the file and runs `designs/overlap.py`; fails on any
  page, sibling or escape overlap.

When a frame's content changes, re-pin heights before the gate:

```sh
figcraft-cli convert designs/nsuosika.figcraft /tmp/chiga-doc.json
python3 designs/measure.py /tmp/chiga-doc.json   # writes heights.json in cwd
python3 designs/build.py
figcraft-cli run build.json --out designs/nsuosika.figcraft
```

## Render a frame for inspection

```sh
figcraft-cli export designs/nsuosika.figcraft \
  --node "113 Shell · header · status strip" \
  --out designs/renders/113.png --format png --scale 2
```

## Pages and frame numbering

The file carries 8 pages. W0-01 lives on `00 Map`:

| Frame | Id | Size | Render |
| --- | ---: | ---: | --- |
| `00 Roles and navigation` | 2 | 1216 × 1108 | `designs/renders/00.png` |
| `09 States` | 117 | 1216 × 680 | `designs/renders/09.png` |
| `59 Shell states · install · update · offline` | 491 | 1216 × 872 | `designs/renders/59.png` |
| `111 Shell · rail · Setup collapsed` | 606 | 1448 × 1068 | `designs/renders/111.png` |
| `112 Shell · rail · pinned action` | 765 | 1448 × 1068 | `designs/renders/112.png` |
| `113 Shell · header · status strip` | 946 | 1448 × 1068 | `designs/renders/113.png` |

W0-04 builds from the four shell frames above (no new frames, no heights
change): re-exported at scale 2 and inspected 2026-12-17; ids shifted as state
cards were appended on `00 Map`. `designs/build.py` added six verification
identities for the 17-state catalogue and the four-condition strip order.
The delivered PWA shell and its verification live in
`docs/product/parity/pwa-shell.md` and the four shell parity records.

W0-02 adds the platform operations surface on `07 Platform`:

| Frame | Id | Size | Render |
| --- | ---: | ---: | --- |
| `Ops · tenant health` | 13523 | 1448 × 612 | `designs/renders/ops-tenant-health.png` |

W0-03 adds the access and roles surfaces (`09 States` keeps id 117 and size
1216 × 680 after appending the two access state cards):

| Frame | Id | Size | Render |
| --- | ---: | ---: | --- |
| `58 Access · sign in` | 212 | 1216 × 560 | `designs/renders/58.png` |
| `57 Roles · permission bundles` | 2994 | 1448 × 1304 | `designs/renders/57.png` |

W0-05 uses the approved acceptance surfaces already on pages `01 Owner`,
`02 Supervisor` and `04 Accountant`; no frame text or geometry changed, but all
four were re-exported at scale 2 and inspected 2026-12-17. `designs/build.py`
added a 35-check acceptance identity block (the same partitions as
`scripts/assert-day.py`), kept the generator at 14,614 commands, and aligned
`Ops · tenant health` (frame 13523) to migration `0005 fixture day`
(5 applied · 13 tables · 116 KB):

| Frame | Id | Size | Render |
| --- | ---: | ---: | --- |
| `01 Owner money view` | 1094 | 1448 × 1304 | `designs/renders/01.png` |
| `03 Trip settlement` | 4111 | 1448 × 952 | `designs/renders/03.png` |
| `04 Day close` | 6475 | 1448 × 1360 | `designs/renders/04.png` |
| `05 Daily dispatch` | 4002 | 1448 × 596 | `designs/renders/05.png` |

The acceptance fixture contract and its parity records are `01-owner-money-view.md`,
`03-trip-settlement.md`, `04-day-close.md`, `05-daily-dispatch.md`,
`ops-tenant-health.md` and `docs/product/ci-gates.md`.

W1-01 uses the approved setup, settings and retention frames (no frame text or
geometry changed; 14,614 generator commands). `designs/build.py` added 13
verification identities for the four setup steps/19 controls/sachet grammar,
the six retention classes/unconfigured default/statutory floor and the five
shop-settings identity fields, and aligned `Ops · tenant health` (frame 13523)
to migration `0006 · configuration` (6 applied · 19 tables · 168 KB for the
fixture-loaded Ashaiman tenant; a freshly onboarded shop measured 176 KB). All
six frames were re-exported at scale 2 and inspected 2026-12-17:

| Frame | Id | Size | Render |
| --- | ---: | ---: | --- |
| `71 Setup · shop` | 249 | 1216 × 604 | `designs/renders/71.png` |
| `72 Setup · owner` | 306 | 1216 × 604 | `designs/renders/72.png` |
| `73 Setup · sachet line` | 364 | 1216 × 712 | `designs/renders/73.png` |
| `74 Setup · money` | 429 | 1216 × 668 | `designs/renders/74.png` |
| `65 Shop settings` | 2896 | 1448 × 1304 | `designs/renders/65.png` |
| `60 Retention · record classes` | 2838 | 1448 × 1304 | `designs/renders/60.png` |

W1-01 gate: **292 identities hold**, 118 frames audited per frame with 0
findings, 118 screens measured with `heights.json` in sync, 118 frames on 8
pages with no painted overlaps, `DESIGN GATE PASS`; `designs/nsuosika.figcraft`
has 13,603 nodes, 11 bound colour variables and 10 text styles. The interactive
setup/settings/retention screens remain deferred to the configuration UI slice;
the parity records are `71-74-setup-wizard.md`, `65-shop-settings.md` and
`60-retention.md`.

W1-02 uses the approved product-line list and form frames (no frame text or
geometry changed; 14,614 generator commands). `designs/build.py` added 19
verification identities covering the eight list columns, three rows, footer
counts, four line rules, five list actions, the 6/7/6 controls and 2/2/2
actions of the three forms (25 controls/actions total), the line-code/label and
derived capacity-unit maps, the 24 × 500 = 12 L and 30 × 500 = 15 L samples and
page placement. All four frames were re-exported at scale 2 and inspected
2026-12-17:

| Frame | Id | Size | Render |
| --- | ---: | ---: | --- |
| `31 Product lines` | 1707 | 1448 × 1304 | `designs/renders/31.png` |
| `96 Record a product line` | 12963 | 1216 × 656 | `designs/renders/96.png` |
| `97 Change a product line` | 13010 | 1216 × 684 | `designs/renders/97.png` |
| `98 Record a product` | 13061 | 1216 × 656 | `designs/renders/98.png` |

W1-02 gate: **311 identities hold**, 118 frames audited per frame with 0
findings, 118 screens measured with `heights.json` in sync, 118 frames on 8
pages with no painted overlaps, `DESIGN GATE PASS`; `designs/nsuosika.figcraft`
has 13,603 nodes, 11 bound colour variables and 10 text styles. The interactive
product-line/product screens remain deferred to the configuration UI slice; the
parity records are `31-product-lines.md` and `96-98-product-forms.md`.

W1-03 uses the approved price-list, tax-rate, credit-limit and record-tax-rate
frames plus the linked `34 Set a price` form (no frame text or geometry
changed; 14,614 generator commands). `designs/build.py` added 25 verification
identities (336 total) covering the seven price-list columns/four statuses/
footer/three actions/five history columns, the nine controls and two actions of
`34`, three customer tiers, the nine tax-rate columns/footer/three actions/five
history columns, the six rate controls/nine part columns/two actions of `99`,
the sum-of-parts `15.0 + 2.5 + 2.5 = 20.0`, two tax bases and three derived
states, the six customer-now/six change/six history/2 actions of `43`, the
credit-limit arithmetic `300.00 − 144.00 = 156.00` and `300.00 − 200.00 =
100.00`, and page placement. It also aligned `Ops · tenant health` (frame
13523) to migration `0007 · pricing tax credit` (7 applied · 23 tables · 208
KB for the fixture-loaded Ashaiman tenant; fresh pricing smoke measured 216
KB). All six frames were re-exported at scale 2 and inspected 2026-12-17:

| Frame | Id | Size | Render |
| --- | ---: | ---: | --- |
| `32 Price list` | 1875 | 1448 × 1304 | `designs/renders/32.png` |
| `33 Tax rates` | 2077 | 1448 × 1304 | `designs/renders/33.png` |
| `34 Set a price` | 9085 | 1216 × 692 | `designs/renders/34.png` |
| `43 Set a credit limit` | 9240 | 1216 × 888 | `designs/renders/43.png` |
| `99 Record a tax rate` | 13108 | 1216 × 984 | `designs/renders/99.png` |
| `Ops · tenant health` | 13523 | 1448 × 612 | `designs/renders/ops-tenant-health.png` |

W1-03 gate: **336 identities hold**, 118 frames audited per frame with 0
findings, 118 screens measured with `heights.json` in sync, 118 frames on 8
pages with no painted overlaps, `DESIGN GATE PASS`; `designs/nsuosika.figcraft`
has 13,603 nodes, 11 bound colour variables and 10 text styles. The interactive
configuration screens remain deferred to the configuration UI slice; the
parity records are `32-price-list.md`, `33-tax-rates.md`,
`99-record-tax-rate.md`, `43-set-credit-limit.md` and the updated
`ops-tenant-health.md`.

W1-04 uses the approved customer, route and rider master frames plus the linked
customer, vehicle and route forms (no frame text or geometry changed; 14,614
generator commands). `designs/build.py` added 26 verification identities (362
total) covering the two customer rows/eight columns/strip arithmetic/three
actions/eight form controls/three types/three tiers, two route rows/eight
columns/five columns of sample stops/three stop rows and total `50`/four
actions/five route controls/three stop columns, two rider rows/seven columns/
footer/four actions/one-account note, the four vehicle controls/two actions and
page placements. It also aligned `Ops · tenant health` (frame 13523) to
migration `0008 · dispatch masters` (8 applied · 0 pending · 31 tables · 288 KB
for the fixture-loaded Ashaiman tenant; fresh dispatch smoke measured 296 KB).
All six W1-04 frames plus tenant health were re-exported at scale 2 and
inspected 2026-12-17:

| Frame | Id | Size | Render |
| --- | ---: | ---: | --- |
| `42 Customers` | 2295 | 1448 × 1304 | `designs/renders/42.png` |
| `48 Routes` | 2431 | 1448 × 1304 | `designs/renders/48.png` |
| `64 Riders · roster` | 2639 | 1448 × 1304 | `designs/renders/64.png` |
| `91 Record a customer` | 12609 | 1216 × 712 | `designs/renders/91.png` |
| `94 Record a vehicle` | 12844 | 1216 × 600 | `designs/renders/94.png` |
| `95 Record a route` | 12880 | 1216 × 924 | `designs/renders/95.png` |
| `Ops · tenant health` | 13523 | 1448 × 612 | `designs/renders/ops-tenant-health.png` |

W1-04 gate: **362 identities hold**, 118 frames audited per frame with 0
findings, 118 screens measured with `heights.json` in sync, 118 frames on 8
pages with no painted overlaps, `DESIGN GATE PASS`; `designs/nsuosika.figcraft`
has 13,603 nodes, 11 bound colour variables and 10 text styles. The interactive
configuration screens remain deferred to the configuration UI slice; the
parity records are `42-customers.md`, `48-routes.md`, `64-riders.md`,
`91-record-customer.md`, `94-record-vehicle.md`, `95-record-route.md` and the
updated `ops-tenant-health.md`.

W2-01 uses the approved production-run and run-form frames (no frame text or
geometry changed; 14,614 generator commands). `designs/build.py` added 22
verification identities (384 total) covering the six-state production path
(`Planned`, `Treated`, `Filled`, `Sealed`, `Packed`, `QA hold`), R-0411 and
R-0412 good bags (`495 − 6 = 489`, `505 − 16 = 489`), their cost-per-good-bag
denominators (`273,840 ÷ 489 = 560`, `283,620 ÷ 489 = 580`), film g/bag
measurements (`61.62`, `61.39`), deviations (`2.7%`, `2.3%`) against norm
`60.0` and tolerance `2%`, four issue lines and material totals (`221,100`,
`224,700`, issued `445,800`, WIP `0`), eight cost kinds, the record-run 15
controls/reject controls, issue six controls/seven columns, advance five
controls and the frame actions/page placements. It also aligned
`Ops · tenant health` (frame 13523) to migration `0009 · production runs`
(9 applied · 0 pending · 35 tables · 332 KB for the fixture-loaded Ashaiman
tenant; fresh production smoke measured 340 KB). All five W2-01 frames plus
tenant health were re-exported at scale 2 and inspected 2026-12-17:

| Frame | Id | Size | Render |
| --- | ---: | ---: | --- |
| `06 Production run` | 3284 | 1448 × 948 | `designs/renders/06.png` |
| `22 Run · awaiting QA` | 3126 | 1448 × 984 | `designs/renders/22.png` |
| `79 Record a production run` | 11676 | 1216 × 904 | `designs/renders/79.png` |
| `80 Issue material to a run` | 11781 | 1216 × 996 | `designs/renders/80.png` |
| `81 Advance a production run` | 11902 | 1216 × 708 | `designs/renders/81.png` |
| `Ops · tenant health` | 13523 | 1448 × 612 | `designs/renders/ops-tenant-health.png` |

W2-01 gate: **384 identities hold**, 118 frames audited per frame with 0
findings, 118 screens measured with `heights.json` in sync, 118 frames on 8
pages with no painted overlaps, `DESIGN GATE PASS`; `designs/nsuosika.figcraft`
has 13,603 nodes, 11 bound colour variables and 10 text styles. Typed cost
lines, reject-reason vocabulary and QA release remain deferred to W2-02/W2-03;
the parity records are `06-production-run.md`, `22-run-awaiting-qa.md`,
`79-81-production-run-forms.md` and the updated `ops-tenant-health.md`.

W2-02 uses the approved cost-line and reject-reason frames without changing
frame text or geometry (14,614 generator commands). `designs/build.py` added 11
verification identities (395 total) covering frame `82`'s seven line controls,
two actions and five cost-card fields, the exact `150 × 140 = 21,000` and
`273,840 / 21,000 / 294,840` cost-card arithmetic, frame `83`'s four columns,
four fixed-code rows, footer counts and back action, and both frames' placement
on `06 Documents`. The `06`/`22` cost cards and tenant health frame were
re-exported at scale 2 and inspected 2026-12-17. `Ops · tenant health` (frame
13523) aligns to migration `0010 · production costing` (10 applied · 0 pending
· 39 tables · 372 KB fixture-loaded Ashaiman; fresh costing smoke measured
380 KB). Rate-card configuration has no dedicated design frame in W2-02 and is
recorded as an API contract without invented screen controls:

| Frame | Id | Size | Render |
| --- | ---: | ---: | --- |
| `82 Add a run cost line` | 11970 | 1216 × 684 | `designs/renders/82.png` |
| `83 Reject reasons` | 12044 | 1216 × 684 | `designs/renders/83.png` |
| `06 Production run` | 3284 | 1448 × 948 | `designs/renders/06.png` |
| `22 Run · awaiting QA` | 3126 | 1448 × 984 | `designs/renders/22.png` |
| `Ops · tenant health` | 13523 | 1448 × 612 | `designs/renders/ops-tenant-health.png` |

W2-02 gate: **395 identities hold**, 118 frames audited per frame with 0
findings, 118 screens measured with `heights.json` in sync, 118 frames on 8
pages with no painted overlaps, `DESIGN GATE PASS`. QA release/hold and the
live stock custody screens remain deferred to W2-03/W2-06/W2-07; the parity
records are `82-add-run-cost-line.md`, `83-reject-reasons.md`, updated
`06-production-run.md`, `22-run-awaiting-qa.md` and `ops-tenant-health.md`.

W2-03 uses the approved release checklist and QC spec frames (no frame text or
geometry changed; 14,614 generator commands). `designs/build.py` added 18
verification identities (413 total) covering the six QC spec test columns, two
sample rows, gate/queued footer split (`1 gate`/`1 queued`), `24 h` culture
incubation, correction note and form fields/actions, release gate columns and
counts (`10 gates`, `3 queued`), exact five hold reasons, held verdict split
(`9 pass · 1 fail`), release and held actions and the `489 × 5.60 = 2,738.40`
release valuation. It aligned `Ops · tenant health` (frame 13523) to migration
`0011 · qa release` (11 applied · 0 pending · 43 tables · 412 KB
fixture-loaded Ashaiman; fresh QA smoke measured 428 KB). The four W2-03 frames
plus tenant health were re-exported at scale 2 and inspected 2026-12-17:

| Frame | Id | Size | Render |
| --- | ---: | ---: | --- |
| `37 Release checklist · B-0412-A` | 9863 | 1216 × 1812 | `designs/renders/37.png` |
| `49 Release checklist · held` | 10085 | 1216 × 1440 | `designs/renders/49.png` |
| `92 Record a QC spec` | 12664 | 1216 × 804 | `designs/renders/92.png` |
| `93 Correct a QC spec` | 12748 | 1216 × 1028 | `designs/renders/93.png` |
| `Ops · tenant health` | 13523 | 1448 × 612 | `designs/renders/ops-tenant-health.png` |

W2-03 gate: **413 identities hold**, 118 frames audited per frame with 0
findings, 118 screens measured with `heights.json` in sync, 118 frames on 8
pages with no painted overlaps, `DESIGN GATE PASS`. Culture readings/recall and
live stock custody remain deferred to W2-04/W2-06/W2-07; the parity records are
`37-release-checklist.md`, `49-release-checklist-held.md`,
`92-record-qc-spec.md`, `93-correct-qc-spec.md`, updated `06-production-run.md`,
`22-run-awaiting-qa.md`, `83-reject-reasons.md` and `ops-tenant-health.md`.

W2-04 uses the approved batch traceability, second-batch, recall and notice
frames without changing frame text or geometry (14,614 generator commands).
`designs/build.py` factored the five frames' lanes, custody rows, actions,
reason codes and notice rows into shared constants and added 28 verification
checks (441 total) covering: trace lanes and 489 partition, recall strip
`401 + 58 + 0 = 459`, custody strip `30 / 0 / 0`, 20 stop rows and footer
counts (`2 trips`, `2 vehicles`, `19 served`, `1 skipped`, `5,508.00`), exact
trace check labels and actions; B's `16 + 0 + 0 + 473 + 0`, custody, actions,
three reason labels and confirm text; recall table columns, four custody rows,
`2,738.40` value identity, footer quarantine/movement counts, check labels and
actions; B's recall value identity and actions; notice columns, two pending
rows, totals/check labels and back action; and tenant health at migration
`0012 · batch traceability` (12 applied · 0 pending · 47 tables · 468 KB
fixture-loaded Ashaiman; fresh batch smoke 476 KB, QA smoke 484 KB). The five
W2-04 frames plus tenant health were re-exported at scale 2 and inspected
2026-12-17:

| Frame | Id | Size | Render |
| --- | ---: | ---: | --- |
| `07 Batch traceability` | 4941 | 1448 × 1936 | `designs/renders/07.png` |
| `28 Batch · B-0412-B` | 5263 | 1448 × 944 | `designs/renders/28.png` |
| `53 Recall · RC-0001` | 10371 | 1216 × 704 | `designs/renders/53.png` |
| `54 Recall · RC-0002` | 10449 | 1216 × 704 | `designs/renders/54.png` |
| `61 Recall · notices` | 10523 | 1216 × 600 | `designs/renders/61.png` |
| `Ops · tenant health` | 13523 | 1448 × 612 | `designs/renders/ops-tenant-health.png` |

W2-04 gate: **441 identities hold**, 118 frames audited per frame with 0
findings, 118 screens measured with `heights.json` in sync, 118 frames on 8
pages with no painted overlaps, `DESIGN GATE PASS`. Recall recovery close,
credit/loss and the live stock custody screens remain deferred to W2-05 and
W2-06/W2-07; the parity records are `07-batch-traceability.md`,
`28-batch-b0412-b.md`, `53-recall-rc-0001.md`, `54-recall-rc-0002.md`,
`61-recall-notices.md` and `ops-tenant-health.md`.

W2-05 uses the approved closed-recall and credited-recall frames without
changing frame text or geometry (14,614 generator commands). `designs/build.py`
added 20 verification checks (461 total) covering: closed status
`Closed · 489 bags`, four closed custody rows (`notified`, `quarantined`),
489-bag / 2,738.40 value identity and footer counts; recovery rows
`401 returned` and `58 written off`, recovery partition 459 and closed check
labels; closed actions (`Credit the customers`, `Open the batch`, `Open the
stock position`); credited status `Credited · 489 bags`; money columns, two
document rows (`CN-RC-0001-01` 200 bags 1,120.00 tax 186.67 and
`RF-RC-0001-02` 259 bags 1,450.40 tax 241.73 refunded 1,450.40), footer totals
(`459 bags`/`2 documents`/`459`/`2,570.40`/`428.40`/`1,450.40`), bag context,
credited partition and loss at cost (`459 × 5.60 = 2,570.40`); three credited
check labels; credited actions; and both frames on `06 Documents`. It aligned
`Ops · tenant health` (frame 13523) to migration `0013 · recall credits`
(13 applied · 0 pending · 48 tables · 488 KB fixture-loaded Ashaiman; fresh
recall-credit smoke 496 KB, batch smoke 496 KB, QA smoke 504 KB). The two
W2-05 frames plus tenant health were re-exported at scale 2 and inspected
2026-12-17:

| Frame | Id | Size | Render |
| --- | ---: | ---: | --- |
| `62 Recall · RC-0001 · closed` | 10585 | 1216 × 840 | `designs/renders/62.png` |
| `77 Recall · RC-0001 · credited` | 10671 | 1216 × 856 | `designs/renders/77.png` |
| `Ops · tenant health` | 13523 | 1448 × 612 | `designs/renders/ops-tenant-health.png` |

W2-05 gate: **461 identities hold**, 118 frames audited per frame with 0
findings, 118 screens measured with `heights.json` in sync, 118 frames on 8
pages with no painted overlaps, `DESIGN GATE PASS`. The interactive recall
screens and live stock custody remain deferred to the UI slice and W2-06/W2-07;
the parity records are `62-recall-rc-0001-closed.md`,
`77-recall-rc-0001-credited.md` and the updated `ops-tenant-health.md`,
`53-recall-rc-0001.md`, `07-batch-traceability.md` and
`61-recall-notices.md`.

W2-06 uses the approved stock position, goods received, supplier bill, stock
issue, goods-received document and three record-form frames without changing
frame text or geometry (14,614 generator commands). `designs/build.py` added
31 verification checks (492 total) covering: the four stock lanes
(`GH¢1,332.00`, `GH¢0.00`, `GH¢2,911.40`, `n/a`), live flags, lane total
`4,243.40`, five rows, footer counts and stock check line; goods received
lanes (`48.0` / `32.0` / `61.5` / `18.5` kg, `2,304.00`, `4,428.00`,
`1,332.00`), four movement rows, footer, balance card, `Check · 48.0 + 32.0 −
61.5 = 18.5 kg`; supplier bill lines (`32.0 kg × 72.00 = 2,304.00`), partition
`2,232.00 + 72.00 = 2,304.00`, due `10 Jan 2027` and
`Check · issued + on hand = received`; stock issue columns/rows (`2,232.00`
and `15.00`, total `2,247.00`), `Check · issued = consumed + returned + wip`
and both actions; goods document checks (`32.0 kg × 72.00`,
`delivery value = FB-8841`, `48.0 + 32.0 − 61.5 kg issued = 18.5 kg on hand`);
the three forms' field, column and action lists; and all eight frames on their
pages. It aligned `Ops · tenant health` (frame 13523) to migration
`0014 · material ledger` (14 applied · 0 pending · 54 tables · 556 KB
fixture-loaded Ashaiman; fresh stock smoke 564 KB, configuration/pricing/
dispatch/production/costing/batch/recall-credit smokes 564 KB, QA smoke
572 KB). The eight W2-06 frames plus tenant health were re-exported at scale 2
and inspected 2026-12-17:

| Frame | Id | Size | Render |
| --- | ---: | ---: | --- |
| `18 Stock position` | 4615 | 1448 × 780 | `designs/renders/18.png` |
| `20 Goods received` | 3457 | 1448 × 884 | `designs/renders/20.png` |
| `25 Supplier bill · FB-8841` | 8799 | 1216 × 692 | `designs/renders/25.png` |
| `26 Stock issue · MI-1201-2` | 8879 | 1216 × 492 | `designs/renders/26.png` |
| `46 Goods received · GR-0001` | 9513 | 1216 × 696 | `designs/renders/46.png` |
| `84 Record goods received` | 12091 | 1216 × 916 | `designs/renders/84.png` |
| `85 Record a supplier bill` | 12203 | 1216 × 1016 | `designs/renders/85.png` |
| `86 Record a supplier` | 12341 | 1216 × 600 | `designs/renders/86.png` |
| `Ops · tenant health` | 13523 | 1448 × 612 | `designs/renders/ops-tenant-health.png` |

W2-06 gate: **492 identities hold**, 118 frames audited per frame with 0
findings, 118 screens measured with `heights.json` in sync, 118 frames on 8
pages with no painted overlaps, `DESIGN GATE PASS`. Stock count, transfer,
owner-view tie wording and ledger payables postings remain deferred to W2-07
and W4-03/W4-06; the parity records are `18-stock-position.md`,
`20-goods-received.md`, `25-supplier-bill.md`, `26-stock-issue.md`,
`46-goods-received.md`, `84-record-goods-received.md`,
`85-record-supplier-bill.md`, `86-record-supplier.md` and the updated
`ops-tenant-health.md`.

W2-07 uses the approved `18 Stock position`, `44 Stock count · SC-0002`,
`50 Stock count · SC-0002 · variance`, `75 Post a transfer` and
`76 Post a stock transfer` frames without changing frame text or geometry
(14,614 generator commands). `designs/build.py` added 19 verification checks
(511 total) covering: opening/tie/variance count values and the two count
checks (`Check · count value = stock position`, `Check · counted bags = depot
finished goods`), variance mismatch `(36.00)` and the count adjustment action;
the transfer before/after custody values (`473 → 443` depot, `0 → 30`
quarantine, total `473 → 473`), paired movement banner and transfer fields;
`75` retained as the paired money-transfer proof only (money posting is W4-01);
and tenant health at migration `0015 · stock count transfer` (15 applied · 0
pending · 57 tables · 592 KB fixture-loaded Ashaiman; fresh stock-count smoke
600 KB). The five W2-07 frames plus tenant health were re-exported at scale 2
and inspected 2026-12-17:

| Frame | Id | Size | Render |
| --- | ---: | ---: | --- |
| `18 Stock position` | 4615 | 1448 × 780 | `designs/renders/18.png` |
| `44 Stock count · SC-0002` | 9335 | 1216 × 732 | `designs/renders/44.png` |
| `50 Stock count · SC-0002 · variance` | 9425 | 1216 × 732 | `designs/renders/50.png` |
| `75 Post a transfer` | 11542 | 1216 × 680 | `designs/renders/75.png` |
| `76 Post a stock transfer` | 11607 | 1216 × 680 | `designs/renders/76.png` |
| `Ops · tenant health` | 13523 | 1448 × 612 | `designs/renders/ops-tenant-health.png` |

W2-07 gate: **511 identities hold**, 118 frames audited per frame with 0
findings, 118 screens measured with `heights.json` in sync, 118 frames on 8
pages with no painted overlaps, `DESIGN GATE PASS`. Money transfer posting
(frame `75`) remains deferred to W4-01, owner-view tie wording to W4-06, and
interactive forms/links to the UI slice; the parity records are
`44-stock-count.md`, `50-stock-count-variance.md`, `75-post-a-transfer.md`,
`76-post-a-stock-transfer.md` and the updated `18-stock-position.md`,
`ops-tenant-health.md`.

W3-01 uses the approved `12 Load-out` and `38 Load-out · approved` frames
without changing frame text or geometry (14,614 generator commands).
`designs/build.py` added 11 verification checks (522 total) covering: load-out
stop columns, planned/credit totals (300 / 20 / 240.00), unapproved and
approved top cells (GH¢156.00 cash at stop, GH¢240.00 on credit, FEFO batch),
gate phrases (`13 blocked · 12 approved`, `12 approved · 13 cash at stop`,
`8 approved · 54.00 left`), unapproved/approved gate rows (`200.00` limit,
`156.00` blocked/cash, `100.00` over limit, `144.00` approved, `56.00` and
`54.00` available), `Check 144.00 + 156.00 = 300.00 · 25 bags`, actions and
gate arithmetic; and aligned `Ops · tenant health` (frame 13523) to migration
`0016 · load out` (16 applied · 0 pending · 61 tables · 648 KB fixture-loaded
Ashaiman; fresh load-out smoke 656 KB). The two W3-01 frames plus tenant health
were re-exported at scale 2 and inspected 2026-12-17:

| Frame | Size | Render |
| --- | ---: | --- |
| `12 Load-out` | 1448 × 1124 | `designs/renders/12.png` |
| `38 Load-out · approved` | 1448 × 1140 | `designs/renders/38.png` |
| `Ops · tenant health` | 1448 × 612 | `designs/renders/ops-tenant-health.png` |

W3-01 gate: **522 identities hold**, 118 frames audited per frame with 0
findings, 118 screens measured with `heights.json` in sync, 118 frames on 8
pages with no painted overlaps, `DESIGN GATE PASS`. The owner credit-override
decision that reaches the approved state remains W3-04, daily dispatch W3-02,
offline handset capture W5, and interactive controls the UI slice; the parity
records are `12-load-out.md`, `38-load-out-approved.md` and the updated
`ops-tenant-health.md`.

W3-02 uses the approved `05 Daily dispatch` and `63 Delivery list · B-0412-A`
frames without changing frame text or geometry (14,614 generator commands).
`designs/build.py` added 12 verification checks (534 total) covering: daily
dispatch totals (2 trips / 2 vehicles, 19 of 21 stops, 475 of 520 bags, 45
returned, GH¢5,375.00 collected, −GH¢85.00 variance), table columns, both trip
rows (`GT-4521-24` 11 of 12 / 270 of 300 / 1,980.00 / 1,020.00 / 240.00 /
`settled`; `GT-8832-22` 8 of 9 / 205 of 220 / 1,900.00 / 475.00 / 0.00 /
−85.00 / `variance approved`), total row and stop/bag arithmetic; delivery
list columns, subtitle `Run R-0411 · expires 1 Mar 2027 · 459 bags to 19
customers`, first row `Maame Serwaa Provisions` and last row `Adjei Kojo
Provisions`, footer `19 customers / 2 trips / 2 vehicles / 459 / 19 documents`,
both tie-out checks and `459 + 16 = 475`, `520 − 475 = 45`, plus page
placement (`02 Supervisor`, `06 Documents`). The two W3-02 frames were
re-exported at scale 2 and inspected 2026-12-17:

| Frame | Size | Render |
| --- | ---: | --- |
| `05 Daily dispatch` | 1448 × 596 | `designs/renders/05.png` |
| `63 Delivery list · B-0412-A` | 1216 × 1744 | `designs/renders/63.png` |

W3-02 gate: **534 identities hold**, 118 frames audited per frame with 0
findings, 118 screens measured with `heights.json` in sync, 118 frames on 8
pages with no painted overlaps, `DESIGN GATE PASS`. No migration or tenant
health change was made in W3-02 (schema remains `0016 · load out`, 16 applied
· 0 pending · 61 tables, fixture-loaded Ashaiman 648 KB; fresh dispatch-day
smoke 656 KB). Settlement money columns are W3-03 and interactive controls the
UI slice; the parity records are `05-daily-dispatch.md`, `63-delivery-list.md`
and the updated `ops-tenant-health.md` (unchanged health values).

W3-03 uses the approved `03 Trip settlement` and `27 Settlement · T-1201-A`
frames without changing frame text or geometry (14,614 generator commands).
`designs/build.py` added 10 verification checks (544 total) covering: frame 03
summary (`220` loaded / `205` sold / `15` returned / `GH¢2,555.00` accounted /
`−GH¢85.00` variance), columns, nine stop rows (including Adjei Kojo `partial`
35 with `A 19 · B 16` and Santeo `skipped` 10 on `B-0412-B`), footer, panel
lines and actions (`Settlement posted 18:05`, `Variance approved 18:12 ·
owner`), identity `2,640.00 = 2,555.00 − (−85.00)`; frame 27 summary (`300` /
`270` / `30` / `GH¢3,600.00` / `GH¢0.00`), twelve stop rows, footer and panel
(`Settlement posted 17:20`, `Variance 0.00 · no approval`), identity `3,600.00
= 3,600.00 − 0.00`; settlement arithmetic (`220 × 12.00 = 2,640.00`, `300 ×
12.00 = 3,600.00`, `2,555.00 − (−85.00) = 2,640.00`) and page placement on `02
Supervisor`. It also aligned `Ops · tenant health` (frame 13523) to migration
`0017 · trip settlement` (17 applied · 0 pending · 64 tables · 692 KB
fixture-loaded Ashaiman; fresh settlement smoke 700 KB). All three frames were
re-exported at scale 2 and inspected 2026-12-17:

| Frame | Size | Render |
| --- | ---: | --- |
| `03 Trip settlement` | 1448 × 952 | `designs/renders/03.png` |
| `27 Settlement · T-1201-A` | 1448 × 1008 | `designs/renders/27.png` |
| `Ops · tenant health` | 1448 × 612 | `designs/renders/ops-tenant-health.png` |

W3-03 gate: **544 identities hold**, 118 frames audited per frame with 0
findings, 118 screens measured with `heights.json` in sync, 118 frames on 8
pages with no painted overlaps, `DESIGN GATE PASS`. Variance approval/status
(`variance approved`) is W3-04, tax posting is W4-04, and interactive controls
are the UI slice; the parity records are `03-trip-settlement.md`,
`27-settlement-t-1201-a.md` and the updated `ops-tenant-health.md`.

W3-04 uses the approved `21 Approvals` and `52 Approval decision · AD-0001`
frames and adds a new `Variance resolution` frame (`1216 × 764`) on page `06
Documents` linked from `03 Trip settlement`'s `Variance approved 18:12 · owner`
action (`Kofi Ansah`). `designs/build.py` added 10 verification checks (554
total) covering: the `21 Approvals` queue (`CR-0001` waiting / `CR-0002`
declined, asked by Kwame Mensah, 13 blocked bags, `GH¢56.00` still available,
check `Check · 1 waiting + 1 decided = 2 requests`), `52 Approval decision`
(`AD-0001`, approved by Auntie Akos, effect `cash at the stop`, identity
`GH¢156.00 − GH¢100.00 = GH¢56.00 over limit`, unchanged limit check, `Open
load-out` / `Open approvals`), the new `Variance resolution · T-1201-B` frame
(awaiting owner banner, signed variance `−GH¢85.00`, identity `2,555.00 −
(−85.00) = 2,640.00`, resolution options `Charged to the rider`, `Written off`
and `Resolved`, actor `Auntie Akos · owner`, reason `Owner accepts the loss`, both
unchanged checks, `Open settlement` / `Open approvals`, append-only/no-netting
note), variance-resolution arithmetic and page placement. It also aligned
`Ops · tenant health` (frame 13523) to migration `0018 · approvals` (18
applied · 0 pending · 65 tables · 708 KB fixture-loaded Ashaiman; fresh
approvals smoke 716 KB). `heights.json` was re-pinned after the new frame and
wording width adjustment (source `Variance resolution` height 764). The four
frames were re-exported at scale 2 and inspected 2026-12-17:

| Frame | Size | Render |
| --- | ---: | --- |
| `21 Approvals` | 1448 × 1304 | `designs/renders/21.png` |
| `52 Approval decision · AD-0001` | 1216 × 640 | `designs/renders/52.png` |
| `Variance resolution` | 1216 × 764 | `designs/renders/variance-resolution.png` |
| `Ops · tenant health` | 1448 × 612 | `designs/renders/ops-tenant-health.png` |

W3-04 gate: **554 identities hold**, 119 frames audited per frame with 0
findings, 119 screens measured with `heights.json` in sync, 119 frames on 8
pages with no painted overlaps, `DESIGN GATE PASS` (14,697 generator commands).
Tax posting is W4-04 and interactive controls are the UI slice; the parity
records are `21-approvals.md`, `52-approval-decision.md`,
`variance-resolution.md`, updated `38-load-out-approved.md` and updated
`ops-tenant-health.md`.

W3-05 uses the approved `23 Sale receipt · SR-1201-A02`,
`24 Credit invoice · INV-0891`, `45 Credit note · CN-0001` and
`35 Record a payment` frames on page `06 Documents` without changing their
frame text or geometry. `designs/build.py` added 10 verification checks (564
total) covering: the receipt `SR-1201-A02` (Golden 20 cash bags, 20 × 12.00 =
240.00, batch cost 20 × 5.60 = 112.00, gross margin 128.00), the credit invoice
`INV-0891` (Maame 12 credit bags, 12 × 12.00 = 144.00, limit 200.00 − 144.00 =
56.00), credit note `CN-0001` (2 × 12.00 = 24.00, invoice left open 144.00 −
24.00 = 120.00, payment due 120.00, other debtors 1 / 96.00), the payment frame
(144.00 invoice open, 24.00 credited, 120.00 owes, 120.00 MoMo ref `MM-4502`,
debtors after 1 customer / 96.00, oldest-bill-first), the day's sale-document
totals (19 receipts + 2 invoices = 21 documents, 475 bags, 546,000.00 receipts
+ 24,000.00 invoices = 570,000.00 revenue), batch allocation ties (455 receipt
bags + 20 credit bags = 475; `B-0412-A` 459 + `B-0412-B` 16) and document
routes/links. It also aligned `Ops · tenant health` (frame 13523) to migration
`0019 · sale documents` (19 applied · 0 pending · 71 tables · 800 KB
fixture-loaded Ashaiman; fresh sale-documents smoke 808 KB). `heights.json`
stayed in sync without re-pinning. The five frames were re-exported at scale 2
and inspected 2026-12-17:

| Frame | Size | Render |
| --- | ---: | --- |
| `23 Sale receipt · SR-1201-A02` | 1216 × 644 | `designs/renders/23.png` |
| `24 Credit invoice · INV-0891` | 1216 × 672 | `designs/renders/24.png` |
| `45 Credit note · CN-0001` | 1216 × 668 | `designs/renders/45.png` |
| `35 Record a payment` | 1216 × 864 | `designs/renders/35.png` |
| `Ops · tenant health` | 1448 × 612 | `designs/renders/ops-tenant-health.png` |

W3-05 gate: **564 identities hold**, 119 frames audited per frame with 0
findings, 119 screens measured with `heights.json` in sync, 119 frames on 8
pages with no painted overlaps, `DESIGN GATE PASS` (14,697 generator commands).
The live debtors register/ageing is W4-02, tax is W4-04, chart account codes
are W4-06, rider sync is W5 and interactive controls are the UI slice; the
parity records are `23-sale-receipt.md`, `24-credit-invoice.md`,
`45-credit-note.md`, `35-record-a-payment.md` and updated
`ops-tenant-health.md`.

W4-01 uses the approved `10 Cash book` (page `04 Accountant`),
`89 Open a money account`, `90 Post a money movement`, `75 Post a transfer`,
`55 Transfer · TR-0001`, `47 Reconcile wallet · MTN 0244000001`,
`78 Reconcile wallet · MTN 0244000001 · difference` and
`110 Reconcile wallet · MTN 0244000001 · open` frames, with the W2-07 stock
sibling `76 Post a stock transfer` re-audited and unchanged, all on page `06
Documents`. `designs/build.py` added 12 verification checks (576 total)
covering: the cash book's three accounts and totals (3,880.00 cash + 1,495.00
MoMo = 5,375.00), the accepted cash count difference (−1.00), the wallet float
target/above-target identity (1,495.00 − 200.00 = 1,295.00), the four movement
rows summing to 5,375.00, transfer frame 75 values (1,495.00 − 1,295.00 =
200.00 and unchanged 5,375.00 total), the three transfer check labels, open
account `MTN-02` / `Momo` / `0244000001` / `GHS`, manual movement Cash box
+50.00 Adjustment → 3,930.00, reconciliation 110 difference (1,483.00 −
1,495.00 = −12.00 and above target 1,295.00), the reconciliation check labels
and difference-stays-in-day-close note, locked zero and sweep `registered · not
drawn`, and frame page placement. It also aligned `Ops · tenant health` (frame
13603) to migration `0020 · cash book` (20 applied · 0 pending · 76 tables ·
876 KB fixture-loaded Ashaiman; fresh cashbook smoke 884 KB; QA/settlement
smokes 892 KB). `heights.json` stayed in sync without re-pinning. The frames
were re-exported at scale 2 and inspected 2026-12-17:

| Frame | Size | Render |
| --- | ---: | --- |
| `10 Cash book` | 1448 × 976 | `designs/renders/10.png` |
| `89 Open a money account` | 1216 × 656 | `designs/renders/89.png` |
| `90 Post a money movement` | 1216 × 656 | `designs/renders/90.png` |
| `75 Post a transfer` | 1216 × 680 | `designs/renders/75.png` |
| `55 Transfer · TR-0001` | 1216 × 656 | `designs/renders/55.png` |
| `47 Reconcile wallet · MTN 0244000001` | 1216 × 708 | `designs/renders/47.png` |
| `78 Reconcile wallet · MTN 0244000001 · difference` | 1216 × 676 | `designs/renders/78.png` |
| `110 Reconcile wallet · MTN 0244000001 · open` | 1216 × 716 | `designs/renders/110.png` |
| `76 Post a stock transfer` | 1216 × 680 | `designs/renders/76.png` |
| `Ops · tenant health` | 1448 × 612 | `designs/renders/ops-tenant-health.png` |

W4-01 gate: **576 identities hold**, 119 frames audited per frame with 0
findings, 119 screens measured with `heights.json` in sync, 119 frames on 8
pages with no painted overlaps, `DESIGN GATE PASS` (14,697 generator commands).
Payments into the cash book are W4-02, payout posting is W4-03, day-close
accepted-difference presentation is W4-05, chart account codes `1110`/`1120`
are W4-06, rider/offline sync is W5 and interactive controls are the UI slice;
the parity records are `10-cash-book.md`, `89-open-a-money-account.md`,
`90-post-a-money-movement.md`, updated `75-post-a-transfer.md`,
`55-transfer-tr-0001.md`, `47-reconcile-wallet-locked.md`,
`78-reconcile-wallet-difference.md`, `110-reconcile-wallet-open.md`, updated
`76-post-a-stock-transfer.md` and updated `ops-tenant-health.md`.

W4-02 uses the approved `02 Debtors` (page `01 Owner`), `35 Record a payment`
and `68 Customer statement · Maame Serwaa` frames. Frame `68` was corrected
during design: the original `INV-ASH-01-04` invoice and `Current 144.00` aging
contradicted the frame's own as-of date (13 Dec 2026) and due date (8 Dec
2026), five days past due; the frame now shows `INV-0891` and `Current 0.00 /
1–30 144.00`. `designs/build.py` added 7 verification checks (583 total)
covering: the debtors total (144.00 + 96.00 = 240.00), limit/available
identities (200.00 − 144.00 = 56.00; 150.00 − 96.00 = 54.00), current aging
before the due date, unapplied credit not netted (96.00 debt vs 6.00 credit),
the statement summary identity (0 + 144.00 − 0 − 0 = 144.00), the 13 Dec 1–30
aging (144.00), and the debtors/statement/payment page placements. It also
aligned `Ops · tenant health` (frame 13603) to migration `0021 · receivables`
(21 applied · 0 pending · 77 tables · 892 KB fixture-loaded Ashaiman; fresh
receivables smoke 900 KB). `heights.json` stayed in sync without re-pinning.
The frames were re-exported at scale 2 and inspected 2026-12-18:

| Frame | Size | Render |
| --- | ---: | --- |
| `02 Debtors` | 1448 × 1304 | `designs/renders/02.png` |
| `35 Record a payment` | 1216 × 864 | `designs/renders/35.png` |
| `68 Customer statement · Maame Serwaa` | 1216 × 1160 | `designs/renders/68.png` |
| `Ops · tenant health` | 1448 × 612 | `designs/renders/ops-tenant-health.png` |

W4-02 gate: **583 identities hold**, 119 frames audited per frame with 0
findings, 119 screens measured with `heights.json` in sync, 119 frames on 8
pages with no painted overlaps, `DESIGN GATE PASS` (14,697 generator commands).
Payout posting is W4-03, tax is W4-04, day-close presentation is W4-05, chart
account codes are W4-06, offline sync is W5 and interactive controls are the UI
slice; the parity records are `02-debtors.md`, updated `35-record-a-payment.md`,
`68-customer-statement.md`, updated `45-credit-note.md` and updated
`ops-tenant-health.md`.

W4-03 uses the approved `17 Payables` (page `04 Accountant`), `29 Payment
voucher · PV-0007`, `30 Post a payout`, `88 Post a payout · choose a bill`,
`87 Record a utility schedule`, `56 Utilities · December 2026`, `114 Utilities
· November 2026 · accrued`, `115 Utilities · November 2026 · bill arrived` and
`116 Utilities · November 2026 · missing` frames. The frame text stayed as
approved; `designs/build.py` added 8 verification checks (591 total) covering
the payable tie (`6,906.60` / 9 bills / `51.00` past due), payout `PV-0007`
(bill 2,304.00, payables 4,602.60, cash 1,576.00), the power bill 480.00,
November accrual 64.00, November power + accrual 510.00, difference document
`UD-2611-01` +4.00, the arrival identity 514.00, and the W4-03 frame page
placements. It also aligned `Ops · tenant health` (frame 13603) to migration
`0022 · payables utilities` (22 applied · 0 pending · 82 tables · 952 KB
fixture-loaded Ashaiman; fresh payables smoke 960 KB). `heights.json` stayed
in sync without re-pinning. The frames were re-exported at scale 2 and
inspected 2026-12-18:

| Frame | Size | Render |
| --- | ---: | --- |
| `17 Payables` | 1448 × 976 | `designs/renders/17.png` |
| `29 Payment voucher · PV-0007` | 1216 × 504 | `designs/renders/29.png` |
| `30 Post a payout` | 1216 × 624 | `designs/renders/30.png` |
| `87 Record a utility schedule` | 1216 × 656 | `designs/renders/87.png` |
| `88 Post a payout · choose a bill` | 1216 × 756 | `designs/renders/88.png` |
| `56 Utilities · December 2026` | 1448 × 976 | `designs/renders/56.png` |
| `114 Utilities · November 2026 · accrued` | 1448 × 1128 | `designs/renders/114.png` |
| `115 Utilities · November 2026 · bill arrived` | 1448 × 1328 | `designs/renders/115.png` |
| `116 Utilities · November 2026 · missing` | 1448 × 976 | `designs/renders/116.png` |
| `Ops · tenant health` | 1448 × 612 | `designs/renders/ops-tenant-health.png` |

W4-03 gate: **591 identities hold**, 119 frames audited per frame with 0
findings, 119 screens measured with `heights.json` in sync, 119 frames on 8
pages with no painted overlaps, `DESIGN GATE PASS` (14,697 generator commands).
Tax is W4-04, day-close presentation is W4-05, chart account codes are W4-06,
offline sync is W5 and interactive controls are the UI slice; the parity
records are `17-payables.md`, `29-payment-voucher.md`, `30-post-a-payout.md`,
`87-record-utility-schedule.md`, `88-post-payout-choice.md`, `56-utilities.md`,
`114-utilities-nov-accrued.md`, `115-utilities-nov-bill-arrived.md`,
`116-utilities-nov-missing.md`, updated `25-supplier-bill.md`, updated
`85-record-supplier-bill.md` and updated `ops-tenant-health.md`.

W4-04 uses the approved `39 Tax return · December 2026` (page `04
Accountant`) and `41 Tax register · December 2026` frames. `designs/build.py`
added 7 verification checks (598 total) covering: the return line/value
`5,700.00` with `0.00` taxable base and output; input/position identities
(`0.00`); three ordered regime parts adding to `20.0 %` and per-part rounding
`20,000` on `100,000`; register families `19` receipts + `2` invoices = `21`
documents and `455 + 20 = 475` bags; register values `5,460.00 + 240.00 =
5,700.00`; register bags/tax; and both frames on `04 Accountant`. It corrected
frame `41`'s cash family `Count` from the earlier `455` bags figure to the `19`
posted receipt documents and its footer document count from `457` to `21`; the
`455 + 20 = 475` bags check remains unchanged. It also aligned `Ops · tenant
health` (frame 13603) to migration `0023 · tax return` (23 applied · 0 pending
· 83 tables · 976 KB fixture-loaded Ashaiman; fresh tax smoke 984 KB).
`heights.json` stayed in sync without re-pinning. The two frames plus tenant
health were re-exported at scale 2 and inspected 2026-12-18:

| Frame | Id | Size | Render |
| --- | ---: | ---: | --- |
| `39 Tax return · December 2026` | 7965 | 1448 × 1028 | `designs/renders/39.png` |
| `41 Tax register · December 2026` | 8143 | 1448 × 976 | `designs/renders/41.png` |
| `Ops · tenant health` | 13603 | 1448 × 612 | `designs/renders/ops-tenant-health.png` |

W4-04 gate: **598 identities hold**, 119 frames audited per frame with 0
findings, 119 screens measured with `heights.json` in sync, 119 frames on 8
pages with no painted overlaps, `DESIGN GATE PASS` (14,697 generator commands).
Day-close presentation is W4-05, chart account codes and report documents are
W4-06, offline sync is W5 and interactive controls are the UI slice; the parity
records are `39-tax-return.md`, `41-tax-register.md` and updated
`ops-tenant-health.md` and `33-tax-rates.md`.

W4-05 uses the approved `04 Day close` (page `04 Accountant`), its variants
`36 Day close · blocked` and `40 Day close · closed`, `51 Period close ·
December 2026` and `67 Audit trail`. `designs/build.py` added 7 verification
checks (605 total) covering: the day-close bags identity `1000 = 1000`
difference `0`; the money identity `624000 = 624000` (cash/MoMo/credit/unsold)
and `615500` accounted − variance; the accepted difference `387900 − 388000 =
−100`; trips `2`/`2` and cash boxes `1`/`1`; period close days `31 − 1 = 30`
of `31`, trips `1`/`2`, wallets `1`/`3`, return `0`/`1`, trial difference `0`,
debtors `1` tie; audit proof documents `19 + 2 = 21` with `2` runs and `2`
trips; and all five frames bound to `04 Accountant`. It also corrected frame
`67`'s `Documents read` receipt count from the earlier `4` to the `19` posted
receipts (`Runs 2 · trips 2 · receipts 19 · invoices 2`) and aligned `Ops ·
tenant health` (frame 13603) to migration `0024 · close audit` (24 applied · 0
pending · 90 tables · 1060 KB fixture-loaded Ashaiman; fresh close smoke 1336
KB). `heights.json` stayed in sync without re-pinning. The five frames plus
tenant health were re-exported at scale 2 and inspected 2026-12-18:

| Frame | Id | Size | Render |
| --- | ---: | ---: | --- |
| `04 Day close` | 6475 | 1448 × 1360 | `designs/renders/04.png` |
| `36 Day close · blocked` | 6697 | 1448 × 1060 | `designs/renders/36.png` |
| `40 Day close · closed` | 6877 | 1448 × 1360 | `designs/renders/40.png` |
| `51 Period close · December 2026` | 7097 | 1448 × 976 | `designs/renders/51.png` |
| `67 Audit trail` | 7552 | 1448 × 976 | `designs/renders/67.png` |
| `Ops · tenant health` | 13603 | 1448 × 612 | `designs/renders/ops-tenant-health.png` |

W4-05 gate: **605 identities hold**, 119 frames audited per frame with 0
findings, 119 screens measured with `heights.json` in sync, 119 frames on 8
pages with no painted overlaps, `DESIGN GATE PASS` (14,697 generator commands).
Chart account codes and report documents are W4-06, offline sync is W5 and
interactive controls are the UI slice; the parity records are
`04-day-close.md`, `36-day-close-blocked.md`, `40-day-close-closed.md`,
`51-period-close.md`, `67-audit-trail.md` and updated `ops-tenant-health.md`.

W4-06 uses `01 Owner money view` (page `01 Owner`), `13 Reports` (page `01
Owner`), `14 General ledger`, `15 Trial balance`, `16 Statements` (page `04
Accountant`) and the report documents `69 Day-close pack · 1 December 2026`,
`70 Trial balance · December 2026` (page `06 Documents`). `designs/build.py`
added 8 verification checks (613 total) covering: trial balance debits =
credits `1,260,660` and difference `0`; balance sheet assets = liabilities +
equity `985,840`; P&L net = equity `295,180`; cash flow closing = cash + MoMo
`537,500`; ledger control ties to `240.00`; three catalogue documents and all
six W4-06 frames on their pages; and owner/report frame placement. It updated
frame `01`'s position detail/basis copy to the live derived wording (stock `473
bags at 5.80`, cash detail without `confirmed`, basis captions) and rebuilt
frame `70` from the live December trial balance: it replaced the illustrative
ten accounts totalling `1,281,020.00` with the canonical nine accounts
totalling `12,606.60` on both sides (`2100` 6,906.60, `4000` 5,700.00, `5000`
2,663.20, `5100` 85.00), updated its check lane to `Double entry · both sides`
/ `Difference` / `Mapping v3 · unproven`, and aligned the masthead `As of 31
Dec 2026`. `heights.json` was re-pinned for the changed frame heights. The
seven frames were re-exported at scale 2 and inspected 2026-12-18:

| Frame | Id | Size | Render |
| --- | ---: | ---: | --- |
| `01 Owner money view` | 1094 | 1448 × 1304 | `designs/renders/01.png` |
| `13 Reports` | 1569 | 1448 × 1336 | `designs/renders/13.png` |
| `14 General ledger` | 7210 | 1448 × 976 | `designs/renders/14.png` |
| `15 Trial balance` | 7346 | 1448 × 1284 | `designs/renders/15.png` |
| `16 Statements` | 7683 | 1448 × 976 | `designs/renders/16.png` |
| `69 Day-close pack · 1 December 2026` | 11306 | 1216 × 1652 | `designs/renders/69.png` |
| `70 Trial balance · December 2026` | 11504 | 1216 × 1284 | `designs/renders/70.png` |

W4-06 gate: **613 identities hold**, 119 frames audited per frame with 0
findings, 119 screens measured with `heights.json` in sync, 119 frames on 8
pages with no painted overlaps, `DESIGN GATE PASS` (14,692 generator commands;
the count fell because frame 70 dropped one account row). No migration was
added, so `Ops · tenant health` stays at migration 0024 · 90 tables · 1060 KB.
Offline sync is W5 and interactive controls are the UI slice; the parity
records are `01-owner-money-view.md`, `13-reports.md`, `14-general-ledger.md`,
`15-trial-balance.md`, `16-statements.md`, `69-day-close-pack.md` and
`70-trial-balance-document.md`.

W5-01 uses the existing rider frames `08 Rider · settlement offline`,
`100 Rider · PIN unlock`, `101 Rider · PIN setup` and `102 Rider · credit
pending` on page `05 Rider`. `designs/build.py` added 6 verification checks
(619 total) covering: recorded stop 6 `10 × 12 = 120` and stop 7 planned
`30 × 12 = 360` (`GH¢120.00` / `GH¢360.00`); offline credit `12 × 12 = 144`,
remaining `200 − 144 = 56` and over-limit `144 − 56 = 88`; pending credit stays
open and unserved (`144 > 56` and `200 − 144 − 56 = 0`); the three fixed skip
reasons (`Shop closed`, `Owner absent`, `Refused delivery`); the six-digit PIN
with five wrong tries (`4` left after one miss); and all four rider frames on
`05 Rider`. It also aligned `Ops · tenant health` (frame 13603) to migration
`0025 · rider handset` (25 applied · 0 pending · 91 tables · 1080 KB fresh
rider smoke). `heights.json` stayed in sync without re-pinning. The four rider
frames plus tenant health were re-exported at scale 2 and inspected
2026-12-18:

| Frame | Size | Render |
| --- | ---: | --- |
| `08 Rider · settlement offline` | 400 × 1832 | `designs/renders/08-rider-settlement-offline.png` |
| `100 Rider · PIN unlock` | 400 × 588 | `designs/renders/100-rider-pin-unlock.png` |
| `101 Rider · PIN setup` | 400 × 676 | `designs/renders/101-rider-pin-setup.png` |
| `102 Rider · credit pending` | 400 × 540 | `designs/renders/102-rider-credit-pending.png` |
| `Ops · tenant health` | 1448 × 612 | `designs/renders/ops-tenant-health.png` |

W5-01 gate: **619 identities hold**, 119 frames audited per frame with 0
findings, 119 screens measured with `heights.json` in sync, 119 frames on 8
pages with no painted overlaps, `DESIGN GATE PASS` (14,692 generator commands).
Rider sync pause, conflicts and device wipe are W5-02; the parity records are
`08-rider-settlement-offline.md`, `100-101-rider-pin.md`,
`102-rider-credit-pending.md` and updated `ops-tenant-health.md`.

W5-02 uses the rider frames `103 Rider · sync paused`, `104 Rider · device
revoked`, `105 Rider · stop conflict` on page `05 Rider` and the supervisor
frame `66 Devices · rider handsets` on page `02 Supervisor`.
`designs/build.py` added 4 verification checks (623 total) covering: the three
queued events a paused sync keeps and the two supported client versions
(`1.3.0`, `1.4.0`); the conflict winner `10 bags × 12.00 = GH¢120.00` at stop
6; the device list `2` devices / `2` active; and the four frames on `05 Rider`
/ `02 Supervisor`. It also binds frame 66's rows, footer, action and note to
the `DEVICE_ROWS` / `DEVICE_FOOT` / `DEVICE_ACTION` / `DEVICE_NOTE` fixtures
and aligns `Ops · tenant health` (frame 13598) to migration `0026 · rider
sync` (26 applied · 0 pending · 93 tables · 1112 KB fresh rider smoke).
`heights.json` stayed in sync without re-pinning. The four frames plus tenant
health were re-exported at scale 2 and inspected 2026-12-18:

| Frame | Id | Size | Render |
| --- | ---: | ---: | --- |
| `66 Devices · rider handsets` | 4749 | 1448 × 596 | `designs/renders/66-devices.png` |
| `103 Rider · sync paused` | 8495 | 400 × 584 | `designs/renders/103-rider-sync-paused.png` |
| `104 Rider · device revoked` | 8516 | 400 × 484 | `designs/renders/104-rider-device-revoked.png` |
| `105 Rider · stop conflict` | 8543 | 400 × 512 | `designs/renders/105-rider-stop-conflict.png` |
| `Ops · tenant health` | 13598 | 1448 × 612 | `designs/renders/ops-tenant-health.png` |

W5-02 gate: **623 identities hold**, 119 frames audited per frame with 0
findings, 119 screens measured with `heights.json` in sync, 119 frames on 8
pages with no painted overlaps, `DESIGN GATE PASS` (14,692 generator commands).
The parity records are `103-105-rider-sync-states.md`, `66-devices.md` and
updated `ops-tenant-health.md`.

W6-01 adds the public frame `Public batch passport` (frame 249) on `00 Map` —
the first rail-less public screen since `58 Access · sign in`. The frame
draws a released batch (`B-0412-B`) and a recalled batch (`B-0412-A`,
`RC-0001`, `Coliform after release`, `Do not sell · return to the shop`) over
the batch/product/best-before/status rows, the public route line
`/passport/adom-nsuo/B-0412-A` and the note `No customer · rider · price ·
ledger field · status updates on QA release and recall`. `designs/build.py`
added 3 verification checks (626 total) for the two states, the recall reason
and action, and the page placement; it also lets a rail-less map screen be
opened from any role's screen and wires the `B-0412-A` chip on `07 Batch
traceability` to the passport so the frame is reachable. `heights.json` gained
the pinned height (`720`). The frame was exported at scale 2 and inspected
2026-12-18:

| Frame | Id | Size | Render |
| --- | ---: | ---: | --- |
| `Public batch passport` | 249 | 1216 × 720 | `designs/renders/public-batch-passport.png` |

W6-01 gate: **626 identities hold**, 120 frames audited per frame with 0
findings, 120 screens measured with `heights.json` in sync, 120 frames on 8
pages with no painted overlaps, `DESIGN GATE PASS` (14,759 generator commands).
The parity record is `public-batch-passport.md`.

W6-02 adds four frames on `07 Platform`: the ops inbox (`Ops · alerts` and its
empty variant) and the external watchdog (`Ops · health` and its degraded
variant), plus two rail items (`Alerts`, `Health`) on the platform rail. The
alerts frame draws the sweep's own words — `Kind`, `Subject`, `Basis`, `State`
rows for a due bill, a recall follow-up, a revocation expiry, a health check and
an SSL expiry; the `Sweep` card (`Schedule`, `Last sweep`, `Next sweep`,
`Notifications`); and the note `Queue · EVENTS · no ledger writes from cron`.
The health frame draws `Check`, `Target`, `Observed`, `State` rows for `Worker`,
`Cron`, `Health check` and `SSL certificate`, the `Watchdog` card and the note
`External watchdog · health and SSL checks · no ledger writes`; the degraded
variant uses `Stale`, `Failing` and `Expiring` state words. `designs/build.py`
added the `OPS_*` fixtures bound to those frames, a `No alerts` state and a
`Degraded` state on `09 States` (now fourteen states in 4 / 4 / 4 / 2 rows,
height 680 → 860) and two new platform rail rows on `106 Tenants` (height
352 → 404); `heights.json` was re-pinned for `09 States`, `106 Tenants` and the
four ops frames (124 screens). It also aligned `Ops · tenant health` (frame
13683) to migration `0027 · ops alerts` (27 applied · 0 pending · 94 tables ·
1132 KB fresh ops smoke). Seven verification checks were added (633 total)
covering the five alert rows and their state counts, the four health rows, the
schedule/next-sweep pair, the empty and degraded variants, and the tenant health
identity. The frames were exported at scale 2 and inspected 2026-12-18:

| Frame | Id | Size | Render |
| --- | ---: | ---: | --- |
| `Ops · alerts` | 13768 | 1448 × 680 | `designs/renders/ops-alerts.png` |
| `Ops · alerts · empty` | 13855 | 1448 × 456 | `designs/renders/ops-alerts-empty.png` |
| `Ops · health` | 13912 | 1448 × 636 | `designs/renders/ops-health.png` |
| `Ops · health · degraded` | 13993 | 1448 × 636 | `designs/renders/ops-health-degraded.png` |
| `Ops · tenant health` | 13683 | 1448 × 612 | `designs/renders/ops-tenant-health.png` |
| `09 States` | 117 | 1216 × 860 | `designs/renders/09.png` |
| `106 Tenants` | 13623 | 1448 × 404 | `designs/renders/106.png` |

W6-02 gate: **633 identities hold**, 124 frames audited per frame with 0
findings, 124 screens measured with `heights.json` in sync, 124 frames on 8
pages with no painted overlaps, `DESIGN GATE PASS` (15,110 generator commands).
The parity records are `ops-alerts.md`, `ops-health.md`, updated `09-states.md`
and updated `ops-tenant-health.md`.

W6-03 adds the factory-floor telemetry frame `Ops · telemetry` (frame 14086,
1448 × 764) on `07 Platform` with a fifth platform rail item `Telemetry`. The
frame draws the append-only machine streams — `Tenant`, `Machine`, `Channel`,
`Sequence`, `Reading`, `State` rows for `Sealing count`, `Film`, `Water pulse`
and `ECG pulse`, an accepted duplicate-row stream attempt marked `Duplicate`,
and the foot `5 events` · `4 accepted` · `1 duplicate` — plus the `Derivation`
card for `R-0411 · B-0412-A` (`Sealing bags 495`, `Film 30.5 kg`, `Film ·
g/bag 61.62`, `Norm · g/bag 60.00`, `Deviation +2.70%`, `Norm state
Flagged`) and the note `Append-only events · duplicate stream rejected`. The
frame's water and ECG rows sit on `M-01` so one run's derivation includes its
pulses; `designs/build.py` adds six verification checks (639 total) for the
four channels, the accepted/duplicate count, the foot words, the g/bag and
deviation arithmetic and the page placement. `106 Tenants` grew from 404 to
444 for the fifth platform rail item, and `Ops · tenant health` (frame 13685)
was aligned to migration `0028 · production telemetry` (28 applied · 0
pending · 96 tables · 1156 KB fresh telemetry smoke). `heights.json` was
re-pinned (125 screens). The frame and tenant health were exported at scale 2
and inspected 2026-12-18:

| Frame | Id | Size | Render |
| --- | ---: | ---: | --- |
| `Ops · telemetry` | 14086 | 1448 × 764 | `designs/renders/ops-telemetry.png` |
| `Ops · tenant health` | 13685 | 1448 × 612 | `designs/renders/ops-tenant-health.png` |
| `106 Tenants` | 13623 | 1448 × 444 | `designs/renders/106.png` |

W6-03 gate: **639 identities hold**, 125 frames audited per frame with 0
findings, 125 screens measured with `heights.json` in sync, 125 frames on 8
pages with no painted overlaps, `DESIGN GATE PASS` (15,248 generator commands).
The parity record is `ops-telemetry.md`, with updated `ops-tenant-health.md`.

W6-04 adds the backup-administration frame `Ops · backup` (frame 14215,
1448 × 632) on `07 Platform` with a sixth platform rail item `Backup`. The
frame draws one row per tenant — `Tenant`, `Backup`, `Restore`, `Audit export`,
`Retention`, `State`: `tenant:ashaiman` (`Verified`, `15 Dec 06:00 · format 2`,
`15 Dec 06:12 · Verified`, `AUD-0001 · 1,204 rows`, `6 of 6 set`) and
`tenant:tema` (`Blocked`, `Blank · purge withheld`) — with foot `2 tenants` ·
`2 backups` · `1 verified` · `1 audit export` · `1 set` · `1 blocked`, the
`Restore check` card (`Tenant`, `Snapshot format 2 · 96 tables`, `Bags identity
Check · 475 + 45 + 22 + 0 + 458 = 1,000 bags`, `Money identity Check ·
6,155.00 − (−85.00) = 6,240.00 value loaded`, `Audit export AUD-0001 · 1,204
rows`, `Retention 6 of 6 set`, `Purge Allowed`) and the note `Restore preserves
both identities · blank retention withholds purge`. `designs/build.py` grows
to **645 identities** (six new backup checks) and 126 frames. The sixth rail
item changed the platform frames' heights and shifted the platform frame ids
(the map/roles frames earlier on the page gained rail rows):

| Frame | Id | Size | Render |
| --- | ---: | ---: | --- |
| `106 Tenants` | 13623 | 1448 × 484 | `designs/renders/106.png` |
| `Ops · tenant health` | 13687 | 1448 × 612 | `designs/renders/ops-tenant-health.png` |
| `Ops · alerts` | 13776 | 1448 × 680 | `designs/renders/ops-alerts.png` |
| `Ops · alerts · empty` | 13867 | 1448 × 484 | `designs/renders/ops-alerts-empty.png` |
| `Ops · health` | 13928 | 1448 × 636 | `designs/renders/ops-health.png` |
| `Ops · health · degraded` | 14013 | 1448 × 636 | `designs/renders/ops-health-degraded.png` |
| `Ops · telemetry` | 14098 | 1448 × 764 | `designs/renders/ops-telemetry.png` |
| `Ops · backup` | 14215 | 1448 × 632 | `designs/renders/ops-backup.png` |
| `60 Retention · record classes` | 2838 | 1448 × 1304 | `designs/renders/60.png` |

The W6-04 width pass also narrowed the six telemetry and six backup table
columns so both tables sit inside the 1144 px table frame without clipping;
the backup, telemetry, alerts-empty, health, health-degraded, tenant-health,
tenants and retention frames were re-exported at scale 2 and inspected
2026-12-18. `heights.json` was re-pinned (126 screens).

W6-04 gate: **645 identities hold**, 126 frames audited per frame with 0
findings, 126 screens measured with `heights.json` in sync, 126 frames on 8
pages with no painted overlaps, `DESIGN GATE PASS` (15,368 generator commands,
14,307 nodes). The new parity record is `ops-backup.md`; `60-retention.md`,
`ops-telemetry.md`, `ops-tenant-health.md`, `ops-alerts.md` and `ops-health.md`
were updated with the current frame ids and rail.

W6-05 closes the frame parity and accessibility gate across all **126 frames**.
`designs/build.py` adds one WCAG AA token-contrast identity over the bound
`TOK` pairs (`foreground` on `background`, `muted-foreground` on `background`
and `muted`, `primary-foreground` on `primary`, `warning`/`success`/
`destructive` on `background`, each >= 4.5:1) — **646 identities** hold,
15,368 generator commands and 14,307 nodes; no frame geometry, text or height
changed, so `heights.json` stays in sync. The four frames that had no render
were exported at scale 2 and inspected 2026-12-18:

| Frame | Id | Size | Render |
| --- | ---: | ---: | --- |
| `19 Rider variance` | 7919 | 1448 × 976 | `designs/renders/19.png` (2896 × 1952) |
| `107 Tenant · Ashaiman Pure Water` | 13407 | 1216 × 808 | `designs/renders/107.png` (2432 × 1616) |
| `108 Tenant · Ashaiman Pure Water · suspended` | 13490 | 1216 × 808 | `designs/renders/108.png` (2432 × 1616) |
| `109 Edit tenant` | 13573 | 1216 × 568 | `designs/renders/109.png` (2432 × 1136) |

`scripts/parity-audit.py` is the new parity gate: it reads the shipped
`.figcraft` through `figcraft-cli info --json`, requires every one of the 126
frames to appear in a parity record's `**Frames:**` line with its current id
and an existing render, requires a `## Verdict` table with every row starting
`present` or `divergence` (never `missing` or `invented`), and requires
explicit Missing and Invented notes. The parity set is now **111 records**,
**1,095 verdict rows**, **132 render references**, **0 missing rows** and
**0 invented rows**. New records close `19 Rider variance`, `11 QA release
queue` and the four tenant frames (`106`–`109` in `106-109-tenants.md`);
`56-utilities.md` was corrected to the frame's name `56 Utilities · bills`;
every record was refreshed in place with a machine-checked `**Frames:**` line,
current ids in first-line evidence, and the 21 deferred or missing verdict rows
were re-read against the now-built slices so no row claims `missing` or
`invented`.

W6-05 also closes the PWA accessibility pass (`tests/e2e/specs/a11y.spec.mjs`,
7 Playwright tests, `axe-core` 4.14.1): axe WCAG 2.1 A/AA + best practice
reports 0 violations on the six shell roles, owner Setup expanded, the
installable/offline/update-required strips and nine rider states; keyboard
tests prove focus, `:focus-visible` 2px outlines, `aria-current` on pinned and
rail items, sheet focus/Escape/focus return; the reduced-motion test proves
`animation: none`, `transition-duration: 0s` and `scroll-behavior: auto`; the
token-contrast test proves all shell pairs >= 4.5:1. Shell fixes moved CSS
tokens to the design values, added `h1` headings, pinned `aria-current`, input
focus outlines, screen/tab/overlay focus restoration, Escape dismissal and the
six-item platform rail.

W6-05 gate: **646 identities hold**, 126 frames audited per frame with 0
findings, 126 screens measured with `heights.json` in sync, 126 frames on 8
pages with no painted overlaps, `DESIGN GATE PASS` (15,368 generator commands,
14,307 nodes); parity audit `PARITY AUDIT PASS — 126 frames · 111 records ·
1,095 verdict rows · 132 renders · 0 missing rows · 0 invented rows`; a11y
suite 7 passed; full Ashaiman Tuesday acceptance 35 checked.


W6-10 adds the platform sign-in frame `Platform · sign in` (id 14355,
1216 × 496, `00 Map`, render `platform-sign-in.png`) and extends `Ops ·
backup` (id 14215, 1448 × 1020) with the stats row, nine-column tenant
table (`Snapshot`, `Purge`, `Action`), `Backup`/`Restore` row controls,
`Restore check` card and `Import backup` panel (`Tenant`, `Package file`,
`Import the package`). Both frames were audited/asserted, measured,
overlap-checked, exported at scale 2 and inspected 2026-12-19. The generator
now tracks page ids/y and selects the existing `00 Map` page when a map frame
follows the role pages; earlier frame ids are unchanged. Parity records
`ops-backup.md` and `platform-sign-in.md` cover the 127th frame.

W6-10 gate: **651 identities hold**, 127 frames audited per frame with 0
findings, 127 screens measured with `heights.json` in sync, 127 frames on 8
pages with no painted overlaps, `DESIGN GATE PASS` (15,447 generator commands,
14,384 nodes); parity audit `PARITY AUDIT PASS — 127 frames · 113 records ·
1,127 verdict rows · 188 renders · 0 missing rows · 0 invented rows`.

W6-10 also corrects the W6-04/W6-05 current counts: `106 Tenants` and `Ops ·
alerts · empty` heights are re-pinned 484 → 488, the design file has 14,384
nodes, 10 styles and 11 variables, and the current gate result is the W6-10
one above.

R-43 adds the owner `Opening balances` Setup screen: the new frame `Opening
balances · go-live` (id 3237, 1448 × 1972, `01 Owner`, render
`opening-balances.png`, 2896 × 3944 at scale 2) draws the go-live migration
stats row, the eight-column opening-documents table with its footer, the four
dated posting cards (`Opening customer debt`, `Opening supplier balance`,
`Opening cash · MoMo · bank`, `Opening finished goods`) and the `Go-live lock`
card. The owner Setup group gains its tenth item, so every owner frame's rail
is one row taller: heights were re-measured and re-pinned, the shell frames
`111` and `112` follow the new count (`Setup · 10`), all 128 frames were
re-audited, the affected renders were re-exported and every parity record was
re-synced to the shifted frame ids and sizes. Parity record
`opening-balances-go-live.md` covers the 128th frame.

R-43 gate: **651 identities hold**, 128 frames audited per frame with 0
findings, 128 screens measured with `heights.json` in sync, 128 frames on 8
pages with no painted overlaps, `DESIGN GATE PASS` (15,834 generator commands,
14,728 nodes, 10 styles, 11 variables); parity audit `PARITY AUDIT PASS — 128
frames · 114 records · 1,151 verdict rows · 189 renders · 0 missing rows · 0
invented rows`; copy audit holds (0 findings).

R-44 adds the owner `Payroll` screen: the new frame `Payroll · staff and runs`
(id 14800, 1448 × 1816, `01 Owner`, render `payroll-staff-runs.png`,
2896 × 3632 at scale 2) draws the three stats (`Staff on payroll`,
`Advances outstanding`, `Net paid`), the staff table with its footer, the
advances table, the ten-column payroll-runs table, and the three posting cards
(`Record employee`, `Record advance`, `Post payroll run` with the `Lines`
editor). The owner rail gains a last group `Staff` holding `Payroll`, so every
owner frame's rail is a group taller: heights were re-measured and re-pinned
(13 owner frames 1344 → 1416, `00 Roles and navigation` 1132 → 1196, the three
shell frames `1068` → `1136` so the 1103 px rail content clears the frame), all
129 frames were re-audited, 17 renders were re-exported and every parity record
was re-synced to the shifted frame ids (127 frames moved because the extra rail
nodes sit inside earlier frames) and the new sizes. Parity record
`payroll-staff-runs.md` covers the 129th frame.

R-44 gate: **651 identities hold**, 129 frames audited per frame with 0
findings, 129 screens measured with `heights.json` in sync, 129 frames on 8
pages with no painted overlaps, `DESIGN GATE PASS` (16,254 generator commands,
15,104 nodes, 10 styles, 11 variables); parity audit `PARITY AUDIT PASS — 129
frames · 115 records · 1,175 verdict rows · 190 renders · 0 missing rows · 0
invented rows`; copy audit holds (1,258 state words · 133 refusal literals ·
0 findings).

R-45 adds the supervisor `Consignments` screen: the new frame `Consignments ·
distributor stock` (id 5328, 1448 × 1820, `02 Supervisor`, render
`consignments-distributor-stock.png`, 2896 × 3640 at scale 2) draws the three
stats (`Consignments`, `Bags out`, `Value outstanding`), the ten-column
consignments table with its footer, the aging table, the movements table, the
three posting cards (`Send consignment`, `Settle consignment`, `Return from
consignment`) and the receivable note. The supervisor `Operations` group gains
its ninth item (`Consignments`) and the frame is inserted after `66 Devices ·
rider handsets` so `02 Supervisor` still reads in rail order: the two smallest
supervisor frames grew 596 → 604 (`05 Daily dispatch`, `66 Devices · rider
handsets`) and were re-exported at 2896 × 1208; all 130 frames were re-audited,
the parity records re-synced to the shifted frame ids. The screen was first
drawn on the owner `Books` rail and moved to the supervisor rail because the
consignment write routes require `Dispatch.LoadOut.Write`, which the owner role
does not hold. Parity record `consignments-distributor-stock.md` covers the
130th frame.

R-45 gate: **651 identities hold**, 130 frames audited per frame with 0
findings, 130 screens measured with `heights.json` in sync, 130 frames on 8
pages with no painted overlaps, `DESIGN GATE PASS` (16,557 generator commands,
15,385 nodes, 10 styles, 11 variables); parity audit `PARITY AUDIT PASS — 130
frames · 116 records · 1,198 verdict rows · 191 renders · 0 missing rows · 0
invented rows`; copy audit holds (1,258 state words · 133 refusal literals ·
0 findings).

R-46 adds the accountant `Returnables` screen: the new frame `Returnables ·
customer deposits` (id 6313, 1448 × 1524, `04 Accountant`, render
`returnables-customer-deposits.png`, 2896 × 3048 at scale 2) draws the three
stats (`Containers with customers`, `Deposit held`, `Entries`), the custody
table, the eleven-column ledger table with its footer, the two posting cards
(`Collect deposit`, `Return containers`) and the ledger / sachet notes. The
accountant `Money` group gains `Returnables` after `Cash book` and the frame is
inserted after `screen_cashbook` so `04 Accountant` still reads in rail order:
the ten rail-driven accountant frames grew 976 → 984 and were re-exported at
2896 × 1968; all 131 frames were re-audited and the 115 parity records citing
frame ids were re-synced to the shifted ids. The screen sits on the accountant
rail because the returnables write routes require `Cash.CashBook.Write`, which
the accountant holds and the owner does not. Frame 31 `Product lines` had the
stale line `No crate or deposit lane exists yet` replaced with `Returnable
lines carry a container deposit; the sachet line has none`; frame 18 `Stock
position` already states the sachet-only truth (`the sachet line has none`) and
is unchanged. Parity record `returnables-customer-deposits.md` covers the 131st
frame.

R-46 gate: **651 identities hold**, 131 frames audited per frame with 0
findings, 131 screens measured with `heights.json` in sync, 131 frames on 8
pages with no painted overlaps, `DESIGN GATE PASS` (16,870 generator commands,
15,663 nodes, 10 styles, 11 variables); parity audit `PARITY AUDIT PASS — 131
frames · 117 records · 1,215 verdict rows · 192 renders · 0 missing rows · 0
invented rows`; copy audit holds (1,258 state words · 133 refusal literals ·
0 findings).

R-47 adds the owner `Statement imports` screen: the new frame `Statement
imports · bank and MoMo` (id 1703, 1448 × 1456, `01 Owner`, render
`statement-imports-bank-momo.png`, 2896 × 2912 at scale 2) draws the three
stats (`Batches`, `Lines`, `Accepted`), the nine-column batches table with its
footer, the eleven-column lines table (`State`, `Movement`, `Reason`, `Action`),
the ledger note and the `Import statement` card with its six-column line
editor. The owner `Money` group gains `Statement imports` after `Cash book` and
the frame is inserted after `02 Debtors` so `01 Owner` still reads in rail
order: seventeen rail-driven owner frames grew 1416 → 1456, `00 Roles and
navigation` 1196 → 1224 and `111`/`112`/`113` 1136 → 1180 (at 1148 the `Rail`
frame 232 × 1140 held children reaching 192 × 1115 and failed the audit); all
18 renders were re-exported and all 132 frames re-audited, and the 116 parity
records citing frame ids were re-synced. `00-map.md` now quotes the map frame's
rail words for the owner (`Staff` `Payroll`, `Opening balances`), supervisor
(`Consignments`) and accountant (`Returnables`) columns. Parity record
`statement-imports-bank-momo.md` covers the 132nd frame.

R-47 gate: **651 identities hold**, 132 frames audited per frame with 0
findings, 132 screens measured with `heights.json` in sync, 132 frames on 8
pages with no painted overlaps, `DESIGN GATE PASS` (17,205 generator commands,
15,955 nodes, 10 styles, 11 variables); parity audit `PARITY AUDIT PASS — 132
frames · 118 records · 1,236 verdict rows · 193 renders · 0 missing rows · 0
invented rows`; copy audit holds (1,258 state words · 133 refusal literals ·
0 findings).

R-48 adds the supervisor `Replenishment` screen: the new frame `Replenishment ·
materials and purchase orders` (id 4404, 1448 × 1640, `02 Supervisor`, render
`replenishment-materials-purchase-orders.png`, 2896 × 3280 at scale 2) draws the
three stats (`Materials`, `Low cover`, `Open orders`), the nine-column materials
table with its footer, the nine-column purchase orders table, the alert note
and the four cards (`Set cover`, `Raise purchase order`, `Send order`, `Receive
order`). The supervisor `Operations` group gains `Replenishment` after `Goods
received` and the frame is inserted after `screen_goods` so `02 Supervisor`
still reads in rail order: `05 Daily dispatch` and `66 Devices · rider
handsets` grew 604 → 644 and were re-exported at 2896 × 1288. The screen sits on
the supervisor rail because the write routes require `Stock.GoodsReceived.Write`
(only the supervisor seed holds it); the alert note is grounded in
`ReplenishmentTests` (a low-cover alert clears only after `GR-0002` is recorded).
Parity record `replenishment-materials-purchase-orders.md` covers the 133rd
frame.

R-48 gate: **651 identities hold**, 133 frames audited per frame with 0
findings, 133 screens measured with `heights.json` in sync, 133 frames on 8
pages with no painted overlaps, `DESIGN GATE PASS` (17,472 generator commands,
16,197 nodes, 10 styles, 11 variables); parity audit `PARITY AUDIT PASS — 133
frames · 119 records · 1,258 verdict rows · 194 renders · 0 missing rows · 0
invented rows`; copy audit holds (1,258 state words · 133 refusal literals ·
0 findings).

R-49 adds the accountant `Finance` screen: the new frame `Finance · recurring ·
assets · loans` (id 9581, 1448 × 2592, `04 Accountant`, render
`finance-recurring-assets-loans.png`, 2896 × 5184 at scale 2) draws the three
stats (`Recurring`, `Fixed assets`, `Loans`), the recurring, fixed asset, loan
and schedule tables, the no-auto-post note and the six cards (`Raise recurring
template`, `Post occurrence`, `Register fixed asset`, `Post depreciation`,
`Raise loan`, `Pay installment`). The accountant `Books` group gains `Finance`
after `Rider variance` and the frame is inserted after `screen_variance` so
`04 Accountant` still reads in rail order: the ten rail-driven accountant
frames grew 984 → 1024 and were re-exported at 2896 × 2048. The screen sits on
the accountant rail because the finance write routes require
`Cash.CashBook.Write`; the fixtures are the end state of `FinanceTests`.
Parity record `finance-recurring-assets-loans.md` covers the 134th frame.

R-49 gate: **651 identities hold**, 134 frames audited per frame with 0
findings, 134 screens measured with `heights.json` in sync, 134 frames on 8
pages with no painted overlaps, `DESIGN GATE PASS` (17,943 generator commands,
16,627 nodes, 10 styles, 11 variables); parity audit `PARITY AUDIT PASS — 134
frames · 120 records · 1,281 verdict rows · 195 renders · 0 missing rows · 0
invented rows`; copy audit holds (1,258 state words · 133 refusal literals ·
0 findings).

R-50 adds the accountant `Tax filings` screen: the new frame `Tax filings · PAYE
and corporate` (id 10330, 1448 × 1680, `04 Accountant`, render
`tax-filings-paye-corporate.png`, 2896 × 3360 at scale 2) draws the three stats
(`PAYE tax withheld`, `Corporate tax`, `Filings`), the PAYE and corporate return
cards, the PAYE and corporate filings tables, the lock note and the two filing
cards (`File PAYE`, `File corporate tax`). The accountant `Tax` group gains
`Tax filings` after `Tax register` and the frame is inserted after
`screen_taxregister` so `04 Accountant` still reads in rail order: the ten
rail-driven accountant frames grew 1024 → 1064 and two more grew into the rail
(`36 Day close · blocked` 1060 → 1064, `39 Tax return · December 2026`
1028 → 1064); all twelve renders were re-exported at 2896 × 2128. The screen
sits on the accountant rail because both filing routes require
`Reporting.TaxReturn.File`; the fixtures are the end state of `TaxBreadthTests`.
Parity record `tax-filings-paye-corporate.md` covers the 135th frame.

R-50 gate: **651 identities hold**, 135 frames audited per frame with 0
findings, 135 screens measured with `heights.json` in sync, 135 frames on 8
pages with no painted overlaps, `DESIGN GATE PASS` (18,244 generator commands,
16,889 nodes, 10 styles, 11 variables); parity audit `PARITY AUDIT PASS — 135
frames · 121 records · 1,299 verdict rows · 196 renders · 0 missing rows · 0
invented rows`; copy audit holds (1,258 state words · 133 refusal literals ·
0 findings).

R-51 adds the owner `Pricing guardrails` screen: the new frame `Pricing
guardrails · floors and overrides` (id 2512, 1448 × 1672, `01 Owner`, render
`pricing-guardrails-floors-overrides.png`, 2896 × 3344 at scale 2) draws the
three stats (`Guardrails`, `Overrides`, `Pending`), the guardrails table, the
eleven-column overrides table with its footer, the floor and self-approval
notes and the three cards (`Record guardrail`, `Request override`, `Decide
override`). The owner `Setup` group gains `Pricing guardrails` after `Price
list` (eleven items, `Setup · 11`) and the frame is inserted after
`screen_price_list` so `01 Owner` still reads in rail order: the fourteen
rail-driven owner screens grew 1456 → 1496 and `00 Roles and navigation` grew
1224 → 1252; all fifteen renders were re-exported (`2896 × 2992`,
`2432 × 2504`) plus the new frame, all 136 frames were re-audited, and 134 of
135 frame ids moved, so the 120 parity records citing ids and the owner rail
quotes (`00-map`, `opening-balances-go-live`, `payroll-staff-runs`,
`statement-imports-bank-momo`, `111-shell-rail-setup-collapsed`, `pwa-shell`)
were re-synced. Parity record `pricing-guardrails-floors-overrides.md` covers
the 136th frame.

R-51 gate: **651 identities hold**, 136 frames audited per frame with 0
findings, 136 screens measured with `heights.json` in sync, 136 frames on 8
pages with no painted overlaps, `DESIGN GATE PASS` (18,619 generator commands,
17,217 nodes, 10 styles, 11 variables); parity audit `PARITY AUDIT PASS — 136
frames · 122 records · 1,321 verdict rows · 197 renders · 0 missing rows · 0
invented rows`; copy audit holds (1,258 state words · 133 refusal literals ·
0 findings).

R-52 adds the accountant `Management reports` screen: the new frame
`Management reports · cost trend · route margin · variances` (id 9178,
1448 × 1136, `04 Accountant`, render
`management-reports-cost-trend-route-margin-variances.png`, 2896 × 2272 at
scale 2) draws the three stats (`Cost per good bag`, `Route gross margin`,
`Open variance`), the cost-trend, route-margin and open-variance tables with
their footers and the two rule notes. The accountant `Books` group gains
`Management reports` after `Reports` and the frame is inserted after
`screen_period` so `04 Accountant` still reads in rail order: the twelve
rail-driven accountant screens grew 1064 → 1104, all twelve renders were
re-exported (`2896 × 2208`) plus the new frame, all 137 frames were
re-audited, and 135 of 136 frame ids moved, so the 121 parity records citing
ids and the accountant rail quotes (`00-map`,
`finance-recurring-assets-loans`, `returnables-customer-deposits`,
`tax-filings-paye-corporate`) were re-synced. Parity record
`management-reports-cost-trend-route-margin-variances.md` covers the 137th
frame; the `ui` gate adds the two jsdom tests in
`tests/ui/screens-reports.test.mjs`.

R-52 gate: **651 identities hold**, 137 frames audited per frame with 0
findings, 137 screens measured with `heights.json` in sync, 137 frames on 8
pages with no painted overlaps, `DESIGN GATE PASS` (18,905 generator commands,
17,464 nodes, 10 styles, 11 variables); parity audit `PARITY AUDIT PASS — 137
frames · 123 records · 1,341 verdict rows · 198 renders · 0 missing rows · 0
invented rows`; copy audit holds (1,258 state words · 133 refusal literals ·
0 findings); ui contract 291 worker routes · 132 static + 53 templated client
paths · 69 rail items · 50 `SCREENS` entries · 16 jsdom tests.

R-53 turns the platform `Tenants` item into the tenant admin screen and corrects
its four frames to the real contract: the registry list (`106 Tenants`, now
1448 × 516, `2896 × 1032`), the tenant detail in both states (`107`, 808,
`2432 × 1616`; `108`, 612, `2432 × 1224`) and the edit form (`109`, 500,
`2432 × 1000`). `Contact email`, `Jurisdiction`, `Custom domain`, `Created`,
the append-only `Events` table and the `Change note` field were dropped — the
worker has no field or route for them; the cards carry `Plan`, `Last change`
and the suspension record (`Suspended reason`, `Suspended at`, `Suspended by`),
107 gains the `Suspend tenant` card with `Reason`, and 109 edits `Trading
name` and `Plan`. The live screen `renderPlatformTenants` replaces
`renderPlatformBackup` on `Tenants` (`Backup` keeps the backup overview). All
137 frames were re-audited; 12 frame ids moved and the 7 parity records citing
them were re-synced by name; `tests/ui/screens-platform.test.mjs` adds four
jsdom tests (20 total).

R-53 gate: **651 identities hold**, 137 frames audited per frame with 0
findings, 137 screens measured with `heights.json` in sync, 137 frames on 8
pages with no painted overlaps, `DESIGN GATE PASS` (18,833 generator commands,
17,392 nodes, 10 styles, 11 variables); parity audit `PARITY AUDIT PASS — 137
frames · 123 records · 1,346 verdict rows · 198 renders · 0 missing rows · 0
invented rows`; copy audit holds (1,258 state words · 133 refusal literals ·
0 findings); ui contract 291 worker routes · 132 static + 53 templated client
paths · 69 rail items · 50 `SCREENS` entries · 127 body keys · 20 jsdom tests.
