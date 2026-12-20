# 113 Shell · header · status strip — parity with `113 Shell · header · status strip` (frame 1032)

**Frames:** `113 Shell · header · status strip` (frame 1032; `designs/renders/113.png`)

**Project:** Chiga · **Slice:** W0-01, built in W0-04 · **Scope:** the header
status strip is built into the PWA shell and verified in Chrome.

**Frame evidence:** per-frame `design.audit` + `design.assert --failOn high` on
id 1032 — score 100, 0 findings; PNG `designs/renders/113.png` (2896 × 2136,
scale 2) re-exported and inspected 2026-12-17.
**Source:** `designs/build.py` → `build.json` → `figcraft-cli run --out
designs/nsuosika.figcraft`; page `00 Map`.
**Shell evidence:** `src/Chiga.Worker/public/app.js` (`conditionList`,
`renderHeader`), `app.css`; Playwright tests 1 and 3.

## Frame sections and labels

Title `Header · status strip` · subtitle `Shell conditions · one strip · shown
while the condition holds` · chip `Install · update · offline`.

| State | Second line | Action |
| --- | --- | --- |
| `Installable` | `Install · home screen` | `Install` |
| `Update available` | `Update · available` | `Reload` |
| `Update required` | `Update · required` | `Reload` |
| `Offline · other roles` | `Connection required` | `—` |

Header sample: `UPDATE AVAILABLE` · `Update · available` · `Reload`. Footer
note: `Words · 59 Shell states · install · update · offline`.

| Section | Frame's own words |
| --- | --- |
| Rules | Placement `Header · row below the title row`; Width `1144 px · full header width`; Height `44 px`; Order `Offline · other roles → Update required → Update available → Installable`; Prompt `no prompt card · one header strip`; Reload `operator choice · never auto-reload`; Install `browser prompt · no third-party script`; Absent `no condition · header stays 56 px`; Clears `condition ends · strip removed`; Installed `no strip · no action`; Source `browser conditions · no read · no loading or error state`; Rider `phone header · offline chip`; Rail foot `Not in this role · Sign out` |

## Verdict

| Section / element | Frame | Shell code | Verdict |
| --- | --- | --- | --- |
| Title / subtitle / chip | yes | spec frame words remain in the design | present (design) |
| Header strip sample | yes | `.header-status-strip` is 44 px high with state, detail and one action: `Update available` / `Update · available` / `Reload` (CSS uppercase state); test 1 | present |
| `Installable` — `Install · home screen` — `Install` | yes | `beforeinstallprompt` event captured, prevented, rendered in strip and card; `Install` calls the browser prompt; test 1 | present |
| `Update available` — `Update · available` — `Reload` | yes | waiting worker detected via `updatefound`/`registration.waiting`; strip and card render; operator `Reload` posts `SKIP_WAITING` and waits for `controllerchange`; test 1 | present |
| `Update required` — `Update · required` — `Reload` | yes | `chiga:update-required` condition outranks `Update available`; operator `Reload`; test 1 | present |
| `Offline · other roles` — `Connection required` — `—` | yes | `!navigator.onLine` renders the warning strip with no action; offline cold start; test 3 | present |
| Order: Offline → Update required → Update available → Installable | yes | `conditionList()` pushes in that order and `renderHeader` draws `[0]`; tests 1 and 3 prove update-required over update-available and offline over install | present |
| No prompt card · one header strip | yes | the strip is rendered inside `.site-header`; shell state cards are the separate frame 59 catalogue/surface, not a popup | present |
| Reload — operator choice · never auto-reload | yes | `applyUpdate` runs only from a button; test 1 sets a window marker, waits 500 ms after the update arrives, and confirms no reload until `Reload` | present |
| Install — browser prompt · no third-party script | yes | `beforeinstallprompt.preventDefault()` and `event.prompt()` only; no third-party script in index.html | present |
| Absent — no condition · header stays 56 px | yes | `.header-top { min-height: 56px }`; no strip element when `conditionList()` is empty; tests 2 and 3 assert strip count 0 | present |
| Clears — condition ends · strip removed | yes | online event removes offline strip; install click removes install strip; reload clears update states; tests 1 and 3 | present |
| Installed — no strip · no action | yes | standalone display-mode renders the `Installed` card only and no strip; test 2 | present |
| Source — browser conditions · no read · no loading or error state | yes | app.js makes no API read while booting and has no loading/error strip condition; Playwright test 1 collects zero console/page errors | present |
| Rider — phone header · offline chip | yes | `?role=rider` phone shell renders `.phone-offline-chip` `Offline` when offline; test 1 | present |
| Rail foot — Not in this role · Sign out | yes | present on every desktop rail; test 1 owner foot text; CSS | present |

- **Missing:** none at W0-04 scope.
- **Invented:** none.
- **Rework:** W0-04 built the strip and conditions; frame re-exported and
  inspected after the frame-id shift (`910 → 946`). `Update required` is wired
  to a `chiga:update-required` condition for the coming version-refusal slice;
  W0-04 proves its precedence and operator-only reload.
