# 106–109 Tenants — parity with `106 Tenants` (frame 16325), `107 Tenant · Ashaiman Pure Water` (frame 16178), `108 Tenant · Ashaiman Pure Water · suspended` (frame 16237) and `109 Edit tenant` (frame 16287)

**Project:** Chiga · **Slice:** W0-02 registry, W6-05 parity closure, R-53
(go-live queue) · **Scope:** platform tenant administration — the registry
list, one tenant's detail and suspension record, and the edit form over
`/api/v1/ops/tenants/*`.

**Frames:** `106 Tenants` (frame 16325; `designs/renders/106.png`) · `107 Tenant · Ashaiman Pure Water` (frame 16178; `designs/renders/107.png`) · `108 Tenant · Ashaiman Pure Water · suspended` (frame 16237; `designs/renders/108.png`) · `109 Edit tenant` (frame 16287; `designs/renders/109.png`)

**Frame evidence:** per-frame `design.audit` + `design.assert --failOn high`
on ids 16325, 16178, 16237 and 16287 — score 100, 0 findings; PNGs
`designs/renders/106.png` (2896 × 1032), `107.png` (2432 × 1616),
`108.png` (2432 × 1224) and `109.png` (2432 × 1000) at scale 2; all four
renders were exported and inspected 2026-12-20.
**Source:** `designs/build.py` → `build.json` → `figcraft-cli run --out
designs/nsuosika.figcraft`; page `07 Platform` (`106`) and `06 Documents`
(`107`–`109`).
**Worker evidence:** `GET /api/v1/ops/tenants` (registry list),
`GET /api/v1/ops/tenants/:tenant`, `POST /api/v1/ops/tenants/:tenant/suspend`,
`POST /api/v1/ops/tenants/:tenant/resume` and
`PUT /api/v1/ops/tenants/:tenant` in `src/Chiga.Worker/Worker.cs` →
`PlatformTenantListAsync`, `PlatformTenantGetAsync` and
`PlatformTenantUpdateAsync` → the tenant Durable Object's
`HandlePlatformTenantAsync` → `TenantStore.GetAdmin` / `UpdateAdmin`
(`TenantAdminResponse`, `TenantAdminUpdateRequest` in `TenantDtos.cs`); the
suspension gate in `TenantDurableObject` refuses every non-internal shop
request with `403 Tenant · suspended`; unit coverage in
`tests/Chiga.Tests/SecurityTests.cs`
(`Tenant_Admin_Edits_And_Suspends_Without_Deleting_Data`) and workerd
coverage in `scripts/smoke-extensions.mjs`.
**UI evidence:** `tests/ui/screens-platform.test.mjs` — four jsdom tests over
the real `screens.js` (`renderPlatformTenants`, `openPlatformTenant`,
`openPlatformTenantEdit`): the registry with its chips and search, open detail
→ `Suspend tenant` with `{ reason: 'non-payment' }` → `Reactivate tenant`,
`Edit tenant` → `PUT { name, plan }` and cancel with no write, and a refused
suspension surfaced in the banner. `scripts/ui-contract.py` confirms the
`Tenants` rail item resolves to its renderer. Playwright was removed in
CHIGA-D-105, so no browser spec exists for this row.

## Frame sections and labels

| Frame | Frame's own words |
| --- | --- |
| `106 Tenants` | `Tenants` · `Platform registry · every shop on this installation` · chip `As of 15 Dec 2026 · 1 tenant`; search `Search name, shop code or plan`; filters `All 1`, `Active 1`, `Suspended 0`; columns `Tenant`, `Shop code`, `Plan`, `State`, `Modified`; row `Ashaiman Pure Water` · `ashaiman` · `standard` · `Active` · `15 Dec 2026`; foot `1 tenant` · `1 active`; note `Suspend refuses every shop sign-in · no tenant data is deleted` |
| `107 Tenant · Ashaiman Pure Water` | `Tenant · Ashaiman Pure Water` · `Platform registry · ashaiman · Active` · chip `Active · plan standard`; Tenant card `Trading name`, `Shop code`, `Plan`, `State`, `Last change`; Suspension card `Suspended reason` `—`, `Suspended at` `—`, `Suspended by` `—`; Suspend tenant card `Reason` `non-payment`, action `Suspend tenant`; action `Edit tenant`; note `Suspend refuses every shop sign-in · no tenant data is deleted` |
| `108 Tenant · Ashaiman Pure Water · suspended` | `Tenant · Ashaiman Pure Water` · `Platform registry · ashaiman · Suspended` · chip `Suspended · plan standard`; Tenant card `State Suspended`, `Last change 20 Dec 2026`; Suspension card `non-payment`, `20 Dec 2026`, `platform@nsuosika.local`; actions `Edit tenant`, `Reactivate tenant`; note `Suspended tenant · every shop request is refused until reactivated` |
| `109 Edit tenant` | `Edit tenant` · `Platform registry · ashaiman · draft` · chip `Draft · nothing posted`; banner `DRAFT` `On save · edited · name · plan`; Tenant card `Shop code ashaiman`, `State Active`; fields `Trading name`, `Plan`; note `Shop code and state are not edited here · suspension is its own act`; actions `Save changes`, `Cancel` |

## Verdict

| Section / element | Frame | Worker / contract | Verdict |
| --- | --- | --- | --- |
| `106` head, rail, foot, note | yes | shell header title is the rail label `Tenants`; the page subtitle is `Platform registry · every shop on this installation`; the platform rail carries `Tenants` first; the table footer counts the shown rows (`{n} tenant(s)`, `{n} active`, plus `{n} suspended` when any) and the panel note states the no-delete rule | present |
| `106` chip `As of 15 Dec 2026 · 1 tenant` | yes | `PlatformTenantListResponse.count` drives the `All {n}` chip and the footer; the list response carries no timestamp, so `As of` is the read moment rather than a stored field | present |
| `106` search and filters | yes | client-side over `GET /api/v1/ops/tenants`: search matches `name`, `tenant` (shop code) and `plan`; `All` / `Active` / `Suspended` filter on `suspended` | present |
| `106` registry table | yes | `PlatformTenantRow`: `name` (`Tenant`), `tenant` (`Shop code`), `plan` (`Plan`), `suspended` (`State` `Active` / `Suspended`), `updatedAt` (`Modified` through `dateLabel`); the `Tenant` cell is the drill-down trigger and opens the detail below the list | present |
| `107`/`108` Tenant card | yes | `TenantAdminResponse`: `name`, `tenant`, `plan`, `suspended`, `updatedAt`; the detail panel is titled `Tenant · {name}`, subtitled `Platform registry · {tenant} · {Active\|Suspended}`, chipped `{Active\|Suspended} · plan {plan}` | present |
| `107`/`108` Suspension card | yes | `suspendedReason`, `suspendedAt`, `suspendedBy` from `TenantAdminResponse`, shown as `—` while active (a resume leaves `suspendedBy` stamped, so an active tenant never shows a suspension record) | present |
| `107` `Suspend tenant` card | yes | `TenantAdminUpdateRequest.reason` on `POST /api/v1/ops/tenants/:tenant/suspend`; the worker sets `suspended` true and stamps `suspendedAt` and `suspendedBy` from the platform session login | present |
| `107`/`108` actions | yes | `Edit tenant` opens the edit form; `Suspend tenant` posts `/suspend` and re-reads the detail; `Reactivate tenant` posts `/resume` and re-reads the detail; `Close` returns to the refreshed registry | present |
| `109` draft banner, tenant card and fields | yes | the edit panel is `Edit tenant` / `Platform registry · {tenant} · draft` with chip `Draft · nothing posted`; `Shop code` and `State` are read-only; `Trading name` (`name`) and `Plan` (`plan`) are the two fields `PUT /api/v1/ops/tenants/:tenant` accepts | present |
| `109` actions | yes | `Save changes` sends `PUT { name, plan }` with the platform CSRF header and returns to the detail; `Cancel` returns without a write | present |
| Refusals | yes | `400 Tenant · required`, `404 Tenant · not found`, `401 Platform · signed out`, `400 Tenant · unreadable`, `422 Tenant · name invalid`, `422 Tenant · plan invalid`, `422 Tenant · reason too long`, `422 Tenant · actor required`, and `403 Tenant · suspended` on every suspended shop request; refusals render in the feedback banner | present |
| Empty states | yes | `No tenants match the search`; active tenants show `—` for the three suspension fields | present |
| Never delete | yes | suspension writes `tenant.suspended=1` and resume clears it; `SecurityTests` proves the `access_users` row count and the trading name survive suspend and resume, and no tenant route deletes rows | present |

- **Missing:** none at R-53 scope; the live screen draws every section, column,
  field and action on frames 106–109.
- **Invented:** none literal. The live screen derives the `All` / `Active` /
  `Suspended` counts from the tenant list, the footer counts from the shown
  rows, and `—` for every empty suspension field. The frame fixture is the
  seeded Ashaiman tenant (`Ashaiman Pure Water` / `ashaiman` / `standard`);
  the suspended frame shows `non-payment` by `platform@nsuosika.local`, the
  actor the worker stamps from the platform session login.
- **Deductions:** the `As of` chip has no stored timestamp, so the list shows
  the live counts instead; search and filters are client-side (the list route
  takes no query); an active tenant hides the residual `suspendedBy` left by a
  resume; `Tenants` used to render the backup overview, which now lives only
  under `Backup`.
- **Rework:** frames 106–109 were amended from the W0-02/W6-05 sketch to the
  real contract — `Contact email`, `Jurisdiction`, `Custom domain`, `Created`,
  the append-only `Events` table and the `Change note` field have no worker
  field or route, so they were removed; the cards now carry `Plan`,
  `Last change` and the suspension record (`Suspended reason`, `Suspended at`,
  `Suspended by`) that `TenantAdminResponse` returns. `107` gains the
  `Suspend tenant` card with the `Reason` field because suspension takes a
  reason (`TenantAdminUpdateRequest.Reason`); `109` edits `Trading name` and
  `Plan`. Heights moved 106 488 → 516 (`2896 × 1032`), 107 808 → 808
  (`2432 × 1616`), 108 808 → 612 (`2432 × 1224`) and 109 568 → 500
  (`2432 × 1000`); all four renders were re-exported and inspected
  2026-12-20, all 137 frames were re-audited, and 12 frame ids moved so the 7
  parity records citing them were re-synced by name. `SCREENS['Tenants']` now
  points at `renderPlatformTenants` instead of `renderPlatformBackup`
  (`Backup` keeps the backup overview); the rail count is unchanged (69 rail
  items, 50 `SCREENS` entries). `tests/ui/screens-platform.test.mjs` adds four
  jsdom tests (20 total).
