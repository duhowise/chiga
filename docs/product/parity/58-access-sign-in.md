# 58 Access · sign in — parity with `58 Access · sign in` (frame 235)

**Frames:** `58 Access · sign in` (frame 235; `designs/renders/58.png`)

**Project:** Chiga · **Slice:** W0-03 contract plus product UI · **Scope:**
design-slice, the Worker access contract and the tenant-bound sign-in screen
rendered by `src/Chiga.Worker/public/screens.js` from `app.js`.

**Frame evidence:** per-frame `design.audit` + `design.assert --failOn high` on
id 235 — score 100, 0 findings; PNG `designs/renders/58.png` (2432 × 1120,
scale 2) inspected 2026-12-16.
**Source:** `designs/build.py` → `build.json` → `figcraft-cli run --out
designs/nsuosika.figcraft`; page `00 Map`.
**Worker evidence:** `src/Chiga.Worker/TenantDurableObject.cs`,
`src/Chiga.Core/AccessStore.cs`, `src/Chiga.Core/AccessCrypto.cs`; smoke
`node scripts/smoke-access.mjs` on local `workerd`; copy audit
`python3 scripts/copy-audit.py`.
**UI evidence:** `src/Chiga.Worker/public/screens.js` (`renderLogin`),
`src/Chiga.Worker/public/app.js` (`bootstrap`, `acceptSession`, `signOut`),
`src/Chiga.Worker/public/app.css`; Playwright `specs/product-ui.spec.mjs`
renders frame 58 at `/login`, proves bad-credentials refusal, owner sign-in,
POST `/access/sign-out`, and zero axe findings; `specs/a11y.spec.mjs` covers the
shell states.

## Frame sections and labels

| Section | Frame's own words |
| --- | --- |
| Page head | `Access` · `Ashaiman Pure Water · factory operations` · `Session · signed out` |
| Shop panel | `NsuoSika` · `nsuo · sika` · `Shop` · `Ashaiman Pure Water` · `Ashaiman · sachet water` · `Runs · Stock · Routes · Cash` · `Access is issued by the owner` · `New shop · Set up` |
| Access card | `Access` · `Ashaiman Pure Water` · `Phone or email` · `Password` · `Show` · `Session · signed out` · `Sign in` · `Reset · ask the owner` |
| Footer | `NsuoSika · v1.4.0` |

## Verdict

| Section / field / action / state | Frame | Worker contract | Verdict |
| --- | --- | --- | --- |
| Tenant name on the shop panel and card | yes | `GET /api/v1/tenants/:tenant/branding` returns `{tenant, name}`; `name` is `tenant_meta.name`, falling back to `NsuoSika` (never blank) | present (contract) |
| `Phone or email` | yes | sign-in body carries `{login, password}`; login is trimmed and matched case-insensitively | present (contract) |
| `Password` / `Show` | yes | password is never returned, logged or stored in plaintext; `Show` toggles the input type in the rendered screen | present |
| `Session · signed out` | yes | requests without a session cookie return `401 { "error": "Session · signed out" }` | present |
| `Sign in` | yes | `POST .../access/sessions` sets `__Host-chiga_session` (HttpOnly, Secure, SameSite=Lax, Path=/, Max-Age=43200) and returns user, roles, permissions, csrfToken, expiresAt; no token in the body | present |
| Bad credentials | state word required | `401 { "error": "Credentials · invalid" }` for both unknown login and wrong password; no cookie is set | present |
| `Session · expired` | state word required | expired or revoked sessions return `401 { "error": "Session · expired" }` and clear the cookie | present |
| `New shop · Set up` | yes | opens the four-step Setup wizard (`/setup`) backed by `POST /api/v1/public/onboarding`; bootstrap endpoint works once per tenant | present |
| Sign in / sign out lifecycle | yes | sign-in sets `__Host-chiga_session`; the rail `Sign out` posts `/access/sign-out` with the session CSRF token, clears local state and returns to `/login`, where a reload stays signed out | present |
| No role picker | not drawn | sign-in accepts only `{login, password}`; extra fields such as `role` are ignored and permissions come from assigned bundles | present |
| No browser token storage | not drawn | only the HttpOnly `__Host-` cookie is issued; session token is stored server-side as a SHA-256 hash in `access_sessions.token_hash`; CSRF token is kept in `sessionStorage` | present |
| No signed-out rail | not drawn | signed-out `/` and `/login` render the Access screen; the rail renders only in the authenticated app or explicit `?role=` preview | present |

- **Missing:** none; live sign-in starts with empty fields (the frame's
  `owner@nsuosika.local` is the design sample; the field shows it as a
  placeholder on the demo tenant).
- **Invented:** none; the frame's sample line `Ashaiman · sachet water` is a
  tenant label, not a branding field.
- **Rework:** W6-06 rendered the frame from `screens.js`/`app.css`, wired the
  form to `POST /access/sessions` and added sign-out through
  `POST /access/sign-out`; the Playwright product suite and axe audit run
  against the real served screen.
