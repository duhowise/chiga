# 57 Roles · permission bundles — parity with `57 Roles · permission bundles` (frame 3780)

**Frames:** `57 Roles · permission bundles` (frame 3780; `designs/renders/57.png`)

**Project:** Chiga · **Slice:** W0-03 · **Scope:** design-slice plus the Worker
access contract. W0-04 delivers the generic PWA shell; the tenant-bound Roles
screen lands with the access UI slice.

**Frame evidence:** per-frame `design.audit` + `design.assert --failOn high` on
id 3780 — score 100, 0 findings; PNG `designs/renders/57.png` (2896 × 2992,
scale 2) inspected 2026-12-16.
**Source:** `designs/build.py` → `build.json` → `figcraft-cli run --out
designs/nsuosika.figcraft`; page `01 Owner`.
**Worker evidence:** `src/Chiga.Core/AccessCatalog.cs`,
`src/Chiga.Core/AccessStore.cs`, `src/Chiga.Worker/TenantDurableObject.cs`;
smoke `node scripts/smoke-access.mjs`; tests
`tests/Chiga.Tests/AccessStoreTests.cs`; copy audit
`python3 scripts/copy-audit.py`.

## Frame sections and labels

| Section | Frame's own words |
| --- | --- |
| Title | `Roles · permission bundles` |
| Chip / subtitle | `5 default · 1 custom` · `Default bundles · one custom bundle` |
| Create | `Create` · `Name` · `Description` · `Create` |
| Bundles | `Bundles` — `owner system · 53 grants · 1 member`; `supervisor system · 12 grants · 0 members`; `qa system · 3 grants · 0 members`; `accountant system · 12 grants · 0 members`; `rider system · 3 grants · 0 members`; `batch-reader custom · 1 grant · 0 members` |
| Permissions | `Permissions` — `Production · Runs · read`, `Production · Runs · write`, `Production · Runs · submit`, `Production · Batches · read`, `Production · Releases · manage` |
| Members | `Members` — `No member assigned` · `User` `Select` |
| Rail | `OWNER` `Auntie Akos` · rail groups `Money`, `Operations`, `Books`, `Setup`, `Staff` · `Roles` · `Not in this role · ledger reports · accountant` |

## Verdict

| Section / element | Frame | Worker contract | Verdict |
| --- | --- | --- | --- |
| `5 default · 1 custom` | yes | `GET .../access/roles` returns `defaultCount` (5 seeded system bundles) and `customCount` (0..n runtime bundles) | present (contract) |
| Default bundle order and counts | 53 / 12 / 3 / 12 / 3 | `AccessCatalog.DefaultRoles` seeds owner 53, supervisor 12, qa 3, accountant 12, rider 3; unit tests pin every count and smoke reads the same counts over HTTP | present |
| `system` vs `custom` | yes | `access_roles.is_system`; the five defaults seed once, a custom role is created with `is_system = 0` | present |
| `batch-reader` custom · 1 grant | sample | `POST .../access/roles` creates the role; `PUT .../roles/batch-reader/grants/Production.Batches.Read` gives 1 grant; smoke verifies the 5 default · 1 custom response | present (contract) |
| Permission labels | `Production · Runs · read` etc. | 75-permission catalog returns `name`, `label`, `group`; generated labels match the frame's words (unit test + smoke) | present |
| Grant editing | checkboxes shown only for held permissions | `PUT/DELETE .../roles/:role/grants/:permission` requires `Authorization.Grants.Manage` and the caller must already hold the permission; unheld grant returns `403 Access · not permitted`, unknown permission `400 Permission · not found` | present |
| Members | `No member assigned` · `User` `Select` | role view returns `members` and `memberCount`; `PUT/DELETE .../roles/:role/members/:user` requires `Identity.Roles.Manage`; empty members are an empty list | present (contract) |
| No member assigned state | yes | fixture: a newly created custom role has `members: []` and `memberCount: 0` | present |
| Narrowing a default | rail note | grants remain editable data; seeding checks role existence and never re-adds a removed grant on the next request (unit test) | present |
| `Permissions · hidden` | state word | a caller without `IdentityLocal.Roles.Read` gets `403 Access · not permitted`; the state card is declared in `09 States` | present (contract) |
| No endpoint branches on a role name | rule | access routes check permission strings only; role names are data (except the one-time bootstrap owner assignment) | present |
| UI screen / rail rendering | yes | deferred to the access UI and feature slices; W0-03 delivers the catalogs, bundles, grants and members contract, and W0-04 delivers the generic shell chrome | present (design): rail words in `111`–`113` and the PWA shell |

- **Missing:** none at W0-03 contract scope.
- **Invented:** none. The frame's `Auntie Akos` and selected `batch-reader`
  are design fixtures; the API returns all bundles and members.
- **Divergence kept:** the frame shows every bundle's grant/member counts in one
  list. W0-03's API returns counts for every role in one read
  (`AccessRolesResponse.roles[*].grantCount/memberCount`), so the access UI can
  render the frame's rows without an N+1 read. The count values still match the
  frame for the five defaults and the one custom bundle.
- **Rework:** none on the frame; the `Not permitted` state card was appended to
  `09 States` (frame 117).
