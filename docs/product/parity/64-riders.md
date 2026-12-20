# 64 Riders · roster — parity with `64 Riders · roster` (frame 3078)

**Frames:** `64 Riders · roster` (frame 3078; `designs/renders/64.png`)

**Project:** Chiga · **Slice:** W1-04 · **Scope:** design-slice plus the rider
roster, optional login link and retirement contract. W0-04 delivered the
generic PWA shell; the interactive roster screen lands with the configuration
UI slice.

**Frame evidence:** per-frame `design.audit` + `design.assert --failOn high` on
id 3078 — score 100, 0 findings; PNG `designs/renders/64.png` (2896 × 2912,
scale 2) re-exported and inspected 2026-12-17.
**Source:** `designs/build.py` → `build.json` → `figcraft-cli run --out
designs/nsuosika.figcraft`; page `01 Owner`.
**Worker evidence:** `GET`/`POST /api/v1/tenants/:tenant/dispatch/riders`,
`GET`/`PUT /api/v1/tenants/:tenant/dispatch/riders/:code`,
`PUT /api/v1/tenants/:tenant/dispatch/riders/:code/account` and
`POST /api/v1/tenants/:tenant/dispatch/riders/:code/active` in
`src/Chiga.Worker/TenantDurableObject.cs` → `src/Chiga.Core/RiderStore.cs`;
smoke `node scripts/smoke-dispatch.mjs`; unit tests `DispatchMastersTests`;
copy audit `python3 scripts/copy-audit.py`.

## Frame sections and labels

| Section | Frame's own words |
| --- | --- |
| Page head | `Riders` · `Rider roster · custody and account` · `As of 18:40 · 2 active` |
| Table columns | `Code`, `Name`, `Phone`, `Account`, `Trips`, `Open variance`, `Active` |
| Table rows | `R-MUS` · `Musah Abdulai` · `0244 000 001` · `musah@nsuosika.local` · `12` · `0.00` · `Active`; `R-KOF` · `Kofi Ansah` · `0244 000 002` · `—` · `9` · `85.00` · `Active` |
| Table foot | `2 riders` · `21` · `85.00` · `2 active` |
| Actions | `Hire`, `Correct`, `Link`, `Retire` |
| Rule note | `A rider is a person, not a login · one account carries one rider` |

## Verdict

| Section / row / field | Frame | Worker contract | Verdict |
| --- | --- | --- | --- |
| Page head and active count | yes | `RiderListResponse` returns `items`, `total`, `trips`, `openVarianceMinor`, `active`; `active` counts `active = 1` | present |
| `Code` / `Name` / `Phone` | yes | `code` required, upper-cased, max 24, unique case-insensitively; `name` required max 160; `phone` optional max 32 | present |
| `Account` | yes | `accountLogin` is optional; when present it must exist in `access_users.login` (case-insensitive) and one account carries at most one rider; `null` renders as `—` | present (join, not a login copy) |
| `Trips` | yes | counted from `dispatch_trip_snapshots.rider_code`; W3-01 `POST /dispatch/load-outs` writes the trip snapshot | present (contract) |
| `Open variance` | yes | `openVarianceMinor` sums the signed variance from settlement reads (W3/W4); zero when no trip carries a variance, never an invented figure | present (contract) |
| `Active` | yes | `active` boolean; retired riders keep their row with `inactiveReason` and no account | present |
| `Hire` action | yes | `POST /dispatch/riders` with `code`, `name`, `phone`, optional `accountLogin`; returns `201 RiderResponse` | present (contract); UI deferred |
| `Correct` action | yes | `PUT /dispatch/riders/:code` corrects `name` and `phone`; `code` is immutable; no delete endpoint exists | present |
| `Link` action | yes | `PUT /dispatch/riders/:code/account` links or clears the account; account must exist in access users and not be held by another rider; an inactive rider cannot link an account | present |
| `Retire` action | yes | `POST /dispatch/riders/:code/active` with `{ active: false, reason }`; reason required (max 240), clears `accountLogin`; `{ active: true }` reactivates and clears the reason | present |
| One-account rule note | yes | `EnsureAccountAvailable` checks `access_users` existence and `dispatch_riders.account_login` uniqueness; tested for unknown account (404), taken account (409) and inactive link (422) | present |
| `Rider is a person` rule | yes | riders are created without an account and can be corrected or retired without one; account is an optional link to the access user | present |
| Permissions, CSRF and refusals | yes | reads need `Dispatch.LoadOut.Read`, writes need `Dispatch.Riders.Write` + `X-CSRF-Token`; anonymous `401 Session · signed out`; missing CSRF `403 Access · not permitted`; malformed body `400 Rider · unreadable`; refusals `Rider · code required`, `code too long`, `code exists` (409), `name required`, `name too long`, `phone too long`, `account too long`, `account not found` (404), `account taken` (409), `inactive`, `reason required`, `reason too long`, `already active`, `already inactive` (422), `not found` (404) | present |

- **Missing:** the interactive roster screen and dialogs are deferred;
  `Open variance` is a settlement/ledger fact (W3/W4); the frame's `As of
  18:40` chip is UI rendering.
- **Invented:** none. The account is a reference to an existing access user,
  not a second password store; `inactiveReason` is the retirement record;
  no variance or trip figure is fabricated.

## Rework this forced

- `RiderStore` separates the person from the login: `Create` accepts a null
  account, `LinkAccount` checks existence and uniqueness against
  `access_users`, retirement requires a reason and clears the account, and
  reactivation clears the reason. One account cannot be linked to two riders.
- `RiderStore.List` computes `trips` from `dispatch_trip_snapshots` and returns
  `openVarianceMinor = 0` until settlement defines it, so the footer total is
  real arithmetic over the rows rather than a hardcoded number.
- W1-04 added the W1-04 design verification identities (362 total), including
  all seven rider columns, both rows, footer counts, four actions and the
  one-account rule note; frame geometry and text did not change and `64.png`
  was re-exported at scale 2 and inspected 2026-12-17.
