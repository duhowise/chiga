# 112 Shell · rail · pinned action — parity with `112 Shell · rail · pinned action` (frame 860)

**Frames:** `112 Shell · rail · pinned action` (frame 860; `designs/renders/112.png`)

**Project:** Chiga · **Slice:** W0-01, built in W0-04 · **Scope:** the pinned
rail action and the rider phone-tab shell are built into the PWA shell.

**Frame evidence:** per-frame `design.audit` + `design.assert --failOn high` on
id 860 — score 100, 0 findings; PNG `designs/renders/112.png` (2896 × 2272,
scale 2) re-exported and inspected 2026-12-17.
**Source:** `designs/build.py` → `build.json` → `figcraft-cli run --out
designs/nsuosika.figcraft`; page `00 Map`.
**Shell evidence:** `src/Chiga.Worker/public/app.js` (`renderRail`,
`renderPhoneTabs`), `app.css`; Playwright test 1.

## Frame sections and labels

Title `Rail · pinned action` · subtitle `One action per role · rail head · above
the menu` · chip `5 roles · 1 action each`.

| Role | Pinned action | Opens | Rail item | Gate |
| --- | --- | --- | --- | --- |
| `Owner` | `Approvals` | `21 Approvals` | `Money · Approvals` | `Approvals.Read` |
| `Supervisor` | `Load-out` | `12 Load-out` | `Operations · Load-out` | `Dispatch.LoadOut.Read` |
| `QA` | `Release queue` | `11 QA release queue` | `Quality · Release queue` | `Production.Releases.Manage` |
| `Accountant` | `Day close` | `04 Day close` | `Money · Day close` | `Close.DayClose.Read` |
| `Rider` | `Today` | `Today · phone tab` | `Phone tab · Today` | `—` |

| Section | Frame's own words |
| --- | --- |
| Rails | Owner / Supervisor / QA / Accountant panels: role badge + pinned action button + `Opens · {destination}`; rider is phone-tab only |
| Rules | Position `Rail head · below the role badge · above the menu`; Size `192 × 44 px · primary fill`; Menu `unchanged · every rail row stays reachable`; Gate `same permission as the rail item`; Grant absent `not drawn`; Active row `stays in the menu`; Foot `Not in this role · Sign out · unchanged`; Rider `phone tab · Today · no desktop rail`; note `Setup group · collapsed as frame 111` |

## Verdict

| Section / element | Frame | Shell code | Verdict |
| --- | --- | --- | --- |
| Title / subtitle / chip | yes | spec frame words remain in the design | present (design) |
| `Owner` pinned `Approvals` | yes | `.rail-pinned` button `Approvals` in the owner rail head under the badge; clicking sets `Approvals` active and keeps its rail row highlighted; test 1 | present |
| `Supervisor` pinned `Load-out` | yes | `?role=supervisor` draws badge `Supervisor` / `Yaw Mensah` and `.rail-pinned` `Load-out`; test 1 | present |
| `QA` pinned `Release queue` | yes | `?role=qa` draws `.rail-pinned` `Release queue`; test 1 | present |
| `Accountant` pinned `Day close` | yes | `?role=accountant` draws `.rail-pinned` `Day close`; test 1 | present |
| `Rider` pinned `Today` · phone tab | yes | `?role=rider` draws no desktop rail; `.phone-tabs` has three 44 px tabs `Today` (active), `Stops`, `Cash`; `Today` is the phone tab; test 1 | present |
| Rules — position and size | yes | pinned button sits below `.role-badge` and above the menu; CSS 192 × 44 px, primary fill; test 1 | present |
| Rules — menu unchanged, active row stays | yes | every rail item remains rendered; switching via the pinned button moves `aria-current="page"` to its row without removing it; app.js `setScreen` | present |
| Rules — gate | yes | shell preview bundles use the same per-role pinned map and permission names as `AccessCatalog`; live session-bundle filtering belongs to the tenant-bound access UI slice | present (preview) |
| Rules — grant absent not drawn | yes | `platform` has no pinned action; no pinned button is rendered; rider has no desktop rail | present |
| Rules — foot unchanged | yes | withheld note and `Sign out` remain at the rail foot for every desktop role | present |
| Rules — Setup group collapsed as frame 111 | yes | owner rail Setup disclosure is the frame 111 control; test 1 | present |

- **Missing:** live session-driven role resolution is part of the tenant-bound
  access UI slice; W0-04 renders the shell with `?role=` preview data and no
  visible role picker.
- **Invented:** none; the platform rail is from frame `00 Roles and navigation`
  and has no pinned action in this frame.
- **Rework:** W0-04 built the pinned buttons, rails and rider phone tabs; frame
  re-exported and inspected after the frame-id shift (`729 → 765`).
