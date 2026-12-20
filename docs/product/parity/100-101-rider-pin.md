# Rider · PIN unlock and PIN setup — parity with `100 Rider · PIN unlock` (frame 10414) and `101 Rider · PIN setup` (frame 10446)

**Frames:** `100 Rider · PIN unlock` (frame 10414; `designs/renders/100-rider-pin-unlock.png`) · `101 Rider · PIN setup` (frame 10446; `designs/renders/101-rider-pin-setup.png`)

**Project:** Chiga · **Slice:** W5-01 · **Frames:** `100 Rider · PIN unlock` and
`101 Rider · PIN setup` on page `05 Rider` (400 × 588 and 400 × 676; scale-2
renders `100-rider-pin-unlock.png` 800 × 1176 and `101-rider-pin-setup.png`
800 × 1352).
**Frame evidence:** frames audited, measured and overlap-checked in the W5-01
design gate; exported at scale 2 and inspected 2026-12-18.
**Surface:** `src/Chiga.Worker/public/app.js` rider vault block (`riderCreateVault`,
`riderUnwrapVault`, `riderSeal`, `riderUnseal`, `riderAttemptUnlock`,
`riderSetupPin`, `riderWipeHandset`, `renderRiderSetup`, `renderRiderUnlock`);
CSS `.rider-pin-*` in `src/Chiga.Worker/public/app.css`.

## Frame sections and labels

| Frame | Frame's own words |
| --- | --- |
| `100` header | `Ashaiman Pure Water` · `Musah Ibrahim · GT-4521-24` · `Locked · 3 events queued` |
| `100` body | `Enter PIN` · `6 digits · unlocks the cached trip offline` · six boxes · `PIN · 4 attempts left` · `Unlock` · `Forgot PIN · sign in` · `Five wrong tries clear this handset's cache` · `PIN · this handset only` |
| `100` foot | `Last synced · 12:20` · `3 events queued · trip in transit` |
| `101` header | `Ashaiman Pure Water` · `Musah Ibrahim · GT-4521-24` · `Signed in · PIN not set` |
| `101` body | `Set PIN` · `6 digits · unlocks this handset offline` · `New PIN` + six boxes · `Confirm PIN` + six boxes · `PIN · does not match` · `Set PIN and unlock` · `Cancel` · `6 digits minimum · 8 recommended` · `Forgotten PIN · clear this handset and sign in again` |
| `101` foot | `PIN stays on this phone · no PIN hash is stored` |

## Verdict

| Section / field / action / state | Frame | Code | Verdict |
| --- | --- | --- | --- |
| Shop name and rider identity at the gate | `Ashaiman Pure Water` / `Musah Ibrahim · GT-4521-24` | sealed `meta.shopLabel` / `meta.riderLabel` hydrated on reload; setup captures them from the fetched today payload | present |
| Unlock chip `Locked · {n} events queued` | `Locked · 3 events queued` | `${queueCount} events queued` read from sealed IndexedDB records before unlock | present |
| Unlock heading and subtitle | `Enter PIN` / `6 digits · unlocks the cached trip offline` | same words | present |
| Six drawn PIN boxes | six bordered boxes, one bullet per entered digit | six `.rider-pin-box` spans driven by one hidden `input[type=password][inputmode=numeric]` with `aria-label` and bullet fill | present |
| Wrong-attempt state | `PIN · 4 attempts left` | `PIN · ${attemptsLeft} attempts left` under the boxes; starts at 5 and drops after each wrong PIN; concurrent unlock attempts are serialised by `riderState.unlocking` | present |
| `Unlock` | primary action | enabled at 6 digits; derives KEK and unwraps the DEK; successful unlock resets `failures` to 0 and mounts the cached trip | present |
| `Forgot PIN · sign in` | secondary action | `riderForgetPin` wipes the handset vault, cached trip, outbox and Cache Storage; the PWA returns to the signed-in shell (access sign-in UI is the UI slice) | present (reworked — wipe clears every local copy) |
| `Five wrong tries clear this handset's cache` / `PIN · this handset only` | notes | same words | present |
| Unlock foot `Last synced · {t}` / `{n} events queued · trip in transit` | `12:20` / `3 events queued` | device outbox stamp or `—` before first sync; queue count from sealed records | present |
| Setup chip `Signed in · PIN not set` | yes | same words when a signed-in rider has no vault | present |
| Setup heading/subtitle | `Set PIN` / `6 digits · unlocks this handset offline` | same words | present |
| `New PIN`, `Confirm PIN` labelled six-box fields | two labelled groups | two labelled groups, both required; non-digits stripped and length clamped to 6 | present |
| `PIN · does not match` | mismatch state | `PIN · does not match` when entries differ; a short PIN shows `PIN · 6 digits required` | present |
| `Set PIN and unlock` | primary action | derives PBKDF2-SHA256 KEK (600,000 iterations, 16-byte salt), generates a random AES-256 DEK, wraps it with AES-GCM-256 (12-byte IV, AAD `chiga.rider.dek`), seals the fetched trip, stores the meta row and unlocks | present |
| `Cancel` | secondary action | `riderForgetPin` clears any partial vault and returns to the shell | present |
| `6 digits minimum · 8 recommended` | note | same words; enforcement is exact six digits matching the drawn six boxes | present (divergence recorded — exact 6 enforced) |
| `Forgotten PIN · clear this handset and sign in again` | note | same words | present |
| Setup foot `PIN stays on this phone · no PIN hash is stored` | yes | meta stores only `version`, `salt`, `iterations`, `iv`, `wrapped`, `failures`, `label`, `shopLabel`, `riderLabel`; the PIN and any verifier/hash are never stored | present |
| Hidden-page lock | not drawn; security state | `visibilitychange` to `hidden` drops the DEK, cached trip and in-memory events and returns to the unlock gate, keeping the sealed queue count | present (added security state) |
| Offline cold launch | frame 100 is the offline gate | service-worker shell boots with no network, reads sealed meta and shows the unlock gate; unlock decrypts the cached trip with no network | present |
| Wrong-PIN wipe | five wrong tries clear cache | fifth failure clears `meta` and `records`, deletes all `Cache Storage` entries (including the shell cache) and resets to the signed-in shell | present |
| `PIN · 6 digits required` | not drawn | shown on short or non-numeric PINs; same `PIN ·` family as other gate states | present (extra state) |

## What the browser proves

`tests/e2e/specs/rider-handset.spec.mjs` (5-test PWA suite passes):

- Onboarding the rider handset with `?role=rider&tenant=adom-nsuo` fetches a
  today fixture, shows `Set PIN`, fills two matching six-digit entries (boxes
  show `•`), and stores `meta` with only `failures`, `iterations`, `iv`, `salt`
  and `wrapped` — no `pin` key and no `123456` in IndexedDB.
- The sealed trip record has only `id`, `iv`, `data`; plaintext customer names
  (`Sister Efua`) do not appear at rest.
- After the service worker takes control, a reload shows `Enter PIN` with the
  sealed shop/identity header and `Locked · 0 events queued`; the same works
  with the browser context set offline.
- After offline stop captures, a reload shows `Locked · 2 events queued`; the
  correct PIN decrypts the cached trip and outbox again.
- Five wrong six-digit PINs decrement `PIN · 4 attempts left` through the gate
  and the fifth clears IndexedDB `meta`/`records` and all Cache Storage names;
  no unlock gate remains.

## Divergences and deferred deliberately

- **Key wrapping.** The reference parity source (water ADR-228) names AES-KW
  wrapped DEKs and a 6–8 digit PIN range. Chiga wraps the random DEK with
  AES-GCM-256 under the PBKDF2-SHA256 KEK (12-byte random IV, AAD
  `chiga.rider.dek`, 600,000 iterations) and enforces exactly six digits to
  match the six drawn boxes and the frame's stated minimum. This is a deliberate
  local choice recorded in `decision-log.md` CHIGA-D-056.
- **Failure counter.** `failures` is stored in clear meta as a small integer so
  the gate can enforce the five-attempt wipe while locked; it is not a PIN
  verifier and cannot unlock anything. A wrong PIN is detected by AES-GCM
  authentication failure on the wrapped DEK.
- **Locked header identity.** Shop/rider labels are stored in the sealed-vault
  meta only to render the frame's locked header offline; the trip itself stays
  encrypted.
- **Forgot PIN / Cancel / wipe destination.** The PWA returns to the signed-in
  shell because the access sign-in screen is the UI slice; the action's
  security property (all local rider data cleared) is present and tested.
- Device revoke and server wipe acknowledgement (`104`) landed in W5-02; see
  `103-105-rider-sync-states.md`.

## Missing and invented

- **Missing:** none at the W5-01 scope; the interactive access sign-in screen remains the access UI slice.
- **Invented:** none. The AES-GCM key-wrapping and six-digit PIN are deliberate local choices recorded in CHIGA-D-056; no control beyond the frame is drawn.
