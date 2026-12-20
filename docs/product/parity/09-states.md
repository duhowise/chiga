# 09 States — parity with `09 States` (frame 123)

**Frames:** `09 States` (frame 123; `designs/renders/09.png`)

**Project:** Chiga · **Slice:** W0-01, extended in W0-02, W0-03 and W6-02 · **Scope:**
design-slice — no app code exists yet; state screens are built with their
features in W1–W5 and the shell states in W0-04.

**Frame evidence:** per-frame `design.audit` + `design.assert --failOn high` on
id 123 — score 100, 0 findings; PNG `designs/renders/09.png` (2432 × 1720,
scale 2) re-exported and inspected 2026-12-18 after the W6-02 states.
**Source:** `designs/build.py` → `build.json` → `figcraft-cli run --out
designs/nsuosika.figcraft`; page `00 Map`.

## Frame sections and labels

Title `Screen states · declared` · subtitle `Fourteen states · no figure inferred`
· chip `No figure inferred`.

| State | Screen | State line | Detail line |
| --- | --- | --- | --- |
| `Empty` | `02 Debtors` | `No receivables` | `Link · all customers` |
| `Loading` | `04 Day close` | `Identities withheld · 1 trip open` | `Skeleton · no totals` |
| `Error` | `07 Batch traceability` | `Read failed` | `Retry · no partial total` |
| `Offline` | `03 Trip settlement` | `3 events queued · Musah` | `Blocked · not faked` |
| `Permission denied` | `06 Production run` | `Release · QA role only` | `Absent · not disabled` |
| `Conflict` | `08 Rider` | `Stop 6 · two devices` | `Earlier receipt wins · late one kept as a suggestion` |
| `Not posted` | `15 Trial balance` | `Derived on read · no journal` | `Derived · never posted` |
| `Empty` | `Ops · tenant health` | `No tenant objects` | `No snapshot · no figure` |
| `Error` | `Ops · tenant health` | `Health read failed` | `Retry · no partial total` |
| `Expired` | `Ops · tenant health` | `Health snapshot expired` | `Refresh · no cached figure` |
| `Session expired` | `58 Access · sign in` | `Session · expired` | `Sign in` |
| `Not permitted` | `57 Roles · permission bundles` | `Access · not permitted` | `Permissions · hidden` |
| `No alerts` | `Ops · alerts · empty` | `No open alerts` | `0 open` |
| `Degraded` | `Ops · health · degraded` | `Cron · stale` | `Degraded` |

## Verdict

| Section / element | Frame | Generated design | Verdict |
| --- | --- | --- | --- |
| Title / subtitle / chip | yes | exact words above | present |
| Fourteen declared state cards | yes | 14 cards in 4 / 4 / 4 / 2 rows with state, screen, state line, detail line | present |
| No-figure rule | yes | no card shows a stale total | present |
| W0-02 ops states | yes | `Empty`, `Error`, `Expired` cards open `Ops · tenant health` | present |
| W0-03 access states | yes | `Session expired` opens `58 Access · sign in`; `Not permitted` opens `57 Roles · permission bundles` | present |
| W6-02 ops states | yes | `No alerts` opens `Ops · alerts · empty`; `Degraded` opens `Ops · health · degraded` | present |

- **Missing:** none at current design scope.
- **Invented:** none.
- **Rework:** W0-02 appended the three ops state cards and changed the frame
  height from 504 to 680; heights were re-pinned, the frame gate passed, and
  the PNG was re-exported/inspected. W0-03 appended the two access state cards
  in a 4 / 4 / 4 layout; the frame stayed at 680, heights remained in sync,
  and the PNG (2432 × 1360) was re-exported and inspected 2026-12-16.
  App-code parity is deferred to each feature slice and W0-04. W6-02 appended
  the `No alerts` and `Degraded` cards in a 4 / 4 / 4 / 2 layout, changed the
  frame height from 680 to 860, re-pinned heights, passed the design gate and
  re-exported/inspected the PNG (2432 × 1720) 2026-12-18; `106 Tenants` grew
  from 352 to 404 for the two new platform rail items.
