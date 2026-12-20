# Platform sign in — parity with `Platform · sign in` (frame 16291)

**Frames:** `Platform · sign in` (frame 16291; `designs/renders/platform-sign-in.png`)

**Project:** Chiga · **Slice:** W6-10 · **Scope:** platform operator sign-in
at `/platform` for the Worker-level platform session; no shop ledger or
customer surface.

**Frame evidence:** per-frame `design.audit` + `design.assert --failOn high`
on id 16291 — score 100, 0 findings; PNG
`designs/renders/platform-sign-in.png` (2432 × 986, scale 2) exported and
inspected 2026-12-19.
**Source:** `designs/build.py` → `build.json` → `figcraft-cli run --out
designs/nsuosika.figcraft`; page `00 Map`.
**Worker evidence:** `POST /api/v1/ops/sessions`, `GET /api/v1/ops/session`
and `POST /api/v1/ops/sign-out` in `src/Chiga.Worker/Worker.cs`; OPS KV session
records `platform:session:<sha256(token)>`, `__Host-chiga_platform_session`
cookie, CSRF on mutations; `src/Chiga.Worker/public/app.js` `/platform`
bootstrap and `src/Chiga.Worker/public/screens.js` `renderPlatformLogin`.
**UI evidence:** `tests/e2e/specs/product-ui-actions.spec.mjs` platform test
signs in with the configured operator credentials, refuses a wrong password
with `Platform · credentials invalid`, opens the platform rail, and signs out
to `Session · signed out`; `scripts/smoke-ops.mjs`, `smoke-telemetry.mjs` and
`smoke-backup-admin.mjs` prove anonymous `401 Platform · signed out`.

## Frame sections and labels

| Section | Frame's own words |
| --- | --- |
| Header | `Platform access` / `NsuoSika · platform operators` / chip `Session · signed out` |
| Shop panel | `NsuoSika` · `nsuo · sika` · `Platform` · `Operators` · `Tenants · health · alerts · backup` · `No shop ledger or customer data` |
| Form card | `Platform access` · `Operator sign-in` · `Login` (`platform@nsuosika.local`) · `Password` (`Show`) · `Session · signed out` · `Sign in` |

## Verdict

| Section / label / state | Frame | Worker surface | Verdict |
| --- | --- | --- | --- |
| Header title / subtitle / status chip | yes | `/platform` renders `.access-shell` with `Platform access`, `NsuoSika · platform operators` and `Session · signed out` | present |
| Shop panel | yes | aside carries `Platform`, `Operators`, `Tenants · health · alerts · backup`, `No shop ledger or customer data` | present |
| Form title / subtitle | yes | card renders `Platform access` and `Operator sign-in` | present |
| `Login` | yes | text input `name="login"` (autocomplete username) posts `{ login, password }` | present |
| `Password` / `Show` | yes | password input with show/hide control posts `{ login, password }` | present |
| `Session · signed out` | yes | rendered before sign-in; sign-out returns to the same state | present |
| `Sign in` | yes | submits `POST /api/v1/ops/sessions`; on `200` stores the session in memory and opens the platform rail; wrong credentials show `Platform · credentials invalid` | present |
| Anonymous operations guard | — | every `/api/v1/ops/*` read and tenant backup/restore mutation answers `401 Platform · signed out` without the cookie; missing CSRF on a mutation is `403 Platform · not permitted`; unconfigured env is `503 Platform · not configured` | present |

- **Missing:** none at W6-10 scope; the `/platform` sign-in renders every
  section, control and state drawn on frame 16291.
- **Invented:** none. The session cookie, CSRF token and env-configured
  operator credentials are Worker auth, not product fields; the screen has no
  shop ledger or customer data.

## Rework this forced

- W6-10 initially reused the shop `58 Access · sign in` grammar without a
  platform frame; the frame `Platform · sign in` (id 16291) was added to
  `designs/build.py`, generated, audited/asserted, measured, overlap-checked,
  exported to `platform-sign-in.png` and inspected 2026-12-19, and the
  `/platform` screen was aligned to its words.
- The sign-in frame sits on `00 Map` like the shop Access frame and is exempt
  as a root entry surface in the routing proof; adding it after the role pages
  required `page_for` to select the existing map page rather than renaming
  `07 Platform`.
