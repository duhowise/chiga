# 63 Delivery list — parity with `63 Delivery list · B-0412-A` (frame 11340)

**Frames:** `63 Delivery list · B-0412-A` (frame 11340; `designs/renders/63.png`)

**Project:** Chiga · **Slice:** W3-02 · **Scope:** design-slice plus the live
batch delivery list read contract. Printing and opening the batch are UI
actions deferred to the UI slice.

**Frame evidence:** per-frame `design.audit` + `design.assert --failOn high` on
the `63 Delivery list · B-0412-A` frame (page `06 Documents`); PNG
`designs/renders/63.png` (2432 × 3488, scale 2) exported and inspected
2026-12-17.
**Source:** `designs/build.py` → `build.json` → `figcraft-cli run --out
designs/nsuosika.figcraft`.
**Worker evidence:** `GET /api/v1/tenants/:tenant/dispatch/delivery-list/:batchCode`
in `src/Chiga.Worker/TenantDurableObject.cs` → `src/Chiga.Core/DispatchOpsStore.cs`;
smoke `node scripts/smoke-dispatch-day.mjs`; test
`DispatchOpsTests.Daily_Dispatch_And_Delivery_List_Tie_Out_19_Of_21_Stops`.

## Frame own words

| Section | Frame's own words |
| --- | --- |
| Head | `Delivery list · B-0412-A` · `Run R-0411 · expires 1 Mar 2027 · 459 bags to 19 customers` · `Generated 3 December 2026 · 16:40 · Auntie Akos` |
| Top cells | `Batch` `B-0412-A · released`; `Delivered` `459 bags · 19 stops`; `Purpose` `Recall · RC-0001` |
| Table | columns `Customer`, `Route`, `Trip`, `Vehicle`, `Rider`, `Date`, `Bags`, `Document`; 19 rows in service order, first `Maame Serwaa Provisions` `Ashaiman/Tema Station` `T-1201-A` `GT-4521-24` `Musah` `2 Dec 2026` `25` `SR-1201-A01`, last `Adjei Kojo Provisions` `Ashaiman/Tema Station` `T-1201-B` `GT-8832-22` `Kofi` `2 Dec 2026` `19` `SR-1201-B08`; foot `19 customers` `2 trips` `2 vehicles` `459` `19 documents` |
| Checks | `Check · 459 bags listed = 459 delivered` `459`; `Check · 19 documents = 19 served stops` `19` |
| Actions | `Print` · `Open the batch` |

## Verdict

| Section / field / action | Frame | Worker contract | Verdict |
| --- | --- | --- | --- |
| Head, batch, run, expiry and delivered count | yes | `batchCode`, `runNo`, `productName`, `expiryDate`, `deliveredBags`; `deliveredBags` is the batch's delivered allocation evidence (`459` here) | present (contract) |
| Subtitle `459 bags to 19 customers` | yes | `deliveredBags` 459, `customers` 19; both derived from the delivered allocation rows | present (contract) |
| Top cells | yes | `Batch` is `batchCode` with status implied by the released batch; `Delivered` is `deliveredBags` and `customers`; `Purpose` is `Recall · {recallNo}` when the batch has a recall and `Distribution record` otherwise | present (contract) |
| Service-order rows | yes | `rows[]` ordered by trip then stop sequence; each row carries `sequence`, `customerCode`, `customerName`, `routeName`, `tripNo`, `vehiclePlate`, `riderName`, `occurredOn`, `bags`, `documents`; since W3-05 `documents` prefers live receipt/invoice document numbers (`COALESCE` live sale docs first) and falls back to allocation documents only when no live document exists | present (contract) |
| Footer totals | yes | `totals` carries `customers` 19, `trips` 2, `vehicles` 2, `bags` 459, `documents` 19 | present (contract) |
| Tie-out checks | yes | `checks[]` returns `Check · 459 bags listed = 459 delivered` (value `459`, holds when rows equal all delivered allocations) and `Check · 19 documents = 19 served stops` (value `19`, holds when each row has a document) | present (contract) |
| Recall purpose | yes | `recallNo` is the latest recall on the batch; `purpose` becomes `Recall · RC-0001` after a recall is raised while rows and totals stay unchanged | present (contract) |
| `Print`, `Open the batch` | yes | no server mutation is needed to print or read the batch; interactive controls are the UI slice | present (contract: delivery list; interactive UI deferred) |
| Role, session and refusals | no separate frame | reads require `Production.Batches.Read`; anonymous `401 Session · signed out`; missing batch `404 Batch · not found`; malformed/unknown route data refused by the owning stores | present |

- **Missing:** none at W3-02 contract scope.
- **Invented:** none. The list is read from the append-only
  `production_batch_allocations` rows for the batch and the trip snapshots;
  it creates no second stock or money ledger.
- **Divergences recorded:** the frame prints the generic route label
  `Ashaiman/Tema Station` on every row, while the live contract returns the
  saved trip-snapshot route names (`ASH-01 Ashaiman` for `T-1201-A`,
  `ASH-02 Afienya` for `T-1201-B`) from the same data that produces frame 05;
  no invented label is added. The frame's `Generated 3 December 2026 · 16:40 ·
  Auntie Akos` is the fixture's static fixture time/actor; the live response
  returns `generatedAt` from the worker clock and `generatedBy` from the
  signed-in user (or `System` when no actor is available). The frame shows
  purpose `Recall · RC-0001`; a batch without a recall returns
  `Distribution record`.

## Rework this forced

- `DispatchOpsStore.GetDeliveryList` resolves the batch and latest recall,
  then reads `production_batch_allocations` filtered to `kind = 'delivered'`
  and `bags > 0`, ordered by `trip_no, stop_seq, id`; totals are computed from
  those rows and the batch's delivered total independently so the two checks
  can fail rather than silently agree.
- `node scripts/smoke-dispatch-day.mjs` seeds two loaded trips and nineteen
  delivered allocations across `B-0412-A` (459 bags) and `B-0412-B` (16 bags),
  proving the daily view's 475 delivered = 459 + 16 and the delivery list's
  459 bags / 19 customers / 2 trips / 2 vehicles / 19 documents, first/last
  rows, both checks, and the recall purpose switch after `RC-0001`.
