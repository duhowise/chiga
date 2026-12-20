# 59 Shell states — parity with `59 Shell states · install · update · offline` (frame 582)

**Frames:** `59 Shell states · install · update · offline` (frame 582; `designs/renders/59.png`)

**Project:** Chiga · **Slice:** W0-01, built in W0-04 · **Scope:** the shell
state catalogue; W0-04 builds the install, update and offline conditions into
the PWA shell. Rider outbox states land in W5 and tenant-bound access states
land with the access screen.

**Frame evidence:** per-frame `design.audit` + `design.assert --failOn high` on
id 582 — score 100, 0 findings; PNG `designs/renders/59.png` (2432 × 1744,
scale 2) re-exported and inspected 2026-12-17.
**Source:** `designs/build.py` → `build.json` → `figcraft-cli run --out
designs/nsuosika.figcraft`; page `00 Map`.
**Shell evidence:** `src/Chiga.Worker/public/app.js`, `app.css`, `sw.js`;
`tests/e2e/specs/pwa-shell.spec.mjs` (4 Playwright tests passed 2026-12-17).

## Frame sections and labels

Title `Shell states · install · update · offline` · subtitle `17 states · no
ledger cached` · chip `No ledger cached`.

| State | Second line | Action |
| --- | --- | --- |
| `Installable` | `Install · home screen` | `Install` |
| `Installed` | `Installed · home screen` | `—` |
| `Update available` | `Update · available` | `Reload` |
| `Update required` | `Update · required` | `Reload` |
| `Offline · rider` | `Offline · 3 queued` | `Sync` |
| `Offline · no trip` | `Trip · not cached` | `—` |
| `Offline · other roles` | `Connection required` | `—` |
| `Sync paused` | `Sync · paused` | `Sync` |
| `Session expired` | `Session · expired` | `Sign in` |
| `Local sign-out` | `Session · local sign-out` | `—` |
| `Device revoked` | `Device · revoked` | `—` |
| `Storage low` | `Storage · low` | `Sync` |
| `Last sync` | `Last synced · 18:40` | `—` |
| `PIN locked` | `PIN · locked` | `Unlock` |
| `PIN not set` | `PIN · not set` | `Set PIN` |
| `Credit pending` | `Pending approval · 1 held` | `Sync` |
| `Stop conflict` | `Stop 6 · two devices` | `Sync` |

## Verdict

| Section / state / action | Frame | Shell code | Verdict |
| --- | --- | --- | --- |
| Title / subtitle / chip | yes | `Shell states · install · update · offline` / `17 states · no ledger cached` / `No ledger cached` in the design | present (design) |
| `Installable` — `Install · home screen` — `Install` | yes | `beforeinstallprompt` captured; header strip and `.shell-state` draw the frame words; `Install` calls the browser prompt only; Playwright test 1 | present |
| `Installed` — `Installed · home screen` — `—` | yes | `display-mode: standalone` / `navigator.standalone`; card with no action; no header strip; Playwright test 2 | present |
| `Update available` — `Update · available` — `Reload` | yes | waiting service worker shown in strip and card; `Reload` posts `SKIP_WAITING` and reloads only after the operator click; Playwright test 1 | present |
| `Update required` — `Update · required` — `Reload` | yes | `chiga:update-required` condition outranks `Update available`; `Reload` is operator-only; Playwright test 1 | present |
| `Offline · other roles` — `Connection required` — `—` | yes | `navigator.onLine` + online/offline events; offline cold start renders the shell; Playwright test 3 | present |
| `Offline · rider` — `Offline · 3 queued` — `Sync` | yes | rider outbox and sync queue are W5; not in the W0-04 shell | present (contract: W5 rider handset) |
| `Offline · no trip` — `Trip · not cached` — `—` | yes | cached-trip read is W5 | present (contract: W5 rider handset) |
| `Sync paused` — `Sync · paused` — `Sync` | yes | rider outbox pause states are W5 | present (contract: W5 rider handset) |
| `Session expired` — `Session · expired` — `Sign in` | yes | W0-03 API emits the state word; the tenant-bound sign-in screen is the access UI slice | present (design); interactive sign-in UI deferred |
| `Local sign-out` — `Session · local sign-out` — `—` | yes | tenant-bound sign-out screen is the access UI slice | present (design); interactive sign-in UI deferred |
| `Device revoked` — `Device · revoked` — `—` | yes | rider device revocation is W5 | present (contract: W5 rider handset) |
| `Storage low` — `Storage · low` — `Sync` | yes | rider storage estimate is W5 | present (contract: W5 rider handset) |
| `Last sync` — `Last synced · 18:40` — `—` | yes | rider outbox stamp is W5 | present (contract: W5 rider handset) |
| `PIN locked` — `PIN · locked` — `Unlock` | yes | rider PIN vault is W5 | present (contract: W5 rider handset) |
| `PIN not set` — `PIN · not set` — `Set PIN` | yes | rider PIN vault is W5 | present (contract: W5 rider handset) |
| `Credit pending` — `Pending approval · 1 held` — `Sync` | yes | rider offline credit-pending state is W5 | present (contract: W5 rider handset) |
| `Stop conflict` — `Stop 6 · two devices` — `Sync` | yes | rider stop conflict is W5 | present (contract: W5 rider handset) |
| `17 states` chip and no-figure rule | yes | catalogue count is not a runtime control; the shell holds no ledger data and the service worker caches static assets only; cache audit in Playwright test 3 | present |

- **Missing:** none at W0-04 scope; the rider-outbox states are explicitly W5
  and the tenant-bound session states belong to the access screen.
- **Invented:** none.
- **Rework:** W0-04 built `index.html`, `app.css`, `app.js`, `sw.js`,
  `manifest.webmanifest` and the icons from the inspected frames; the frame was
  re-exported and inspected after the frame-id shift (`455 → 491`). No frame
  text changed in W0-04; `designs/build.py` gained six verification identities
  (17 shell states, declared install/update/offline set, four strip conditions,
  strip order, map page).
