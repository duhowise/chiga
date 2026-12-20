# 106–109 Tenants — parity with `106 Tenants` (frame 14887), `107 Tenant · Ashaiman Pure Water` (frame 14671), `108 Tenant · Ashaiman Pure Water · suspended` (frame 14754) and `109 Edit tenant` (frame 14837)


**Project:** Chiga · **Slice:** W0-02 registry, W6-05 parity closure · **Scope:**
design-slice plus the host registry reads; the platform tenant administration
screen and its write routes remain the platform operations UI slice.

**Frames:** `106 Tenants` (frame 14887; `designs/renders/106.png`) · `107 Tenant · Ashaiman Pure Water` (frame 14671; `designs/renders/107.png`) · `108 Tenant · Ashaiman Pure Water · suspended` (frame 14754; `designs/renders/108.png`) · `109 Edit tenant` (frame 14837; `designs/renders/109.png`)


**Frame evidence:** per-frame `design.audit` + `design.assert --failOn high`
on ids 13623, 13407, 13490, 13573 — score 100, 0 findings; PNGs
`designs/renders/106.png` (2896 × 976), `107.png` (2432 × 1616),
`108.png` (2432 × 1616) and `109.png` (2432 × 1136) at scale 2; the three
detail/form frames were exported and inspected 2026-12-18 for this closure.
**Source:** `designs/build.py` → `build.json` → `figcraft-cli run --out
designs/nsuosika.figcraft`; page `07 Platform` / `06 Documents`.
**Worker evidence:** the `OPS` KV registry (`ops:tenant:<tenant>`) written on
onboarding is read by the cron fanout, the watchdog and
`GET /api/v1/ops/backup`, which projects registered tenants without a shop
session; `GET /api/v1/ops/health` confirms each registered DO is reachable.
The host registry keeps no shared shop ledger; the platform rail carries
`Tenants`, `Tenant health`, `Alerts`, `Health`, `Telemetry`, `Backup`.

## Frame sections and labels

| Frame | Frame's own words |
| --- | --- |
| `106 Tenants` | `Tenants` · `Platform registry · every shop on this installation` · chip `As of 15 Dec 2026 · 1 tenant`; search `Search name, shop code or domain`; filters `All 1`, `Active 1`, `Suspended 0`; columns `Tenant`, `Shop code`, `State`, `Custom domain`, `Contact email`, `Modified`; row `Ashaiman Pure Water` · `ashaiman` · `Active` · `—` · `—` · `15 Dec 2026`; foot `1 tenant` · `1 active`; note `Suspend refuses every shop sign-in · the registry stays readable` |
| `107 Tenant · Ashaiman Pure Water` | `Tenant · Ashaiman Pure Water` · `Platform registry · ashaiman · Active` · chip `Active · 3 events`; Tenant card fields `Trading name`, `Shop code`, `State`, `Contact email`, `Jurisdiction`, `Custom domain`, `Created`, `Last change`; Events columns `When`, `Action`, `Actor`, `Fields`, `Note` with `edited` / `reactivated` / `suspended` rows; actions `Edit tenant`, `Suspend tenant`; note `Append-only · every suspension, reactivation and edit is a row` |
| `108 Tenant · Ashaiman Pure Water · suspended` | Same detail with `State Suspended`, chip `Suspended · 3 events`, action `Reactivate tenant` |
| `109 Edit tenant` | `Edit tenant` · `Platform registry · ashaiman · draft` · chip `Draft · nothing posted`; banner `DRAFT` `On save · edited · customDomain`; Tenant card `Shop code ashaiman`, `State Active`; fields `Trading name`, `Contact email`, `Jurisdiction`, `Custom domain`, `Change note`; note `Shop code and state are not edited here · suspension is its own act`; actions `Save changes`, `Cancel` |

## Verdict

| Section / element | Frame | Worker / contract | Verdict |
| --- | --- | --- | --- |
| `106` head, rail, foot, note | yes | frame words in the design; platform rail matches `NAV.platform` and the PWA shell (six items) | present (design) |
| `106` registry table | yes | the `OPS` KV registry lists every onboarded shop (`ops:tenant:<tenant>`); `GET /api/v1/ops/backup` projects registered tenants; `Active` state and `As of` label are frame specification | present (contract: registry projection) |
| `106` search and filters | yes | search, `All`/`Active`/`Suspended` chips and the six columns are drawn in the frame; no separate search endpoint is invented in W6-05 | present (design) |
| `107`/`108` Tenant card | yes | tenant identity and lifecycle state are the registry fields; `Active`/`Suspended` are the frame state words | present (design) |
| `107`/`108` Events table | yes | the append-only revision history (`edited`, `reactivated`, `suspended`) is frame specification; no shop ledger row is read or written | present (design) |
| `107`/`108` actions | yes | `Edit tenant` → `109`; `Suspend tenant` ↔ `Reactivate tenant` between `107` and `108`; the note states suspension refuses every shop sign-in | present (design) |
| `109` draft banner and tenant card | yes | `DRAFT` / `On save · edited · customDomain` and the read-only `Shop code`/`State` are frame specification; `Shop code and state are not edited here · suspension is its own act` | present (design) |
| `109` fields and actions | yes | `Trading name`, `Contact email`, `Jurisdiction`, `Custom domain` and `Change note` are drawn as form controls; `Save changes` → `107`, `Cancel` → `107` | present (design) |

- **Missing:** none at the W6-05 design-and-registry scope; the interactive
  platform tenant administration screen and its write routes remain the
  platform operations UI slice. No shop ledger or user surface is exposed.
- **Invented:** none. No extra control, column or route is claimed; the
  registry is read from the existing `OPS` KV binding only.
- **Rework:** the three detail/form frames had no render or parity record; both
  were added and all four renders were inspected 2026-12-18. The PWA platform
  shell rail now carries the same six items as `106` and `NAV.platform`.
