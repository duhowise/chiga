# 111 Shell · rail · Setup collapsed — parity with `111 Shell · rail · Setup collapsed` (frame 687)

**Frames:** `111 Shell · rail · Setup collapsed` (frame 687; `designs/renders/111.png`)

**Project:** Chiga · **Slice:** W0-01, built in W0-04 · **Scope:** the owner
rail disclosure is built into the PWA shell.

**Frame evidence:** per-frame `design.audit` + `design.assert --failOn high` on
id 687 — score 100, 0 findings; PNG `designs/renders/111.png` (2896 × 2136,
scale 2) re-exported and inspected 2026-12-17.
**Source:** `designs/build.py` → `build.json` → `figcraft-cli run --out
designs/nsuosika.figcraft`; page `00 Map`.
**Shell evidence:** `src/Chiga.Worker/public/app.js` (`renderRail`,
`render()`), `app.css`; Playwright test 1 (`pwa-shell.spec.mjs`).

## Frame sections and labels

Title `Rail · Setup collapsed` · subtitle `Owner rail · Overview active · Setup
· 9 items in one disclosure row` · chip `Setup · 9 items · 1 row`.

| Section | Frame's own words |
| --- | --- |
| Owner rail | `NsuoSika` · `nsuo · sika` · `OWNER` / `Auntie Akos` · pinned `Approvals` · Money: `Overview` active, `Approvals`, `Debtors`, `Cash book`, `Day close`, `Reports` · Operations: `Production`, `Batches`, `Goods received`, `Load-out`, `Dispatch`, `Settlement` · Books: `Statements`, `Stock`, `Rider variance` · `SETUP · 9` disclosure row · `Not in this role · ledger reports · accountant` · `Sign out` |
| States — Collapsed | `Collapsed` / `Default · 9 items hidden`; disclosure row `▸ SETUP · 9` |
| States — Expanded | `Expanded` / `Toggled open · 9 items`; disclosure row `▾ SETUP · 9`; items `Product lines`, `Price list`, `Tax rates`, `Customers`, `Routes`, `Riders`, `Retention`, `Shop settings`, `Roles` |
| States — Active inside Setup | `Active inside Setup` / `Stays open · active row visible`; same nine items, `Product lines` active |
| Rules | Group `Setup`; Row `192 × 36 px`; Count `visible items · 9`; Default `collapsed`; Active inside `stays open`; Empty group `not drawn`; Control `▸ closed · ▾ open`; Other groups `unchanged`; footer `Group of the active row · stays open · active row never hidden` |

## Verdict

| Section / element | Frame | Shell code | Verdict |
| --- | --- | --- | --- |
| Title / subtitle / chip | yes | spec frame words remain in the design; runtime chrome uses the frame's rail words | present (design) |
| Owner rail | yes | `NsuoSika`, `nsuo · sika`, badge `Owner` / `Auntie Akos`, pinned `Approvals`, Money/Operations/Books items, Setup disclosure, `Not in this role · ledger reports · accountant`, `Sign out` — exact NAV/PEOPLE/WITHHELD words; Playwright test 1 | present |
| `Collapsed` — default | yes | `.setup-disclosure` renders `▸ Setup · 9`, `aria-expanded="false"`; nine tab-items hidden; 15 rail items shown; test 1 | present |
| `Expanded` — toggled open | yes | clicking the disclosure sets `aria-expanded="true"`, caret `▾`, renders all nine Setup items (24 rail items); test 1 | present |
| `Active inside Setup` — stays open | yes | selecting `Product lines` marks it `aria-current="page"` and keeps the group open when the disclosure is clicked; returning to `Overview` collapses it; test 1 | present |
| Nine Setup items | yes | `Product lines`, `Price list`, `Tax rates`, `Customers`, `Routes`, `Riders`, `Retention`, `Shop settings`, `Roles` in that order; test 1 | present |
| Rules — row geometry | yes | `.setup-disclosure` is 192 × 36 px inside the 232 px rail (20 px side padding); primary rail item height 36 px; CSS | present |
| Rules — count, default, active, empty group, control, other groups | yes | count is the visible item list length (9); default collapsed; active inside stays open; empty groups are skipped (`items.length === 0`); caret `▸`/`▾`; other groups render unchanged; test 1 | present |
| Rules card footer | yes | footnote `Group of the active row · stays open · active row never hidden` is a design specification; the behaviour is tested | present |

- **Missing:** none at W0-04 scope.
- **Invented:** none; `?role=` is a preview selection for the shell verification
  and is not a visible control (no role picker exists).
- **Rework:** W0-04 built the owner rail and disclosure; the frame was
  re-exported and inspected after the frame-id shift (`570 → 606`).
