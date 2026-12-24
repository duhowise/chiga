# Tenant and user administration — research and proposal

**Asked:** 2026-12-24, from the live platform **Tenants** screen (three shops
listed — no reset, no suspend action in the list, no first-login password set,
no way to invite users to a tenant).

**Status:** research + proposal. Nothing in this document is built.

## 1. What Chiga can do today

| Capability | Today | Where |
| --- | --- | --- |
| List / open a shop | Platform Tenants list and detail read the `ops:tenant:<tenant>` registry record (`CHIGA-D-151`) | `GET /api/v1/ops/tenants[/:tenant]` |
| Edit trading name / plan | Detail → **Edit tenant** | `PUT /api/v1/ops/tenants/:tenant` |
| Suspend / resume a shop | Exists, but only **inside the shop detail panel** (`Suspend tenant` form + reason; `Reactivate tenant`). The list has no row action, which is why the screen shows none. Suspension blocks every shop route (`403 Tenant · suspended`) except `/internal/*` and `/health`; no data is deleted. Since `CHIGA-D-152` the write is registry-first and reaches the shop through the queued `tenant.admin.sync` | `POST …/suspend`, `…/resume` |
| Refresh registry | Detail **Refresh tenant**, list **Refresh all** (`CHIGA-D-152`) | `POST …/refresh`, `…/refresh-all` |
| Cancel / close / delete / archive a shop | Nothing | — |
| **Reset a tenant** | Nothing (only `POST /ops/backup/:tenant/import` into an empty tenant and `POST /tenants/:tenant/restore` from inside the shop) | — |
| Shop users | Owner bootstrapped by setup; staff created in **Roles** with a password typed by the inviter; roles/grants/members; revoke sessions | `POST /api/v1/tenants/:tenant/access/users`, `…/users/:user/revoke` |
| Invite a user by email | Nothing | — |
| First-login password setup | Nothing — the inviter picks the password | — |
| Password reset | Self-service only: `Forgot password?` emails a code (`CHIGA-D-132/150`); no admin-triggered reset | `POST …/access/password/forgot` |
| Platform view of shop users | Nothing | — |

## 2. How world-class SaaS does it

### 2.1 Suspension is a reversible state; deletion is a separate decision

- **Azure Architecture Center — tenant lifecycle.** Keep the commercial
  subscription state separate from the technical tenant state; a payment
  problem maps to *active or restricted*, **suspended → deactivated** ("block
  new activity while preserving data according to your contract and retention
  policy"), canceled → deactivated or offboarding, expired retention →
  offboarded. "Don't immediately delete tenant data when a subscription is
  suspended or canceled … use a distinct deactivated state when you need to
  preserve data for reactivation, export, dispute resolution, or a retention
  period." Transitions must tolerate duplicate, delayed and out-of-order
  events; keep an audit trail and reconcile.
- **Google Workspace — suspend a user temporarily.** Suspension blocks access
  to the organisation's services, "data aren't deleted", "after suspending a
  user or guest, you can restore the account at any time" — and suspended
  accounts are still billed, so deletion is the cheaper path when the account
  is not coming back.
- **Slack — deactivate a member's account.** Owners and admins deactivate
  members (which roles may do so varies by plan); deactivated accounts can be
  **reactivated**; some apps are disabled while an account is deactivated.
- **GitHub — re-inviting a former member.** When someone who left within the
  last three months is invited again, the owner chooses *restore their
  privileges* or *start fresh*.

Common shape: a small state machine (active → suspended → closed), with
reason, actor and timestamp; sign-in blocked while data is kept; reactivation
at any time; export available; deletion/offboarding is deliberate and gated.

### 2.2 Invitations: an emailed single-use link, role fixed up-front, expiring, revocable

| Product | Mechanics |
| --- | --- |
| **GitHub** | Invite by username or email; an email invite can only be accepted by a **verified** email on the invitee's account; **expires after 7 days**; can edit or cancel before acceptance; expired invites can be retried or cancelled; rate limits (50 invitations per 24 h for a new organisation, 500 for older or paid). |
| **Stripe** | Add one or more email addresses, assign roles at invite time, **"Send invites"**; invites **expire after 10 days**; roles editable after acceptance; security history keeps team-member activity. |
| **Shopify** | Invite staff with a role; the invitee "receives an email invitation to complete the setup of their user account"; **expires in 7 days**; accept → create account (name, email, password) or sign in; remove and re-add to resend. |
| **WorkOS AuthKit** | Invitation = new user (or existing user) + organisation membership. States `pending / accepted / expired / revoked`; **only pending can be revoked** (`400 invite_not_pending`); accepting shortly after delivery **counts as email verification**; a new invitee has **no password until they set one at acceptance** ("authenticate with password returns `invalid_credentials` until a password is set"); use the email from the invitation, never an email sent by the client. |
| **Microsoft Entra B2B** | Invitation email with a **redemption URL**; the guest must redeem it; invitation state shows *Pending acceptance*; **Resend invitation** from the user's properties; privacy-consent step at first redemption. |

Common rules: one single-use link per invitation; 7–10 day expiry; a pending
list with resend and revoke; role chosen at invite time; the address comes
from the invitation; accepting the delivered link verifies the address.

### 2.3 First-login password: the invitee sets their own password

- **Shopify / WorkOS:** the invited user's account has no usable password until
  they accept and choose one.
- **Google Workspace:** adding a user can send a message with "a link to reset
  their password, which expires in 48 hours".
- **GitHub:** if the organisation requires 2FA, the invitee must enable it
  before accepting.
- **Microsoft 365 admin reset:** the admin generates (or types) a temporary
  password; "as of August 30, 2024, Microsoft will remove the ability to send
  user account details and passwords in email … print the account details to a
  PDF … share them securely"; self-service password reset is recommended over
  admin resets.
- **Microsoft Entra Temporary Access Pass:** a time-limited passcode (default
  lifetime 1 hour, configurable from 10 minutes to 30 days; single use or
  multiple sign-ins) to bootstrap passwordless sign-in or recover an account —
  the "temporary credential" pattern where an invitation link does not fit.

Takeaway: the invitation link **is** the first-login password setter. Nobody
chooses a password for someone else and no password is ever sent by email.
Where an admin-created user still exists, the account carries a
*must-change-password* flag settled before anything else after sign-in.

### 2.4 "Reset" is really three different operations

1. **Reset a sign-in** (credential recovery): admin-triggered reset link by
   email, or the user's own *Forgot password* flow; sessions revoked. (M365
   reset password; Google's 48-hour reset link; Chiga's `CHIGA-D-132/150`
   forgot flow.)
2. **Re-invite / reinstate a person** (GitHub's *restore privileges* vs *start
   fresh*).
3. **Reset / offboard the tenant** (destructive): Azure's *offboarded —
   remove data, resources, identities, access*. In a bookkeeping product this
   must sit behind an export, a typed confirmation and a second operator
   approval — not one button beside Suspend.

## 3. Proposed design for Chiga

### 3.1 User invitations (shop side)

- **Storage:** a new append-only `access_invites` table in the tenant DO (next
  migration, `0030`): `invite_no` (`INV-0001`…), `email` (normalised),
  `name`, `role` (a role bundle code), `token_hash` (SHA-256 of a 32-byte
  CSPRNG token), `invited_by`, `created_at`, `expires_at`, `state`
  (`pending` / `accepted` / `revoked` / `expired`), `accepted_at`, `user_id`.
  One pending invite per email; the raw token exists only in the link.
- **Routes (shop session + CSRF + `Identity.Users.Manage`):**
  `GET /api/v1/tenants/:tenant/access/invites`,
  `POST /api/v1/tenants/:tenant/access/invites` `{ name, email, role }`,
  `POST …/access/invites/:inviteNo/resend`,
  `POST …/access/invites/:inviteNo/revoke`.
- **Public acceptance routes:**
  `GET /api/v1/public/tenants/:tenant/invites/:token` — shop name, masked
  email, role, expiry (a peek so the page can render);
  `POST /api/v1/public/tenants/:tenant/invites/:token/accept`
  `{ name?, password }` — creates the user with the invitation's email (marked
  verified: the link was delivered to it), assigns the role, marks the invite
  accepted, signs the user in (session cookie + CSRF). Refusals:
  `404 Invite · not found` (uniform for an unknown token or tenant),
  `410 Invite · expired`, `409 Invite · accepted`, `409 Invite · revoked`.
- **Email:** `Chiga · Invite to <shop>` branded `AccessMail` (shop name, role,
  one link, expiry time; no password), sent with the existing `Mailer`
  delivery record.
- **PWA:** `/invite?tenant=…&token=…` (a `ShellPolicy` bypass, like `/passport`)
  renders *Join <shop>* with the read-only email/role, a name field, password
  + confirm, and posts the acceptance; the **Roles** screen keeps "Add user"
  for the legacy path and gains an **Invitations** panel (pending rows, Resend,
  Revoke).
- **Rules:** 7-day expiry; resend = new token and expiry; revoke only while
  pending; rate limit (e.g. 20 invitations an hour per shop); the email comes
  from the invitation; the invitee's password is validated by the same rules as
  `AccessStore.CreateUser`.

### 3.2 First-login password

- Invitation path: the invitee sets the password at acceptance, so there is no
  temporary password to force.
- Legacy admin-created users: add `must_change_password` to the user row;
  sign-in returns it; the PWA routes the user to a *Set your password* screen
  before any other screen and revokes the other sessions on success.

### 3.3 Platform actions (the operator's list)

- **Suspend from the list.** Add a row action (`Suspend` / `Reactivate`, with
  the same reason prompt) to the Tenants table and show reason / actor / since
  in the row; keep the detail panel. The write is already registry-first and
  queued (`CHIGA-D-152`).
- **Invite a user to a shop from the platform.** `POST
  /api/v1/ops/tenants/:tenant/invites` reuses the invite table with
  `invited_by` = the platform operator; role must be one of the shop's bundles.
  This gives the onboarding pipeline a "create the shop, invite the owner"
  path (BO-04).
- **Reset a shop user's sign-in.** `POST
  /api/v1/ops/tenants/:tenant/users/:login/password-reset` — the DO mints the
  same reset code as `RequestPasswordReset`, the Worker mails `Chiga · Reset
  password`. Refusals `User · not found`, `502 Mail · not sent`.
- **Reset tenant** — deliberately not one button:
  1. *Reset owner sign-in* — the email reset above; non-destructive.
  2. *Replace from backup* — the existing restore / import paths.
  3. *Wipe shop* (offboarding) — refuses without a fresh R2 backup; requires
     the shop code typed, a reason, and a second operator approval (BO-01);
     wipes the tenant DO's storage and its `ops:telemetry/<tenant>.json` key,
     marks the registry record closed (name kept for history), appends the
     platform audit row.

### 3.4 Security rules

- Token: 32 random bytes, base64url in the link, only its SHA-256 stored,
  constant-time compare, single use, 7 days, never logged.
- The address comes from the invitation; accepting it marks the email
  verified; nobody can sign in with a password before accepting.
- Resend / revoke pending only; refusals do not reveal account existence.
- Rate limits on invite creation and on token attempts; accepting revokes
  other pending invitations for the same email.
- No password in email; no inviter-chosen password for new users.
- Invites, resends, revocations, resets and wipes are appended to the audit
  trail (the shop's for shop-side acts, the platform ledger once BO-01 lands).

## 4. Suggested order

1. **Shop-side invitations + first-login password** — the invite table,
   routes, `/invite` page, `AccessMail.Invite`, Roles screen invitations panel
   (answers "invite new users to tenant" and "first time login to set a
   password").
2. **Platform actions** — list-row Suspend / Reactivate; platform invite of a
   shop user; platform reset of a shop user's sign-in; a backup-gated,
   re-authenticated, approved *Wipe shop* (the only honest meaning of "reset
   tenant" for a bookkeeping ledger).
3. **Back-office alignment** — shop lifecycle states (BO-02) and the platform
   audit ledger (BO-01) absorb the platform actions and the two-operator
   approval.

## 5. Sources (retrieved 2026-12-24)

- Azure Architecture Center — *Tenant life cycle considerations in multitenant solutions*: https://learn.microsoft.com/en-us/azure/architecture/guide/multitenant/considerations/tenant-lifecycle
- Microsoft 365 — *Reset passwords in Microsoft 365 for business*: https://learn.microsoft.com/en-us/microsoft-365/identity/reset-passwords
- Microsoft Entra External ID — *Add and manage users* (B2B invitations, redemption, resend): https://learn.microsoft.com/en-us/entra/external-id/add-users-administrator
- Microsoft Entra ID — *Temporary Access Pass*: https://learn.microsoft.com/en-us/entra/identity/authentication/howto-authentication-temporary-access-pass
- GitHub Docs — *Inviting users to join your organization*: https://docs.github.com/en/organizations/managing-membership-in-your-organization/inviting-users-to-join-your-organization
- Stripe Docs — *Start a team* (invites, roles, expiry): https://docs.stripe.com/get-started/account/teams
- Shopify Help — *Invite users* (staff accounts, role, 7-day invite): https://help.shopify.com/en/manual/your-account/users/invite-users
- WorkOS AuthKit — *Invitations*: https://workos.com/docs/authkit/invitations
- Google Workspace Help — *Suspend a user temporarily*: https://support.google.com/a/answer/33312
- Google Workspace Help — *Add an account for a new user* (48-hour reset link): https://support.google.com/a/answer/33310
- Slack Help — *Deactivate a member's account*: https://slack.com/help/articles/204475027-Deactivate-or-reactivate-a-member
