# Pricing guardrails · floors and overrides — parity with `Pricing guardrails · floors and overrides` (frame 2512)

**Frames:** `Pricing guardrails · floors and overrides` (frame 2512; `designs/renders/pricing-guardrails-floors-overrides.png`)

**Project:** Chiga · **Slice:** R-51 (go-live queue) · **Scope:** owner Setup
screen for price floors and ceilings per product, tier and scope, the override
requests that break a guardrail, and the decisions that approve or reject them.

**Frame evidence:** per-frame `design.audit` + `design.assert --failOn high` on
id 2512 — score 100, 0 findings; PNG
`designs/renders/pricing-guardrails-floors-overrides.png` (2896 × 3344, scale
2; frame 1448 × 1672) exported and inspected 2026-12-20 (three stats, the
guardrails table, the eleven-column overrides table, the two rule notes and the
three cards).
**Source:** `designs/build.py` → `build.json` → `figcraft-cli run --out
designs/nsuosika.figcraft`; page `01 Owner`; owner rail (Setup group).
**Worker evidence:** `GET/POST /api/v1/tenants/:tenant/pricing/guardrails`,
`GET/POST /api/v1/tenants/:tenant/pricing/overrides`,
`POST /api/v1/tenants/:tenant/pricing/overrides/:overrideNo/decide` in
`src/Chiga.Worker/Worker.cs` → `HandlePricingAsync` in
`src/Chiga.Worker/TenantDurableObject.cs` → `PricingGuardrailStore`; unit
coverage in `tests/Chiga.Tests/PricingGuardrailTests.cs`; UI in
`src/Chiga.Worker/public/screens.js` (`renderPricingGuardrails`) and the owner
`Setup` rail item in `src/Chiga.Worker/public/app.js` (`ROLES`).
**UI evidence:** `tests/e2e/specs/product-ui-actions.spec.mjs` test
`Pricing guardrails record a floor and ceiling and approve an override
requested by another actor` — records `GR-0001` for `SACHET-500` retail at the
association (10.00 floor, 15.00 ceiling), seeds `PO-0001` through a supervisor
session (9.00 against the 10.00 floor), approves it as the owner (`PD-0001`,
`Kojo Action`), reads the approved row and the cleared pending count, and
checks `409 Pricing · guardrail overlaps` plus the supervisor's refused
decision (`403 Access · not permitted`); the `409 Pricing · self approval`
refusal is asserted by `PricingGuardrailTests`.

## Frame sections and labels

| Section | Frame's own words |
| --- | --- |
| Title | `Pricing guardrails` |
| Subtitle | `Owner · price floors and ceilings · overrides · decisions` |
| Chip | `1 guardrail · 2 overrides` |
| Rail | Owner: Money `Overview`, `Approvals`, `Debtors`, `Cash book`, `Statement imports`, `Day close`, `Reports` · Operations `Production`, `Batches`, `Goods received`, `Load-out`, `Dispatch`, `Settlement` · Books `Statements`, `Stock`, `Rider variance` · Setup `Product lines`, `Price list`, `Pricing guardrails` (active), `Tax rates`, `Customers`, `Routes`, `Riders`, `Retention`, `Shop settings`, `Roles`, `Opening balances` · Staff `Payroll` · `Not in this role · ledger reports · accountant` |
| Stats | `Guardrails` `1` (`1 current · 0 scheduled · 0 expired`) · `Overrides` `2` (`1 approved · 1 rejected`) · `Pending` `0` (`waits for a second actor`) |
| Guardrails | Caption `Guardrails · price floors and ceilings`; columns `Guardrail`, `Product`, `Tier`, `Scope`, `Floor`, `Ceiling`, `From`, `To`, `Evidence`, `Status`; row `GR-0001 · SACHET-500 · retail · association · 10.00 · 15.00 · 1 Dec 2026 · 31 Dec 2026 · association circular 12 · Current`; footer `1 guardrail` · `1 current` |
| Overrides | Caption `Overrides · requests that break a guardrail`; columns `Override`, `Date`, `Customer`, `Product`, `Proposed`, `Floor`, `Ceiling`, `Reason`, `Status`, `Decision`, `By`; rows `PO-0001 · 10 Dec 2026 · Maame Serwaa Provisions · SACHET-500 · 9.00 · 10.00 · 15.00 · market day promotion · Approved · PD-0001 · Auntie Akos`, `PO-0002 · 10 Dec 2026 · Golden Spoon Chop Bar · SACHET-500 · 16.00 · 10.00 · 15.00 · premium stop · Rejected · PD-0002 · Auntie Akos`; footer `2 overrides` · `1 approved` |
| Floor rule | `A price below the floor or above the ceiling needs an override approved by another actor` |
| Self-approval rule | `Same-actor approval is refused — the requester can never decide their own override` |
| Record guardrail card | `Record guardrail`; fields `Product SKU`, `Customer tier`, `Scope`, `Floor · GH¢`, `Ceiling · GH¢`, `Effective from`, `Effective to`, `Evidence`; action `Record guardrail` |
| Request override card | `Request override`; fields `Business date`, `Customer code`, `Customer name`, `Product SKU`, `Customer tier`, `Scope`, `Proposed price · GH¢`, `Reason`, `Evidence`; action `Request override` |
| Decide override card | `Decide override`; fields `Override`, `Outcome`, `Note`; action `Decide override` |

## Verdict

| Section / column / state | Frame | Worker surface | Verdict |
| --- | --- | --- | --- |
| Title, subtitle | yes | shell header title is the rail label `Pricing guardrails`; the screen subtitle line is `Pricing guardrails · floors and overrides` | present |
| Chip `1 guardrail · 2 overrides` | yes | `PricingGuardrailListResponse.total` and `PriceOverrideListResponse.total` | present |
| Rail item | yes | `Pricing guardrails` is the third owner `Setup` item, after `Price list` (`ROLES` in `app.js`, `NAV["owner"]` in `designs/build.py`); the disclosure reads `Setup · 11`; withheld note unchanged | present |
| `Guardrails` stat | yes | `PricingGuardrailListResponse.total` with note `{n} current · {n} scheduled · {n} expired` counted from `items[].status` | present |
| `Overrides` stat | yes | `PriceOverrideListResponse.total` with note `{n} approved · {n} rejected` counted from `items[].status` | present |
| `Pending` stat | yes | `PriceOverrideListResponse.pending` with the fixed note `waits for a second actor` (the `Pricing · self approval` rule) | present |
| Guardrails — `Guardrail`, `Product`, `Tier`, `Scope` | yes | `guardrailNo` (`GR-0001`), `productSku`, `customerTier`, `scope` | present |
| Guardrails — `Floor`, `Ceiling` | yes | `floorMinor`, `ceilingMinor` through `plainMoney` | present |
| Guardrails — `From`, `To` | yes | `effectiveFrom` through `dateLabel`; `effectiveTo` through `dateLabel`, `—` when open-ended | present |
| Guardrails — `Evidence`, `Status` | yes | `evidence`; `status` `current` / `scheduled` / `expired` rendered `Current` / `Scheduled` / `Expired`; footer `{n} guardrail(s)` and `{n} current` from `list.current` | present |
| Overrides — `Override`, `Date`, `Customer`, `Product` | yes | `overrideNo` (`PO-0001`), `businessDate` through `dateLabel`, `customerName` (falls back to `customerCode`), `productSku` | present |
| Overrides — `Proposed`, `Floor`, `Ceiling` | yes | `proposedPriceMinor`, `floorMinor`, `ceilingMinor` through `plainMoney` | present |
| Overrides — `Reason`, `Status` | yes | `reason`; `status` `pending` / `approved` / `rejected` rendered `Pending` / `Approved` / `Rejected`; footer `{n} override(s)` and `{n} approved` | present |
| Overrides — `Decision`, `By` | yes | `decisionNo` (`PD-0001`, `PD-0002`; `—` while pending), `decidedBy` (`Auntie Akos`; `—` while pending) | present |
| Floor rule | yes | `PricingGuardrailStore.AllowPrice` refuses a price outside the floor/ceiling with `422 Pricing · override approval required`, and `RequestOverride` refuses a price inside the guardrail with `422 Pricing · within guardrail` | present |
| Self-approval rule | yes | `DecideOverride` refuses the requester with `409 Pricing · self approval`; `PricingGuardrailTests` asserts the refusal before `Auntie Akos` approves `PO-0001` as `PD-0001` | present |
| `Record guardrail` card | yes | `PricingGuardrailCreateRequest`: `productSku`, `customerTier`, `scope`, `floorMinor` (`Floor · GH¢`), `ceilingMinor` (`Ceiling · GH¢`), `effectiveFrom`, `effectiveTo`, `evidence` → `POST /pricing/guardrails` | present |
| `Request override` card | yes | `PriceOverrideCreateRequest`: `businessDate`, `customerCode`, `customerName`, `productSku`, `customerTier`, `scope`, `proposedPriceMinor` (`Proposed price · GH¢`), `reason`, `evidence` → `POST /pricing/overrides` | present |
| `Decide override` card | yes | `PriceOverrideDecisionRequest`: `overrideNo` from the override list, `outcome` `Approved` / `Rejected` → `approved` / `rejected`, `note` → `POST /pricing/overrides/:overrideNo/decide` | present |
| Refusals | yes | `Pricing · unreadable` (400), `Pricing · guardrail invalid` (422), `Pricing · window invalid` (422), `Pricing · guardrail overlaps` (409), `Pricing · price required` (422), `Pricing · within guardrail` (422), `Pricing · override pending` (409), `Pricing · outcome invalid` (422), `Pricing · override not found` (404), `Pricing · already decided` (409), `Pricing · self approval` (409) plus the field refusals (`product required`, `tier required`, `scope required`, `effective from invalid`, `effective to invalid`, `evidence required`, `date invalid`, `customer required`, `customer name required`, `reason required`); all render in the feedback banner | present |
| Empty states | yes | `No guardrails`, `No overrides`, `—` decision and `—` decided-by while pending; the `Decide override` card renders only while a pending override exists | present |
| Permissions and CSRF | yes | `Configuration.PriceLists.Read` on both GETs, `Configuration.PriceLists.Write` on the guardrail card, `Dispatch.LoadOut.Write` on the request card, `Dispatch.CreditOverride.Decide` on the decide card, and the `X-CSRF-Token` header on mutations; each card renders only with its grant | present |

- **Missing:** none at R-51 scope; the live screen draws every section, column,
  field and action on frame 2512.
- **Invented:** none literal. Three live states are derived from the contract
  rather than drawn on the frame: the empty register (`0` counts,
  `No guardrails`, `No overrides`, `—` decision), the plural footer labels
  (`{n} guardrail(s)`, `{n} override(s)`), and the `To` `—` for an
  open-ended guardrail. The frame fixture is the end state of
  `PricingGuardrailTests`: `GR-0001`, `PO-0001` approved as `PD-0001` and
  `PO-0002` rejected as `PD-0002`, both decided by `Auntie Akos`.
- **Deductions:** the guardrail `Status` is the store's as-of word (`current` /
  `scheduled` / `expired`) computed against the screen's business date; the
  `Pending` note is the same-actor rule, not a count. The owner role holds
  `Configuration.PriceLists.Read`/`Write` and `Dispatch.CreditOverride.Decide`
  but not `Dispatch.LoadOut.Write`, so the `Request override` card renders only
  for a session that holds the load-out write (a supervisor or a custom
  bundle); the owner sees the two cards the owner role holds and the Playwright
  flow seeds the pending override through a supervisor session, the way the
  load-out screen would.

## Rework this forced

- Adding `Pricing guardrails` to the owner `Setup` group moves the owner rail
  one row: the fourteen owner screen frames whose height was rail-driven grew
  1456 → 1496 (`01`, `02`, `13`, `21`, `31`, `32`, `33`, `42`, `48`, `57`,
  `60`, `64`, `65`, `Statement imports`), `00 Roles and navigation` grew
  1224 → 1252, and all fifteen renders were re-exported (`2896 × 2992`,
  `2432 × 2504`) plus the new frame (`2896 × 3344`). All 136 frames were
  re-audited and the 120 parity records citing frame ids were re-synced to the
  shifted ids (134 of 135 frame ids moved).
- The shell records follow the rail: the Setup disclosure reads `Setup · 11`,
  `111-shell-rail-setup-collapsed.md` lists the eleven items and the 28-item
  expanded rail, and `pwa-shell.md` reads `17 closed / 28 open items`.
- The screen sits on the owner rail because both guardrail routes check
  `Configuration.PriceLists.Read` / `Write` and the decision route checks
  `Dispatch.CreditOverride.Decide`, which only the owner role seed holds; the
  frame is inserted after `screen_price_list` in the build order, matching its
  rail rank 18 on `01 Owner`.
