# 10 Cash book — parity with `10 Cash book` (frame 6682)

**Frames:** `10 Cash book` (frame 6682; `designs/renders/10.png`)

**Project:** Chiga · **Slice:** W4-01 · **Scope:** design-slice plus the live
cash book read contract, fixture-seeded money movements and period
reconciliation states. Interactive controls are the UI slice.

**Frame evidence:** per-frame `design.audit` + `design.assert --failOn high` on
id 5372 (page `04 Accountant`); PNG `designs/renders/10.png` (2896 × 1968,
scale 2) exported and inspected 2026-12-17.
**Source:** `designs/build.py` → `build.json` → `figcraft-cli run --out
designs/nsuosika.figcraft`.
**Worker evidence:** `GET /api/v1/tenants/:tenant/cashbook?date=2026-12-01`
in `src/Chiga.Worker/TenantDurableObject.cs` → `src/Chiga.Core/CashBookStore.cs`;
fixture seed in `FixtureStore.Load`; smoke `node scripts/smoke-cashbook.mjs`;
tests `CashBookTests.Fixture_Seed_Ties_Cash_Book_To_Three_Accounts_And_5375`
and `CashBookTests.Paired_Transfer_Keeps_Total_Cash_And_Refuses_Locked_Period_And_Overlap`.

## Frame own words

| Section | Frame's own words |
| --- | --- |
| Head | `Cash book · 1 December 2026` · `1 December 2026 · 3 accounts` · `As of 18:40 · 3 accounts reconciled` |
| Table | Columns `Account` `Opening` `In` `Out` `Closing` `Confirmed` `Variance` `Reconciled by`; `Cash box` `0.00` `3,880.00` `0.00` `3,880.00` `3,879.00` `−1.00` `Comfort Boateng 18:45 · accepted Auntie Akos 18:46`; `MoMo · MTN 0244000001` `0.00` `1,495.00` `0.00` `1,495.00` `1,495.00` `0.00` `Comfort Boateng 18:20`; `Bank · GCB 0041` `0.00` `0.00` `0.00` `0.00` `0.00` `0.00` `Comfort Boateng 18:50`; foot `Total` `0.00` `5,375.00` `0.00` `5,375.00` |
| Movements card | `Today's movements · GH¢`: `RC-0301 · cash · Musah` `1,980.00` `T-1201-A`; `RC-0303 · cash · Kofi` `1,900.00` `T-1201-B`; `MM-4471 · MTN · Musah` `1,020.00` `T-1201-A`; `MM-4488 · MTN · Kofi` `475.00` `T-1201-B`; hairline; `Money in today` `5,375.00` |
| Wallet float card | `Wallet float`; `Float target` `200.00`; `Closing float` `1,495.00`; `Above target` `1,295.00`; `Float · above target`; hairline; `1 of 3 accounts counted` |
| Actions and footer | `Post payout` · `Sweep to bank` · `Reconcile wallet` · `Open account` · `Post movement`; `Wallets · one row each` |

## Verdict

| Section / field / action | Frame | Worker contract | Verdict |
| --- | --- | --- | --- |
| Title, subtitle, three account rows and totals | yes | `title`, `subtitle`, `accounts[]` with `accountLabel`, `openingMinor`, `inMinor`, `outMinor`, `closingMinor`, `confirmedMinor`, `varianceMinor`, `reconciledBy`, `status` and `totals` | present: fixture cash book returns `Cash box` / `MoMo · MTN 0244000001` / `Bank · GCB 0041`, 3 accounts, 5,375.00 in and closing |
| Confirmed and variance columns | yes | `confirmedMinor` and `varianceMinor` come from the locked reconciliation `observed_minor` / `difference_minor`; `reconciledBy` combines locker, time and `accepted {owner} {time}` when accepted | present: fixture day locks all three accounts; for the canonical fixture JSON `rec-02` counted = 388,000 so live cash confirmed is 3,880.00 / variance 0.00, while the frame's accepted −1.00 row is a supported reconciliation state proven by `RC-0006` (−12.00) in the smoke |
| Reconciled-by names and times | yes | `reconciledBy` derives actor and clock from the reconciliation lock/count timestamps; fixture `u-acct` maps to `Comfort Boateng` and `countedAt` 18:45 gives `Comfort Boateng 18:45` | present; the fixture JSON has no reconciliation timestamps for momo/bank so those rows show the actor without 18:20/18:50, and the header as-of derives the latest locked/counted time (`18:45` here) rather than the illustrative `18:40` |
| Today's movements and money in today | yes | `movements[]` sorted cash then momo then posted time, with `label`, `reference`, `amountMinor`, `postedAt`; `moneyInTodayMinor` sums positive deltas | present: `RC-0301`, `RC-0303`, `MM-4471`, `MM-4488` with references `T-1201-A`/`T-1201-B`, 5,375.00 |
| Wallet float card | yes | `float` carries `floatTargetMinor` 200.00, `closingFloatMinor` 1,495.00, `differenceMinor` 1,295.00, `stateLabel` `Float · above target`, `countedAccounts` 1 and `accountCount` 3 | present |
| Header status line | yes | `statusLine` derives `As of {HH:mm} · {n} accounts reconciled` when every account is locked | present with derived time `18:45`; time is a consequence of the data, not a stored caption |
| Tie-out checks | not drawn | `checks[]` carries per-account `Check · {label} {opening} + {in} − {out} = {closing}`, confirmed variance checks when present and the total identity | present (derived); no check card is invented on the screen |
| `Post payout` | yes | payout posting belongs to W4-03 payables/payouts | present (contract: payables payout route W4-03) |
| `Sweep to bank` | yes | opens `75 Post a transfer`; `POST /money/transfers` posts the paired legs | present via `75 Post a transfer` and `55 Transfer · TR-0001` |
| `Reconcile wallet` | yes | opens `110 Reconcile wallet · MTN 0244000001 · open`; locked/difference views are `47`/`78` | present |
| `Open account`, `Post movement` | yes | open `89 Open a money account` / `90 Post a money movement`; both write through `Cash.CashBook.Write` | present |
| `Wallets · one row each` | yes | API returns one row per `money_accounts` row; no duplicate wallet row is derived | present |
| Role, session and refusals | no separate frame | reads require `Cash.CashBook.Read`; anonymous `401 Session · signed out`; wrong role/CSRF `403 Access · not permitted`; invalid date `422 Cash book · date invalid` | present |

- **Missing (recorded, owning slice):** `Post payout` destination (W4-03);
  interactive form/navigation controls (UI slice).
- **Invented:** none. No second balance ledger and no synthetic account rows;
  all balances derive from `money_movements`.
- **Divergences recorded:** the frame's cash accepted −1.00 row is supported by
  the reconciliation/acceptance contract and proven with `RC-0006` on
  `MTN-02`, while the canonical fixture day reconciliation `rec-02` counts
  388,000 = ledger so the fixture shows 0.00; frame timestamps `18:20`,
  `18:40`, `18:50` are illustrative where the fixture supplies only `18:45`.
- **Rework this forced:** none in frame text/geometry; the fixture loader seeds
  the three accounts, four movements and three locked reconciliations
  idempotently, and the cashbook smoke proves the fixture snapshot plus live
  movement/transfer/reconciliation effects.
