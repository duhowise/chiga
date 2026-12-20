# PWA shell and offline boundary — W0-04 parity

**Frames:** `59 Shell states · install · update · offline` (frame 573; `designs/renders/59.png`) · `111 Shell · rail · Setup collapsed` (frame 688; `designs/renders/111.png`) · `112 Shell · rail · pinned action` (frame 851; `designs/renders/112.png`) · `113 Shell · header · status strip` (frame 1032; `designs/renders/113.png`)

**Project:** Chiga · **Slice:** W0-04 · **Frames:** `59 Shell states · install · update · offline` (572), `111 Shell · rail · Setup collapsed` (687), `112 Shell · rail · pinned action` (846), `113 Shell · header · status strip` (1027).
**Rendered evidence:** `designs/renders/59.png` (2432 × 1744), `111.png`,
`112.png`, `113.png` (each 2896 × 2136, scale 2), all audited; `59.png` and the
three shell frames were re-exported and inspected in the W0-04 verification and
the shell frame ids were refreshed for W6-05.
## Delivered

| Piece | Where | Words / behaviour |
| --- | --- | --- |
| Manifest | `src/Chiga.Worker/public/manifest.webmanifest` | `name` / `short_name` `NsuoSika`, `description` `Factory management and bookkeeping`, `start_url` `/`, `scope` `/`, `display` `standalone`, `background_color` / `theme_color` `#ffffff`, 192 and 512 PNG icons (512 `any maskable`) |
| Icons | `src/Chiga.Worker/public/icons/` | `icon-192.png` (192×192), `icon-512.png` (512×512), `apple-touch-icon.png` (180×180) — approved assets copied from the NsuoSika set |
| Shell document | `public/index.html` | title `NsuoSika`, manifest + icon + apple-touch-icon links, `/app.css`, deferred `/screens.js` and `/app.js`; no inline script or style |
| Shell chrome | `public/app.js`, `public/screens.js`, `public/app.css` | owner/supervisor/QA/accountant/platform rails, Setup disclosure (`Setup · 10`), pinned actions per frame 112, rider phone tabs (`Today` / `Stops` / `Cash`) + offline chip, header status strip per frame 113, shell state cards; `/login` Access frame 58, `/setup` frames 71–74, session bootstrap/sign-out and API-backed rail screens (`product-ui.spec.mjs`) |
| Service worker | `public/sw.js` | precaches the static shell only; navigation fallback to cached `/index.html`; bypasses `/api`, `/bff`, `/connect`, `/.well-known`, `/health`; `SKIP_WAITING` message; old `chiga-shell-*` cache cleanup on activate; `clients.claim()` |
| Static serving and origin policy | `src/Chiga.Core/ShellPolicy.cs`, `src/Chiga.Worker/Worker.cs` | ASSETS static binding with `run_worker_first: true`; shell fallback for extensionless client routes; 404 for missing files and owned paths; security headers on every non-101 response |

## Verdict

| Section / element | Frame | Shell / policy evidence | Verdict |
| --- | --- | --- | --- |
| Shell document and chrome | yes | `index.html` carries the title, manifest/icon links, `/app.css` and deferred `/app.js`; no inline script or style | present |
| Role rails and Setup disclosure | yes | owner/supervisor/QA/accountant/platform rails and the Setup disclosure (`Setup · 10`) render from `ROLES`; platform rail carries the six current items; pinned actions per frame 112; Playwright test 1 | present |
| Header status strip | yes | one condition at a time in frame 113 order, `role="status"`, operator-only `Reload`; Playwright test 1 | present |
| Rider phone shell | yes | three tabs `Today` / `Stops` / `Cash`, `aria-current`, offline chip, PIN/unlock and handset surfaces; Playwright rider specs | present |
| Shell state cards | yes | `Installable`, `Installed`, `Update available`, `Update required`, `Offline · other roles` cards and actions; Playwright tests 1–3 | present |
| Service worker and cache boundary | yes | static precache only, bypass paths, `SKIP_WAITING`, old cache cleanup; Playwright test 3 | present |
| Static serving and security policy | yes | `ShellPolicy` static serving, shell fallback, 404 non-HTML and origin headers; Playwright test 4 | present |
| Accessibility and motion | yes | WCAG AA token contrast, `h1` hierarchy, focus-visible outlines, keyboard focus restoration and `prefers-reduced-motion` guard; `a11y.spec.mjs` | present |

## Cache boundary

| Path | HTTP cache | Service worker |
| --- | --- | --- |
| `/`, client routes, `/index.html` | `no-cache, must-revalidate` | precached shell document; navigation fallback |
| `/app.js`, `/screens.js`, `/app.css` | `no-cache, must-revalidate` | precached |
| `/sw.js`, `/manifest.webmanifest` | `no-cache, must-revalidate` | `sw.js` bypassed; manifest precached |
| `/icons/*` | `public, max-age=31536000, immutable` | precached |
| `/api`, `/bff`, `/connect`, `/.well-known`, `/health` | `no-store` | bypassed; never cached; offline fetch fails |

`sw.js` precache list (9 entries): `/`, `/index.html`, `/app.js`,
`/screens.js`, `/app.css`, `/manifest.webmanifest`, `/icons/icon-192.png`,
`/icons/icon-512.png`, `/icons/apple-touch-icon.png`; cache name
`chiga-shell-v3`. No ledger, customer, auth or health response is ever written
to Cache Storage; no ledger data is embedded in the shell.

## Security policy

Every response on the app origin (shell, assets, API and 404s) carries:

- `Content-Security-Policy: default-src 'self'; script-src 'self'; style-src
  'self' 'unsafe-inline'; img-src 'self' data: blob:; font-src 'self';
  connect-src 'self'; worker-src 'self'; manifest-src 'self'; object-src 'none';
  base-uri 'self'; form-action 'self'; frame-ancestors 'none'`
- `X-Content-Type-Options: nosniff`
- `Referrer-Policy: no-referrer`
- `X-Frame-Options: DENY`
- `Permissions-Policy: geolocation=(), microphone=()`
- `Strict-Transport-Security: max-age=31536000; includeSubDomains` on HTTPS only

Responses returned by the Durable Object stub and Static Assets binding have
immutable Fetch headers; `Worker.WithOriginHeaders` copies them into a mutable
`CfHeaders` (preserving individual `Set-Cookie` values), strips hop-by-hop
headers, drops stale `ETag`/`Last-Modified` validators on mutable shell assets so
a service-worker update sees new bytes, applies the origin headers and returns
a streaming response. WebSocket `101` upgrade responses are returned untouched.

## Verification

```sh
dotnet build Chiga.slnx
dotnet test tests/Chiga.Tests/Chiga.Tests.csproj   # 33 passed
node scripts/smoke-tenant-do.mjs                    # SMOKE PASS
node scripts/smoke-access.mjs                       # SMOKE PASS
node scripts/run-pwa-tests.mjs                      # 4 Playwright tests passed
python3 scripts/copy-audit.py                       # 26 state words · 14 refusal literals · 0 findings
python3 scripts/design-gate.py                      # DESIGN GATE PASS — 243 identities
```

Playwright (`tests/e2e/specs/pwa-shell.spec.mjs`, Chrome channel, headless):

1. **Shell rail, install prompt and update prompt** — owner rail and Setup
   disclosure (`Setup · 10`, 15 closed / 25 open items, active inside stays open);
   pinned actions for owner/supervisor/QA/accountant; rider phone tabs and
   offline chip; `beforeinstallprompt` captured and prevented, `Install` calls
   `prompt()` once; changed `sw.js` produces `Update available` without
   auto-reload; `chiga:update-required` outranks it; operator `Reload` activates
   the waiting worker and clears the condition; zero console/page errors.
2. **Installed display mode** — standalone `matchMedia` shows `Installed` /
   `Installed · home screen` and no header strip.
3. **Offline cold start and cache audit** — online fetches of `/api`, `/health`,
   `/bff`, `/.well-known` and `/connect` put nothing in Cache Storage; all cache
   entries are in the static allowlist; offline reload and a fresh offline
   navigation to `/?cold-start=1` render the shell with `Offline · other roles` /
   `Connection required`; API/auth/health fetches fail offline and remain
   uncached; coming online removes the offline strip and surfaces `Installable`.
4. **Manifest and origin policy** — persistent Chrome profile reports
   `Page.getAppManifest` errors `[]` and `Page.getInstallabilityErrors` `[]`;
   manifest fields/icons match; `/`, `/login`, `/sw.js`, `/manifest.webmanifest`,
   `/app.js`, `/icons/icon-192.png`, `/health`, `/api/...` carry the origin
   headers and cache policy; `/api/unknown`, `/bff/user`,
   `/.well-known/openid-configuration` and `/connect/authorize` answer 404, not
   the shell HTML, with the same headers; `/missing.js` answers 404 not HTML.

**Missing:** rider outbox/sync states of frame 59 land in W5. The
tenant-bound sign-in screen (frame 58), setup wizard (frames 71–74) and
API-backed rail screens are delivered by the product UI slice (W6-06,
`CHIGA-D-071`). **Invented:** none.

## W6-05 accessibility closure

- Axe (WCAG 2.1 A/AA + best practice) reports **0 violations** on all six shell
  roles (`owner`, `supervisor`, `qa`, `accountant`, `platform`, `rider`), owner
  with Setup expanded, the installable/offline/update-required strips, and the
  rider PIN setup, handset, sale sheet, skip sheet, sync paused, stop conflict,
  device revoked and PIN unlock states (`tests/e2e/specs/a11y.spec.mjs`, 7
  tests).
- Contrast: `--fg #0a0a0a`, `--muted #f5f5f5` and `--muted-fg #52525b` now match
  the design tokens; `--muted-fg` on `--muted` is 7.0:1 (was 4.39:1); the design
  build carries the matching WCAG AA token identity.
- Keyboard: `h1` on phone header and rider trip title; `aria-current` on the
  pinned action; focus restored after rail selection, Setup expansion and phone
  tab selection; rider sheets receive focus, keep Tab inside, close on `Escape`
  and return focus to the invoking stop action; inputs share the 2px
  `:focus-visible` outline.
- Reduced motion: `prefers-reduced-motion: reduce` forces
  `animation: none`, `transition: none` and `scroll-behavior: auto` (proved by
  computed-style test).
- Platform rail: the shell now carries the six items the frame and
  `NAV.platform` draw — `Tenants`, `Tenant health`, `Alerts`, `Health`,
  `Telemetry`, `Backup`.
- Copy: `python3 scripts/copy-audit.py` holds; no operator copy changed in the
  shell.
