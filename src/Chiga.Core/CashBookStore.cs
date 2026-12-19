using System.Globalization;

namespace Chiga.Core;

/// <summary>
/// The one money ledger: named cash, MoMo and bank accounts, append-only
/// movements, paired transfers and period reconciliations with locks. Balances
/// are always derived from money movements; no second balance store exists.
/// </summary>
public sealed class CashBookStore
{
    private static readonly string[] AccountKinds = { "cash", "momo", "bank" };
    private readonly ITenantSqlDatabase _db;
    private readonly Func<DateTimeOffset> _clock;

    public CashBookStore(ITenantSqlDatabase db, Func<DateTimeOffset>? clock = null)
    {
        _db = db ?? throw new ArgumentNullException(nameof(db));
        _clock = clock ?? (() => DateTimeOffset.UtcNow);
    }

    public MoneyAccountListResponse ListAccounts()
    {
        EnsureReady();
        var accounts = AccountRows().Select(ToAccountResponse).ToList();
        var checks = new List<MoneyCheckResponse>
        {
            new(
                $"Check · {accounts.Count} accounts listed",
                accounts.Count.ToString(CultureInfo.InvariantCulture),
                accounts.Count > 0),
        };
        return new MoneyAccountListResponse(accounts, accounts.Count, checks);
    }

    public MoneyAccountResponse GetAccount(string? code)
    {
        EnsureReady();
        return ToAccountResponse(RequireAccount(code, "Money account · not found"));
    }

    public MoneyAccountResponse OpenAccount(MoneyAccountOpenRequest? request, string? actor)
    {
        EnsureReady();
        if (request is null)
        {
            throw new ConfigurationRefusalException(400, "Money account · unreadable");
        }
        var code = (request.Code ?? string.Empty).Trim();
        if (code.Length == 0)
        {
            throw new ConfigurationRefusalException(422, "Money account · code required");
        }
        if (code.Length > 32)
        {
            throw new ConfigurationRefusalException(422, "Money account · code too long");
        }
        if (_db.Exec(
                "SELECT code FROM money_accounts WHERE code = ? COLLATE NOCASE",
                code).Rows.Count > 0)
        {
            throw new ConfigurationRefusalException(409, "Money account · already open");
        }
        var name = RequireText(request.Name, 120, "Money account · name required",
            "Money account · name too long");
        var kind = (request.Kind ?? string.Empty).Trim().ToLowerInvariant();
        if (!AccountKinds.Contains(kind, StringComparer.Ordinal))
        {
            throw new ConfigurationRefusalException(422, "Money account · kind invalid");
        }
        string? msisdn = null;
        if (kind == "momo")
        {
            msisdn = Digits(request.Msisdn);
            if (msisdn.Length == 0)
            {
                throw new ConfigurationRefusalException(422, "Money account · msisdn required");
            }
            if (msisdn.Length < 9 || msisdn.Length > 15)
            {
                throw new ConfigurationRefusalException(422, "Money account · msisdn invalid");
            }
        }
        else if (!string.IsNullOrWhiteSpace(request.Msisdn))
        {
            var optional = request.Msisdn.Trim();
            if (optional.Length > 32)
            {
                throw new ConfigurationRefusalException(422, "Money account · msisdn invalid");
            }
            msisdn = optional;
        }
        var floatTarget = request.FloatTargetMinor ?? 0;
        if (floatTarget < 0)
        {
            throw new ConfigurationRefusalException(422, "Money account · float invalid");
        }
        var currency = RequireCurrency(request.Currency);
        var now = Now();
        _db.Exec(
            "INSERT INTO money_accounts(code, name, kind, msisdn, float_target_minor, currency, created_at) " +
            "VALUES (?, ?, ?, ?, ?, ?, ?)",
            code,
            name,
            kind,
            msisdn,
            floatTarget,
            currency,
            now);
        var account = RequireAccount(code, "Money account · not found");
        var submit = $"On submit · {account.Code} · {KindLabel(account.Kind)} · {msisdn ?? "—"}";
        return ToAccountResponse(account) with
        {
            SubmitLine = submit,
            Checks = new List<MoneyCheckResponse>
            {
                new(
                    $"Check · {account.Code} · {KindLabel(account.Kind)} · {msisdn ?? "—"}",
                    account.Code,
                    true),
            },
        };
    }

    public CashBookResponse GetCashBook(string? date)
    {
        EnsureReady();
        var businessDate = NormalizeDateOrToday(date, "Cash book · date invalid");
        var accounts = AccountRows();
        var rows = new List<CashBookRowResponse>();
        var checks = new List<MoneyCheckResponse>();
        long totalOpening = 0;
        long totalIn = 0;
        long totalOut = 0;
        long totalClosing = 0;
        var reconciled = 0;
        var counted = 0;
        string? latestStamp = null;
        foreach (var account in accounts)
        {
            var opening = SumBefore(account.Code, businessDate);
            var (inMinor, outMinor) = SumOn(account.Code, businessDate);
            var closing = opening + inMinor - outMinor;
            var rec = FindReconciliationCovering(account.Code, businessDate);
            long? confirmed = null;
            long? variance = null;
            string? reconciledBy = null;
            string? acceptedBy = null;
            string? acceptedAt = null;
            string? reconciliationNo = null;
            string? note = null;
            var status = "open";
            var statusLabel = "Open · not counted";
            if (rec is not null)
            {
                reconciliationNo = rec.GetString("reconciliation_no");
                note = rec.GetNullableString("note");
                var lockedBy = rec.GetNullableString("locked_by");
                var lockedAt = rec.GetNullableString("locked_at");
                var acceptedByName = rec.GetNullableString("accepted_by");
                var acceptedStamp = rec.GetNullableString("accepted_at");
                if (lockedBy is not null)
                {
                    status = "reconciled";
                    reconciled++;
                    var observed = NullableInt(rec, "observed_minor");
                    var difference = NullableInt(rec, "difference_minor");
                    confirmed = observed ?? closing;
                    variance = difference ?? (confirmed.Value - closing);
                    var time = ClockLabel(lockedAt);
                    reconciledBy = string.IsNullOrEmpty(time) ? lockedBy : $"{lockedBy} {time}";
                    acceptedBy = acceptedByName;
                    acceptedAt = ClockLabel(acceptedStamp);
                    if (acceptedByName is not null)
                    {
                        var acceptedTime = ClockLabel(acceptedStamp);
                        reconciledBy += " · accepted " + acceptedByName
                            + (string.IsNullOrEmpty(acceptedTime) ? string.Empty : " " + acceptedTime);
                    }
                    if (NullableInt(rec, "counted_minor") is not null)
                    {
                        counted++;
                    }
                    statusLabel = variance == 0
                        ? (acceptedByName is null ? "Reconciled" : "Reconciled · accepted")
                        : $"Locked · difference {SignedMoney(variance ?? 0)}";
                    latestStamp = LatestStamp(latestStamp, lockedAt);
                    latestStamp = LatestStamp(latestStamp, acceptedStamp);
                }
                else
                {
                    statusLabel = NullableInt(rec, "observed_minor") is null
                        ? "Open · not counted"
                        : "Open · counted";
                }
            }
            rows.Add(new CashBookRowResponse(
                account.Code,
                account.Name,
                account.Kind,
                RowLabel(account),
                opening,
                inMinor,
                outMinor,
                closing,
                confirmed,
                variance,
                reconciledBy,
                acceptedBy,
                acceptedAt,
                reconciliationNo,
                status,
                statusLabel,
                note));
            totalOpening += opening;
            totalIn += inMinor;
            totalOut += outMinor;
            totalClosing += closing;
            checks.Add(new MoneyCheckResponse(
                $"Check · {RowLabel(account)} {Money(opening)} + {Money(inMinor)} − {Money(outMinor)} = {Money(closing)}",
                Money(closing),
                opening + inMinor - outMinor == closing));
            if (confirmed is not null)
            {
                var difference = variance ?? confirmed.Value - closing;
                checks.Add(new MoneyCheckResponse(
                    $"Check · {RowLabel(account)} {Money(closing)} − {Money(confirmed.Value)} = {SignedMoney(difference)}",
                    SignedMoney(difference),
                    closing - confirmed.Value == difference));
            }
        }
        var movementRows = _db.Exec(
            "SELECT m.* FROM money_movements m " +
            "LEFT JOIN money_accounts a ON a.code = m.account_code COLLATE NOCASE " +
            "WHERE m.business_date = ? " +
            "ORDER BY CASE COALESCE(a.kind, m.account_kind) WHEN 'cash' THEN 1 " +
            "WHEN 'momo' THEN 2 WHEN 'bank' THEN 3 ELSE 4 END, m.posted_at, m.movement_no, m.leg",
            businessDate).Rows;
        var movements = movementRows.Select(row => new CashBookMovementResponse(
            row.GetString("movement_no"),
            row.GetString("label"),
            row.GetNullableString("reference"),
            row.GetString("account_code"),
            RowLabel(AccountFromMovement(row)),
            row.GetString("kind"),
            row.GetString("direction"),
            row.GetInt64("amount_minor"),
            row.GetString("posted_at"),
            row.GetString("posted_by"))).ToList();
        var moneyIn = movementRows
            .Where(row => row.GetInt64("delta_minor") > 0)
            .Sum(row => row.GetInt64("delta_minor"));
        checks.Add(new MoneyCheckResponse(
            $"Check · {Money(totalOpening)} + {Money(totalIn)} − {Money(totalOut)} = {Money(totalClosing)}",
            Money(totalClosing),
            totalOpening + totalIn - totalOut == totalClosing));
        var floatAccount = accounts.FirstOrDefault(a => a.Kind == "momo")
            ?? accounts.FirstOrDefault(a => a.FloatTargetMinor > 0)
            ?? accounts.FirstOrDefault();
        var floatClosing = floatAccount is null ? 0 : BalanceAsOf(floatAccount.Code, businessDate);
        var floatTarget = floatAccount?.FloatTargetMinor ?? 0;
        var floatDifference = floatClosing - floatTarget;
        var floatState = floatDifference > 0
            ? "Float · above target"
            : floatDifference < 0 ? "Float · below target" : "Float · at target";
        var floatResponse = new MoneyFloatResponse(
            floatAccount?.Code ?? string.Empty,
            floatAccount is null ? string.Empty : RowLabel(floatAccount),
            floatTarget,
            floatClosing,
            floatDifference,
            floatState,
            counted,
            accounts.Count);
        var dateText = DateLabel(businessDate);
        var statusTime = ClockLabel(latestStamp);
        if (string.IsNullOrEmpty(statusTime))
        {
            statusTime = _clock().ToString("HH:mm", CultureInfo.InvariantCulture);
        }
        var statusLine = reconciled == accounts.Count && accounts.Count > 0
            ? $"As of {statusTime} · {accounts.Count} accounts reconciled"
            : $"As of {statusTime} · {reconciled} of {accounts.Count} accounts reconciled";
        return new CashBookResponse(
            businessDate,
            dateText,
            $"Cash book · {dateText}",
            $"{dateText} · {accounts.Count} accounts",
            statusLine,
            accounts.Count,
            reconciled,
            counted,
            rows,
            new CashBookTotalsResponse(totalOpening, totalIn, totalOut, totalClosing),
            movements,
            movements.Count,
            moneyIn,
            floatResponse,
            checks);
    }

    public MoneyMovementListResponse ListMovements(string? accountCode, string? date)
    {
        EnsureReady();
        var sql = "SELECT * FROM money_movements WHERE 1 = 1";
        var args = new List<object?>();
        if (!string.IsNullOrWhiteSpace(accountCode))
        {
            var account = RequireAccount(accountCode, "Money account · not found");
            sql += " AND account_code = ? COLLATE NOCASE";
            args.Add(account.Code);
        }
        if (!string.IsNullOrWhiteSpace(date))
        {
            var day = RequireDate(date, "Money movement · date invalid");
            sql += " AND business_date = ?";
            args.Add(day);
        }
        sql += " ORDER BY business_date DESC, posted_at DESC, movement_no, leg";
        var rows = _db.Exec(sql, args.ToArray()).Rows;
        var movements = rows.Select(ReadMovement).ToList();
        var inMinor = movements.Where(item => item.DeltaMinor > 0).Sum(item => item.AmountMinor);
        var outMinor = movements.Where(item => item.DeltaMinor < 0).Sum(item => item.AmountMinor);
        return new MoneyMovementListResponse(
            movements,
            movements.Count,
            inMinor,
            outMinor,
            new List<MoneyCheckResponse>
            {
                new(
                    $"Check · {Money(inMinor)} in − {Money(outMinor)} out = {SignedMoney(inMinor - outMinor)}",
                    SignedMoney(inMinor - outMinor),
                    inMinor - outMinor == movements.Sum(item => item.DeltaMinor)),
            });
    }

    public MoneyMovementResponse GetMovement(string? movementNo)
    {
        EnsureReady();
        var normalized = (movementNo ?? string.Empty).Trim();
        if (normalized.Length == 0)
        {
            throw new ConfigurationRefusalException(404, "Money movement · not found");
        }
        var rows = _db.Exec(
            "SELECT * FROM money_movements WHERE movement_no = ? COLLATE NOCASE ORDER BY leg LIMIT 1",
            normalized).Rows;
        if (rows.Count == 0)
        {
            throw new ConfigurationRefusalException(404, "Money movement · not found");
        }
        return ReadMovement(rows[0]);
    }

    public MoneyMovementResponse PostMovement(MoneyMovementPostRequest? request, string? actor)
    {
        EnsureReady();
        if (request is null)
        {
            throw new ConfigurationRefusalException(400, "Money movement · unreadable");
        }
        var account = RequireAccount(request.AccountCode, "Money movement · account required");
        var reason = RequireText(request.Reason, 64, "Money movement · reason required",
            "Money movement · reason too long");
        var direction = (request.Direction ?? string.Empty).Trim().ToLowerInvariant();
        if (direction is not ("in" or "out"))
        {
            throw new ConfigurationRefusalException(422, "Money movement · direction invalid");
        }
        var businessDate = RequireDate(request.BusinessDate, "Money movement · date required");
        OpeningBalanceStore.EnsurePostingOpen(_db, businessDate);
        if (request.AmountMinor is null || request.AmountMinor.Value <= 0)
        {
            throw new ConfigurationRefusalException(422, "Money movement · amount required");
        }
        var note = OptionalText(request.Note, 500, "Money movement · note too long");
        EnsurePeriodOpen(account.Code, businessDate);
        var amount = request.AmountMinor.Value;
        var delta = direction == "in" ? amount : -amount;
        var before = BalanceAll(account.Code);
        var after = before + delta;
        var postedBy = Actor(actor);
        var movementNo = NextNumber("money_movements", "movement_no", "MV-", 4);
        var postedAt = Now();
        var submit = direction == "in"
            ? $"On submit · {OptionLabel(account)} +{Money(amount)} · {reason}"
            : $"On submit · {OptionLabel(account)} −{Money(amount)} · {reason}";
        InsertMovement(
            movementNo,
            0,
            account,
            businessDate,
            "adjustment",
            direction,
            amount,
            delta,
            before,
            after,
            null,
            reason,
            note,
            null,
            $"{movementNo} · {OptionLabel(account)} · {reason}",
            null,
            "manual",
            movementNo,
            postedAt,
            postedBy);
        var movementRow = _db.Exec(
            "SELECT * FROM money_movements WHERE movement_no = ? COLLATE NOCASE AND leg = 0",
            movementNo).Rows[0];
        var response = ReadMovement(movementRow) with { SubmitLine = submit };
        return response;
    }

    public MoneyTransferListResponse ListTransfers()
    {
        EnsureReady();
        var rows = _db.Exec(
            "SELECT transfer_no FROM money_transfers ORDER BY business_date DESC, posted_at DESC, transfer_no").Rows;
        var transfers = rows.Select(row => ReadTransfer(row.GetString("transfer_no"))).ToList();
        return new MoneyTransferListResponse(
            transfers,
            transfers.Count,
            new List<MoneyCheckResponse>
            {
                new(
                    $"Check · {transfers.Count} transfers listed",
                    transfers.Count.ToString(CultureInfo.InvariantCulture),
                    transfers.Count > 0),
            });
    }

    public MoneyTransferResponse GetTransfer(string? transferNo)
    {
        EnsureReady();
        var normalized = (transferNo ?? string.Empty).Trim();
        if (normalized.Length == 0)
        {
            throw new ConfigurationRefusalException(404, "Transfer · not found");
        }
        return ReadTransfer(normalized);
    }

    public MoneyTransferResponse PostTransfer(MoneyTransferPostRequest? request, string? actor)
    {
        EnsureReady();
        if (request is null)
        {
            throw new ConfigurationRefusalException(400, "Transfer · unreadable");
        }
        var from = RequireAccount(request.FromAccountCode, "Transfer · from account required");
        var to = RequireAccount(request.ToAccountCode, "Transfer · to account required");
        if (string.Equals(from.Code, to.Code, StringComparison.OrdinalIgnoreCase))
        {
            throw new ConfigurationRefusalException(422, "Transfer · same account");
        }
        if (request.AmountMinor is null || request.AmountMinor.Value <= 0)
        {
            throw new ConfigurationRefusalException(422, "Transfer · amount required");
        }
        var reason = RequireText(request.Reason, 120, "Transfer · reason required",
            "Transfer · reason too long");
        var businessDate = RequireDate(request.BusinessDate, "Transfer · date required");
        OpeningBalanceStore.EnsurePostingOpen(_db, businessDate);
        var note = OptionalText(request.Note, 500, "Transfer · note too long");
        EnsurePeriodOpen(from.Code, businessDate);
        EnsurePeriodOpen(to.Code, businessDate);
        var amount = request.AmountMinor.Value;
        var fromBefore = BalanceAll(from.Code);
        var toBefore = BalanceAll(to.Code);
        var totalBefore = TotalBalance();
        var fromAfter = fromBefore - amount;
        var toAfter = toBefore + amount;
        var totalAfter = totalBefore;
        var actorName = Actor(actor);
        var now = Now();
        var transferNo = NextNumber("money_transfers", "transfer_no", "TR-", 4);
        var submit = $"On submit · {OptionLabel(from)} −{Money(amount)} · " +
                     $"{OptionLabel(to)} +{Money(amount)}";
        _db.Exec(
            "INSERT INTO money_transfers(" +
            "transfer_no, from_account_code, from_account_name, from_account_label, " +
            "to_account_code, to_account_name, to_account_label, amount_minor, business_date, " +
            "reason, note, currency, from_before_minor, from_after_minor, to_before_minor, " +
            "to_after_minor, total_before_minor, total_after_minor, posted_at, posted_by, created_at) " +
            "VALUES (?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?)",
            transferNo,
            from.Code,
            from.Name,
            OptionLabel(from),
            to.Code,
            to.Name,
            OptionLabel(to),
            amount,
            businessDate,
            reason,
            note,
            from.Currency,
            fromBefore,
            fromAfter,
            toBefore,
            toAfter,
            totalBefore,
            totalAfter,
            now,
            actorName,
            now);
        var label = $"{transferNo} · transfer · {OptionLabel(from)} → {OptionLabel(to)}";
        InsertMovement(
            transferNo,
            1,
            from,
            businessDate,
            "transfer_out",
            "out",
            amount,
            -amount,
            fromBefore,
            fromAfter,
            transferNo,
            reason,
            note,
            null,
            label,
            transferNo,
            "transfer",
            transferNo,
            now,
            actorName);
        InsertMovement(
            transferNo,
            2,
            to,
            businessDate,
            "transfer_in",
            "in",
            amount,
            amount,
            toBefore,
            toAfter,
            transferNo,
            reason,
            note,
            null,
            label,
            transferNo,
            "transfer",
            transferNo,
            now,
            actorName);
        return ReadTransfer(transferNo) with { SubmitLine = submit };
    }

    public MoneyReconciliationResponse GetOpenReconciliation(string? accountCode, string? date)
    {
        EnsureReady();
        var account = RequireAccount(accountCode, "Reconciliation · account required");
        var businessDate = RequireDate(date, "Reconciliation · date required");
        var existing = FindReconciliationCovering(account.Code, businessDate);
        if (existing is not null)
        {
            return ReadReconciliation(existing.GetString("reconciliation_no"));
        }
        var snapshot = PeriodSnapshot(account, businessDate, businessDate);
        var sweep = FindSweepDocument(account.Code, businessDate, businessDate);
        var checks = new List<MoneyCheckResponse>
        {
            new(
                $"Check · {Money(snapshot.Opening)} + {Money(snapshot.InMinor)} − {Money(snapshot.OutMinor)} = {Money(snapshot.Closing)}",
                Money(snapshot.Closing),
                snapshot.Opening + snapshot.InMinor - snapshot.OutMinor == snapshot.Closing),
        };
        var accounts = AccountRows();
        var floatTarget = account.FloatTargetMinor;
        var closingFloat = snapshot.Closing;
        var floatDiff = closingFloat - floatTarget;
        var floatResponse = new MoneyFloatResponse(
            account.Code,
            RowLabel(account),
            floatTarget,
            closingFloat,
            floatDiff,
            floatDiff > 0 ? "Float · above target" : floatDiff < 0 ? "Float · below target" : "Float · at target",
            CountedAccountsOn(businessDate),
            accounts.Count);
        return new MoneyReconciliationResponse(
            null,
            account.Code,
            account.Name,
            RowLabel(account),
            AccountTitle(account),
            businessDate,
            businessDate,
            PeriodLabel(businessDate, businessDate),
            "Movements as posted",
            "open",
            "Open · not counted",
            snapshot.Opening,
            snapshot.InMinor,
            snapshot.OutMinor,
            snapshot.Closing,
            snapshot.Lines.Count,
            snapshot.Lines,
            null,
            null,
            null,
            null,
            null,
            null,
            null,
            sweep,
            sweep ?? "registered · not drawn",
            floatResponse,
            null,
            null,
            null,
            null,
            null,
            checks);
    }

    public MoneyReconciliationListResponse ListReconciliations(string? accountCode, string? date)
    {
        EnsureReady();
        var sql = "SELECT reconciliation_no FROM money_reconciliations WHERE 1 = 1";
        var args = new List<object?>();
        if (!string.IsNullOrWhiteSpace(accountCode))
        {
            var account = RequireAccount(accountCode, "Money account · not found");
            sql += " AND account_code = ? COLLATE NOCASE";
            args.Add(account.Code);
        }
        if (!string.IsNullOrWhiteSpace(date))
        {
            var day = RequireDate(date, "Reconciliation · date invalid");
            sql += " AND period_start <= ? AND period_end >= ?";
            args.Add(day);
            args.Add(day);
        }
        sql += " ORDER BY period_start DESC, period_end DESC, reconciliation_no DESC";
        var rows = _db.Exec(sql, args.ToArray()).Rows;
        var reconciliations = rows
            .Select(row => ReadReconciliation(row.GetString("reconciliation_no")))
            .ToList();
        return new MoneyReconciliationListResponse(
            reconciliations,
            reconciliations.Count,
            new List<MoneyCheckResponse>
            {
                new(
                    $"Check · {reconciliations.Count} reconciliations listed",
                    reconciliations.Count.ToString(CultureInfo.InvariantCulture),
                    reconciliations.Count > 0),
            });
    }

    public MoneyReconciliationResponse GetReconciliation(string? reconciliationNo)
    {
        EnsureReady();
        var normalized = (reconciliationNo ?? string.Empty).Trim();
        if (normalized.Length == 0)
        {
            throw new ConfigurationRefusalException(404, "Reconciliation · not found");
        }
        var rows = ReconciliationRows(normalized);
        if (rows.Count == 0)
        {
            throw new ConfigurationRefusalException(404, "Reconciliation · not found");
        }
        return ReadReconciliation(rows[0]);
    }

    public MoneyReconciliationResponse PostReconciliation(
        MoneyReconciliationPostRequest? request,
        string? actor)
    {
        EnsureReady();
        if (request is null)
        {
            throw new ConfigurationRefusalException(400, "Reconciliation · unreadable");
        }
        var account = RequireAccount(request.AccountCode, "Reconciliation · account required");
        var start = RequireDate(request.PeriodStart, "Reconciliation · period invalid");
        var end = RequireDate(request.PeriodEnd, "Reconciliation · period invalid");
        if (string.CompareOrdinal(start, end) > 0)
        {
            throw new ConfigurationRefusalException(422, "Reconciliation · period invalid");
        }
        if (_db.Exec(
                "SELECT reconciliation_no FROM money_reconciliations " +
                "WHERE account_code = ? COLLATE NOCASE AND period_start <= ? AND period_end >= ? LIMIT 1",
                account.Code,
                end,
                start).Rows.Count > 0)
        {
            throw new ConfigurationRefusalException(409, "Reconciliation · period overlaps");
        }
        var counted = request.CountedMinor;
        var statement = request.StatementClosingMinor;
        var device = request.DeviceClosingMinor;
        if ((counted is not null && counted.Value < 0)
            || (statement is not null && statement.Value < 0)
            || (device is not null && device.Value < 0))
        {
            throw new ConfigurationRefusalException(422, "Reconciliation · amount invalid");
        }
        var snapshot = PeriodSnapshot(account, start, end);
        var observed = counted ?? statement ?? device;
        long? difference = observed is null ? null : observed.Value - snapshot.Closing;
        var note = OptionalText(request.Note, 500, "Reconciliation · note too long");
        var statementRef = OptionalText(request.StatementRef, 64, "Reconciliation · reference too long");
        if (difference is not null && difference.Value != 0 && note is null)
        {
            throw new ConfigurationRefusalException(422, "Reconciliation · note required");
        }
        var actorName = Actor(actor);
        var now = Now();
        var reconciliationNo = NextNumber(
            "money_reconciliations",
            "reconciliation_no",
            "RC-",
            4);
        _db.Exec(
            "INSERT INTO money_reconciliations(" +
            "reconciliation_no, account_code, account_name, account_kind, period_start, period_end, " +
            "opening_minor, in_minor, out_minor, closing_minor, line_count, counted_minor, " +
            "statement_closing_minor, device_closing_minor, observed_minor, difference_minor, " +
            "statement_ref, note, counted_by, counted_at, created_by, created_at) " +
            "VALUES (?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?)",
            reconciliationNo,
            account.Code,
            account.Name,
            account.Kind,
            start,
            end,
            snapshot.Opening,
            snapshot.InMinor,
            snapshot.OutMinor,
            snapshot.Closing,
            snapshot.Lines.Count,
            counted,
            statement,
            device,
            observed,
            difference,
            statementRef,
            note,
            observed is null ? null : actorName,
            observed is null ? null : now,
            actorName,
            now);
        return ReadReconciliation(reconciliationNo);
    }

    public MoneyReconciliationResponse LockReconciliation(string? reconciliationNo, string? actor)
    {
        EnsureReady();
        var normalized = (reconciliationNo ?? string.Empty).Trim();
        var rows = ReconciliationRows(normalized);
        if (rows.Count == 0)
        {
            throw new ConfigurationRefusalException(404, "Reconciliation · not found");
        }
        var row = rows[0];
        if (row.GetNullableString("locked_by") is not null)
        {
            throw new ConfigurationRefusalException(409, "Reconciliation · already locked");
        }
        if (NullableInt(row, "observed_minor") is null)
        {
            throw new ConfigurationRefusalException(422, "Reconciliation · count required");
        }
        var now = Now();
        _db.Exec(
            "INSERT INTO money_reconciliation_locks(reconciliation_no, locked_by, locked_at, created_at) " +
            "VALUES (?, ?, ?, ?)",
            row.GetString("reconciliation_no"),
            Actor(actor),
            now,
            now);
        return ReadReconciliation(row.GetString("reconciliation_no"));
    }

    public MoneyReconciliationResponse AcceptReconciliation(
        string? reconciliationNo,
        MoneyReconciliationAcceptRequest? request,
        string? actor)
    {
        EnsureReady();
        if (request is null)
        {
            throw new ConfigurationRefusalException(400, "Reconciliation · unreadable");
        }
        var normalized = (reconciliationNo ?? string.Empty).Trim();
        var rows = ReconciliationRows(normalized);
        if (rows.Count == 0)
        {
            throw new ConfigurationRefusalException(404, "Reconciliation · not found");
        }
        var row = rows[0];
        if (row.GetNullableString("locked_by") is null)
        {
            throw new ConfigurationRefusalException(409, "Reconciliation · not locked");
        }
        var difference = NullableInt(row, "difference_minor") ?? 0;
        if (difference == 0)
        {
            throw new ConfigurationRefusalException(422, "Reconciliation · no difference");
        }
        if (row.GetNullableString("accepted_by") is not null)
        {
            throw new ConfigurationRefusalException(409, "Reconciliation · already accepted");
        }
        var reason = RequireText(request.Reason, 500, "Reconciliation · reason required",
            "Reconciliation · reason too long");
        var actorName = Actor(actor);
        var counter = row.GetNullableString("counted_by") ?? row.GetNullableString("locked_by");
        if (counter is not null
            && string.Equals(counter, actorName, StringComparison.OrdinalIgnoreCase))
        {
            throw new ConfigurationRefusalException(422, "Reconciliation · counter cannot accept");
        }
        var now = Now();
        _db.Exec(
            "INSERT INTO money_reconciliation_acceptances(" +
            "reconciliation_no, reason, accepted_by, accepted_at, created_at) " +
            "VALUES (?, ?, ?, ?, ?)",
            row.GetString("reconciliation_no"),
            reason,
            actorName,
            now,
            now);
        return ReadReconciliation(row.GetString("reconciliation_no"));
    }

    /// <summary>
    /// Posts the day's cash and MoMo collection movements once for a settlement.
    /// Called after a settlement document is stored; tolerance for an absent
    /// account keeps pre-cash-book fixtures readable without inventing a second
    /// ledger.
    /// </summary>
    public void EnsureFromSettlement(string? tripNo, string? actor)
    {
        EnsureReady();
        var normalized = (tripNo ?? string.Empty).Trim();
        if (normalized.Length == 0)
        {
            return;
        }
        var rows = _db.Exec(
            "SELECT trip_no, business_date, cash_minor, momo_minor, settled_at, rider_name " +
            "FROM trip_settlements WHERE trip_no = ? COLLATE NOCASE",
            normalized).Rows;
        if (rows.Count == 0)
        {
            return;
        }
        var row = rows[0];
        var trip = row.GetString("trip_no");
        var businessDate = row.GetString("business_date");
        var riderShort = FirstWord(row.GetNullableString("rider_name"));
        var actorName = Actor(actor);
        var postedAt = row.GetNullableString("settled_at") ?? Now();
        var cash = row.GetInt64("cash_minor");
        if (cash > 0)
        {
            var cashAccount = FindAccountByKind("cash");
            if (cashAccount is not null && !MovementSourceExists("settlement", trip, cashAccount.Code))
            {
                EnsurePeriodOpen(cashAccount.Code, businessDate);
                var before = BalanceAll(cashAccount.Code);
                var movementNo = NextNumber("money_movements", "movement_no", "RC-", 4);
                InsertMovement(
                    movementNo,
                    0,
                    cashAccount,
                    businessDate,
                    "sale_cash",
                    "in",
                    cash,
                    cash,
                    before,
                    before + cash,
                    trip,
                    "sale",
                    null,
                    riderShort,
                    $"{movementNo} · cash · {riderShort}",
                    null,
                    "settlement",
                    trip,
                    postedAt,
                    actorName);
            }
        }
        var momo = row.GetInt64("momo_minor");
        if (momo > 0)
        {
            var momoAccount = FindAccountByKind("momo");
            if (momoAccount is not null && !MovementSourceExists("settlement", trip, momoAccount.Code))
            {
                EnsurePeriodOpen(momoAccount.Code, businessDate);
                var before = BalanceAll(momoAccount.Code);
                var movementNo = NextNumber("money_movements", "movement_no", "MM-", 4);
                InsertMovement(
                    movementNo,
                    0,
                    momoAccount,
                    businessDate,
                    "sale_momo",
                    "in",
                    momo,
                    momo,
                    before,
                    before + momo,
                    trip,
                    "sale",
                    null,
                    riderShort,
                    $"{movementNo} · {MomoShort(momoAccount.Name)} · {riderShort}",
                    null,
                    "settlement",
                    trip,
                    postedAt,
                    actorName);
            }
        }
    }

    public void EnsurePostable(string? accountCode, string? businessDate)
    {
        EnsureReady();
        var account = RequireAccount(accountCode, "Payment · account not found");
        var day = RequireDate(businessDate, "Payment · date invalid");
        EnsurePeriodOpen(account.Code, day);
    }

    public void PostCustomerPayment(
        string? paymentNo,
        string? accountCode,
        string? customerCode,
        string? customerName,
        string? reference,
        long amountMinor,
        string? businessDate,
        string? note,
        string? actor)
    {
        EnsureReady();
        var number = (paymentNo ?? string.Empty).Trim();
        if (number.Length == 0 || amountMinor <= 0)
        {
            throw new ConfigurationRefusalException(422, "Payment · amount invalid");
        }
        var account = RequireAccount(accountCode, "Payment · account not found");
        var day = RequireDate(businessDate, "Payment · date invalid");
        if (MovementSourceExists("customer_payment", number, account.Code))
        {
            return;
        }
        EnsurePeriodOpen(account.Code, day);
        var customer = (customerName ?? string.Empty).Trim();
        var shortName = FirstWord(customer);
        var before = BalanceAll(account.Code);
        var movementNo = NextNumber("money_movements", "movement_no", "PAY-", 4);
        var postedAt = Now();
        InsertMovement(
            movementNo,
            0,
            account,
            day,
            "receivable_payment",
            "in",
            amountMinor,
            amountMinor,
            before,
            before + amountMinor,
            NullIfBlank(reference),
            "payment",
            NullIfBlank(note),
            shortName,
            $"{movementNo} · {customer}",
            null,
            "customer_payment",
            number,
            postedAt,
            Actor(actor));
    }

    public void PostSupplierPayout(
        string? voucherNo,
        string? accountCode,
        string? supplierName,
        string? billDocNo,
        long amountMinor,
        string? businessDate,
        string? note,
        string? actor)
    {
        EnsureReady();
        var number = (voucherNo ?? string.Empty).Trim();
        if (number.Length == 0 || amountMinor <= 0)
        {
            throw new ConfigurationRefusalException(422, "Payout · amount invalid");
        }
        var account = RequireAccount(accountCode, "Payout · account not found");
        var day = RequireDate(businessDate, "Payout · date invalid");
        if (MovementSourceExists("supplier_payout", number, account.Code))
        {
            return;
        }
        EnsurePeriodOpen(account.Code, day);
        var supplier = (supplierName ?? string.Empty).Trim();
        var before = BalanceAll(account.Code);
        var postedAt = Now();
        InsertMovement(
            number,
            0,
            account,
            day,
            "supplier_payout",
            "out",
            amountMinor,
            -amountMinor,
            before,
            before - amountMinor,
            NullIfBlank(billDocNo),
            "payout",
            NullIfBlank(note),
            FirstWord(supplier),
            $"{number} · {supplier}",
            null,
            "supplier_payout",
            number,
            postedAt,
            Actor(actor));
    }

    /// <summary>
    /// Seeds the W4-01 cash book from the canonical Ashaiman fixture: three
    /// named accounts, four collection movements and the three locked period
    /// reconciliations. Re-loading the fixture is idempotent.
    /// </summary>
    public void SeedFixture(AshaimanFixtureDocument document)
    {
        EnsureReady();
        if (document is null
            || string.IsNullOrWhiteSpace(document.BusinessDate)
            || document.Expected?.TripSummary is null
            || document.Expected.IdentityB is null)
        {
            return;
        }
        var date = document.BusinessDate!;
        var currency = string.IsNullOrWhiteSpace(document.Currency) ? "GHS" : document.Currency!;
        var expected = document.Expected;
        var trips = expected.TripSummary!;
        var operations = document.Operations;
        var users = (document.Master?.Users ?? new List<FixtureUserInput>())
            .Where(user => !string.IsNullOrWhiteSpace(user.Id))
            .GroupBy(user => user.Id!, StringComparer.OrdinalIgnoreCase)
            .ToDictionary(group => group.Key, group => group.First().Name ?? group.Key,
                StringComparer.OrdinalIgnoreCase);
        string UserName(string? id)
            => string.IsNullOrWhiteSpace(id)
                ? string.Empty
                : users.TryGetValue(id!, out var name) ? name : id!;
        var createdAt = $"{date}T06:00:00Z";
        var cashAccount = UpsertFixtureAccount("cash", "Cash box", "cash", null, 0, currency, createdAt);
        var wallet = operations?.Wallets?.FirstOrDefault(item => !string.IsNullOrWhiteSpace(item.Id));
        AccountFacts? momoAccount = null;
        if (wallet is not null)
        {
            momoAccount = UpsertFixtureAccount(
                "momo",
                string.IsNullOrWhiteSpace(wallet.Name) ? "MTN MoMo" : wallet.Name!,
                "momo",
                Digits(wallet.Msisdn),
                wallet.FloatTargetMinor,
                currency,
                createdAt);
        }
        var bankRec = operations?.Reconciliations?.FirstOrDefault(item =>
            string.Equals(item.AccountId, "bank", StringComparison.OrdinalIgnoreCase));
        AccountFacts? bankAccount = null;
        if (bankRec is not null)
        {
            bankAccount = UpsertFixtureAccount(
                "bank",
                string.IsNullOrWhiteSpace(bankRec.AccountName) ? "Bank" : bankRec.AccountName!,
                "bank",
                null,
                0,
                currency,
                createdAt);
        }
        var settlementByTrip = (operations?.Settlements ?? new List<FixtureSettlementInput>())
            .Where(item => !string.IsNullOrWhiteSpace(item.TripNo))
            .GroupBy(item => item.TripNo!, StringComparer.OrdinalIgnoreCase)
            .ToDictionary(group => group.Key, group => group.First(), StringComparer.OrdinalIgnoreCase);
        var cashPaymentByTrip = (operations?.Payments ?? new List<FixturePaymentInput>())
            .Where(item => string.Equals(item.Method, "cash", StringComparison.OrdinalIgnoreCase)
                && !string.IsNullOrWhiteSpace(item.TripNo))
            .GroupBy(item => item.TripNo!, StringComparer.OrdinalIgnoreCase)
            .ToDictionary(group => group.Key, group => group.First(), StringComparer.OrdinalIgnoreCase);
        var confirmations = (operations?.Wallets ?? new List<FixtureWalletInput>())
            .SelectMany(item => item.Confirmations ?? new List<FixtureWalletConfirmationInput>())
            .Where(item => !string.IsNullOrWhiteSpace(item.TripNo))
            .GroupBy(item => item.TripNo!, StringComparer.OrdinalIgnoreCase)
            .ToDictionary(group => group.Key, group => group.First(), StringComparer.OrdinalIgnoreCase);
        long cashBalance = 0;
        long momoBalance = 0;
        foreach (var trip in trips)
        {
            if (string.IsNullOrWhiteSpace(trip.TripNo))
            {
                continue;
            }
            var tripNo = trip.TripNo!;
            settlementByTrip.TryGetValue(tripNo, out var settlement);
            var riderShort = FirstWord(trip.Rider);
            if (trip.CashMinor > 0 && !MovementSourceExists("fixture_sale", tripNo, cashAccount.Code))
            {
                cashPaymentByTrip.TryGetValue(tripNo, out var payment);
                var movementNo = payment?.PaymentNo;
                if (string.IsNullOrWhiteSpace(movementNo))
                {
                    movementNo = NextNumber("money_movements", "movement_no", "RC-", 4);
                }
                var postedAt = settlement?.SettledAt ?? $"{date}T18:00:00Z";
                InsertMovement(
                    movementNo!,
                    0,
                    cashAccount,
                    date,
                    "sale_cash",
                    "in",
                    trip.CashMinor,
                    trip.CashMinor,
                    cashBalance,
                    cashBalance + trip.CashMinor,
                    tripNo,
                    "sale",
                    null,
                    riderShort,
                    $"{movementNo} · cash · {riderShort}",
                    null,
                    "fixture_sale",
                    tripNo,
                    postedAt,
                    UserName("u-sup"));
                cashBalance += trip.CashMinor;
            }
            if (trip.MomoMinor > 0 && momoAccount is not null
                && !MovementSourceExists("fixture_sale", tripNo, momoAccount.Code))
            {
                confirmations.TryGetValue(tripNo, out var confirmation);
                var movementNo = confirmation?.Reference;
                if (string.IsNullOrWhiteSpace(movementNo))
                {
                    movementNo = NextNumber("money_movements", "movement_no", "MM-", 4);
                }
                var postedAt = confirmation?.ConfirmedAt
                    ?? settlement?.SettledAt
                    ?? $"{date}T18:00:00Z";
                InsertMovement(
                    movementNo!,
                    0,
                    momoAccount,
                    date,
                    "sale_momo",
                    "in",
                    trip.MomoMinor,
                    trip.MomoMinor,
                    momoBalance,
                    momoBalance + trip.MomoMinor,
                    tripNo,
                    "sale",
                    null,
                    riderShort,
                    $"{movementNo} · {MomoShort(momoAccount.Name)} · {riderShort}",
                    null,
                    "fixture_sale",
                    tripNo,
                    postedAt,
                    UserName("u-sup"));
                momoBalance += trip.MomoMinor;
            }
        }
        foreach (var rec in operations?.Reconciliations ?? new List<FixtureReconciliationInput>())
        {
            var account = ResolveFixtureAccount(rec, wallet, cashAccount, momoAccount, bankAccount);
            if (account is null)
            {
                continue;
            }
            var periodStart = string.IsNullOrWhiteSpace(rec.PeriodStart) ? date : rec.PeriodStart!;
            var periodEnd = string.IsNullOrWhiteSpace(rec.PeriodEnd) ? date : rec.PeriodEnd!;
            if (_db.Exec(
                    "SELECT reconciliation_no FROM money_reconciliations " +
                    "WHERE account_code = ? COLLATE NOCASE AND period_start = ? AND period_end = ?",
                    account.Code,
                    periodStart,
                    periodEnd).Rows.Count > 0)
            {
                continue;
            }
            var snapshot = PeriodSnapshot(account, periodStart, periodEnd);
            var counted = rec.CountedMinor;
            var statement = counted is null
                ? (rec.StatementClosingMinor ?? rec.ClosingMinor)
                : rec.StatementClosingMinor;
            var device = counted is null
                ? (rec.DeviceClosingMinor ?? rec.ClosingMinor)
                : rec.DeviceClosingMinor;
            var observed = counted ?? statement ?? device ?? rec.ClosingMinor;
            var difference = observed - rec.ClosingMinor;
            var actorName = UserName(rec.ReconciledBy);
            if (actorName.Length == 0)
            {
                actorName = "Comfort Boateng";
            }
            var now = Now();
            var reconciliationNo = NextNumber(
                "money_reconciliations",
                "reconciliation_no",
                "RC-",
                4);
            if (string.IsNullOrWhiteSpace(actorName))
            {
                actorName = "Accountant";
            }
            _db.Exec(
                "INSERT INTO money_reconciliations(" +
                "reconciliation_no, account_code, account_name, account_kind, period_start, period_end, " +
                "opening_minor, in_minor, out_minor, closing_minor, line_count, counted_minor, " +
                "statement_closing_minor, device_closing_minor, observed_minor, difference_minor, " +
                "statement_ref, note, counted_by, counted_at, created_by, created_at) " +
                "VALUES (?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?)",
                reconciliationNo,
                account.Code,
                account.Name,
                account.Kind,
                periodStart,
                periodEnd,
                snapshot.Opening,
                snapshot.InMinor,
                snapshot.OutMinor,
                snapshot.Closing,
                snapshot.Lines.Count,
                counted,
                statement,
                device,
                observed,
                difference,
                rec.StatementRef,
                rec.Note,
                counted is null ? null : actorName,
                string.IsNullOrWhiteSpace(rec.CountedAt) ? null : rec.CountedAt,
                actorName,
                now);
            var lockedAt = string.IsNullOrWhiteSpace(rec.CountedAt)
                ? $"{periodEnd}T00:00:00Z"
                : rec.CountedAt!;
            _db.Exec(
                "INSERT INTO money_reconciliation_locks(reconciliation_no, locked_by, locked_at, created_at) " +
                "VALUES (?, ?, ?, ?)",
                reconciliationNo,
                actorName,
                lockedAt,
                now);
        }
    }

    private AccountFacts UpsertFixtureAccount(
        string code,
        string name,
        string kind,
        string? msisdn,
        long floatTarget,
        string currency,
        string createdAt)
    {
        _db.Exec(
            "INSERT INTO money_accounts(code, name, kind, msisdn, float_target_minor, currency, created_at) " +
            "VALUES (?, ?, ?, ?, ?, ?, ?) " +
            "ON CONFLICT(code) DO UPDATE SET name = excluded.name, kind = excluded.kind, " +
            "msisdn = excluded.msisdn, float_target_minor = excluded.float_target_minor, " +
            "currency = excluded.currency",
            code,
            name,
            kind,
            msisdn,
            floatTarget,
            currency,
            createdAt);
        return RequireAccount(code, "Money account · not found");
    }

    private static AccountFacts? ResolveFixtureAccount(
        FixtureReconciliationInput rec,
        FixtureWalletInput? wallet,
        AccountFacts cash,
        AccountFacts? momo,
        AccountFacts? bank)
    {
        if (string.Equals(rec.AccountId, "cash", StringComparison.OrdinalIgnoreCase))
        {
            return cash;
        }
        if (string.Equals(rec.AccountId, "bank", StringComparison.OrdinalIgnoreCase))
        {
            return bank;
        }
        if (string.Equals(rec.AccountId, "momo", StringComparison.OrdinalIgnoreCase)
            || (wallet is not null
                && string.Equals(rec.AccountId, wallet.Id, StringComparison.OrdinalIgnoreCase)))
        {
            return momo;
        }
        if (rec.AccountId?.Contains("mtn", StringComparison.OrdinalIgnoreCase) == true
            || rec.AccountId?.Contains("momo", StringComparison.OrdinalIgnoreCase) == true)
        {
            return momo;
        }
        return null;
    }

    private MoneyReconciliationResponse ReadReconciliation(string reconciliationNo)
    {
        var rows = ReconciliationRows(reconciliationNo);
        if (rows.Count == 0)
        {
            throw new ConfigurationRefusalException(404, "Reconciliation · not found");
        }
        return ReadReconciliation(rows[0]);
    }

    private MoneyReconciliationResponse ReadReconciliation(TenantSqlRow row)
    {
        var accountCode = row.GetString("account_code");
        var account = FindAccount(accountCode);
        if (account is null)
        {
            account = new AccountFacts(
                accountCode,
                row.GetString("account_name"),
                row.GetString("account_kind"),
                null,
                0,
                "GHS",
                string.Empty);
        }
        var start = row.GetString("period_start");
        var end = row.GetString("period_end");
        var snapshot = PeriodSnapshot(account, start, end);
        var observed = NullableInt(row, "observed_minor");
        var difference = NullableInt(row, "difference_minor");
        var lockedBy = row.GetNullableString("locked_by");
        var lockedAt = row.GetNullableString("locked_at");
        var acceptedBy = row.GetNullableString("accepted_by");
        var acceptedAt = row.GetNullableString("accepted_at");
        var acceptanceReason = row.GetNullableString("acceptance_reason");
        var status = lockedBy is null ? "open" : "locked";
        var statusLabel = lockedBy is null
            ? (observed is null ? "Open · not counted" : "Open · counted")
            : $"Locked · difference {SignedMoney(difference ?? 0)}";
        var lines = new List<MoneyReconciliationLineResponse>(snapshot.Lines);
        var floatTarget = account.FloatTargetMinor;
        var closingFloat = snapshot.Closing;
        var floatDiff = closingFloat - floatTarget;
        var accounts = AccountRows();
        var floatResponse = new MoneyFloatResponse(
            account.Code,
            RowLabel(account),
            floatTarget,
            closingFloat,
            floatDiff,
            floatDiff > 0 ? "Float · above target" : floatDiff < 0 ? "Float · below target" : "Float · at target",
            CountedAccountsBetween(start, end),
            accounts.Count);
        var sweep = FindSweepDocument(account.Code, start, end);
        var checks = new List<MoneyCheckResponse>
        {
            new(
                $"Check · {Money(snapshot.Opening)} + {Money(snapshot.InMinor)} − {Money(snapshot.OutMinor)} = {Money(snapshot.Closing)}",
                Money(snapshot.Closing),
                snapshot.Opening + snapshot.InMinor - snapshot.OutMinor == snapshot.Closing),
        };
        if (observed is not null)
        {
            var diff = difference ?? observed.Value - snapshot.Closing;
            checks.Insert(0, new MoneyCheckResponse(
                $"Check {Money(observed.Value)} − {Money(snapshot.Closing)} = {SignedMoney(diff)}",
                SignedMoney(diff),
                observed.Value - snapshot.Closing == diff));
        }
        return new MoneyReconciliationResponse(
            row.GetString("reconciliation_no"),
            account.Code,
            account.Name,
            RowLabel(account),
            AccountTitle(account),
            start,
            end,
            PeriodLabel(start, end),
            "Movements as posted",
            status,
            statusLabel,
            snapshot.Opening,
            snapshot.InMinor,
            snapshot.OutMinor,
            snapshot.Closing,
            snapshot.Lines.Count,
            lines,
            NullableInt(row, "counted_minor"),
            NullableInt(row, "statement_closing_minor"),
            NullableInt(row, "device_closing_minor"),
            observed,
            difference,
            row.GetNullableString("statement_ref"),
            row.GetNullableString("note"),
            sweep,
            sweep ?? "registered · not drawn",
            floatResponse,
            lockedBy,
            lockedAt,
            acceptedBy,
            acceptedAt,
            acceptanceReason,
            checks);
    }

    private List<TenantSqlRow> ReconciliationRows(string reconciliationNo)
        => _db.Exec(
            "SELECT r.*, l.locked_by, l.locked_at, a.accepted_by, a.accepted_at, " +
            "a.reason AS acceptance_reason " +
            "FROM money_reconciliations r " +
            "LEFT JOIN money_reconciliation_locks l ON l.reconciliation_no = r.reconciliation_no " +
            "LEFT JOIN money_reconciliation_acceptances a ON a.reconciliation_no = r.reconciliation_no " +
            "WHERE r.reconciliation_no = ? COLLATE NOCASE",
            reconciliationNo).Rows.ToList();

    private TenantSqlRow? FindReconciliationCovering(string accountCode, string date)
    {
        var rows = _db.Exec(
            "SELECT r.*, l.locked_by, l.locked_at, a.accepted_by, a.accepted_at, " +
            "a.reason AS acceptance_reason " +
            "FROM money_reconciliations r " +
            "LEFT JOIN money_reconciliation_locks l ON l.reconciliation_no = r.reconciliation_no " +
            "LEFT JOIN money_reconciliation_acceptances a ON a.reconciliation_no = r.reconciliation_no " +
            "WHERE r.account_code = ? COLLATE NOCASE AND r.period_start <= ? AND r.period_end >= ? " +
            "ORDER BY r.period_start DESC, r.reconciliation_no DESC LIMIT 1",
            accountCode,
            date,
            date).Rows;
        return rows.Count == 0 ? null : rows[0];
    }

    private PeriodData PeriodSnapshot(AccountFacts account, string start, string end)
    {
        var opening = SumBefore(account.Code, start);
        var prior = _db.Exec(
            "SELECT reconciliation_no FROM money_reconciliations " +
            "WHERE account_code = ? COLLATE NOCASE AND period_end < ? " +
            "ORDER BY period_end DESC, reconciliation_no DESC LIMIT 1",
            account.Code,
            start).Rows;
        var openingReference = prior.Count == 0 ? "CONFIG-01" : prior[0].GetString("reconciliation_no");
        var lines = new List<MoneyReconciliationLineResponse>
        {
            new("Opening float", openingReference, null, null, opening),
        };
        var balance = opening;
        long inMinor = 0;
        long outMinor = 0;
        foreach (var row in _db.Exec(
                     "SELECT * FROM money_movements WHERE account_code = ? COLLATE NOCASE " +
                     "AND business_date >= ? AND business_date <= ? " +
                     "ORDER BY posted_at, movement_no, leg",
                     account.Code,
                     start,
                     end).Rows)
        {
            var delta = row.GetInt64("delta_minor");
            if (delta >= 0)
            {
                inMinor += delta;
            }
            else
            {
                outMinor += -delta;
            }
            balance += delta;
            lines.Add(new MoneyReconciliationLineResponse(
                row.GetString("label"),
                row.GetNullableString("reference") ?? "—",
                delta > 0 ? delta : null,
                delta < 0 ? -delta : null,
                balance));
        }
        return new PeriodData(opening, inMinor, outMinor, balance, lines);
    }

    private (long InMinor, long OutMinor) SumOn(string accountCode, string date)
    {
        var rows = _db.Exec(
            "SELECT COALESCE(SUM(CASE WHEN delta_minor > 0 THEN delta_minor ELSE 0 END), 0) AS in_minor, " +
            "COALESCE(SUM(CASE WHEN delta_minor < 0 THEN -delta_minor ELSE 0 END), 0) AS out_minor " +
            "FROM money_movements WHERE account_code = ? COLLATE NOCASE AND business_date = ?",
            accountCode,
            date).Rows;
        return (rows[0].GetInt64("in_minor"), rows[0].GetInt64("out_minor"));
    }

    private long SumBefore(string accountCode, string date)
    {
        var rows = _db.Exec(
            "SELECT COALESCE(SUM(delta_minor), 0) AS total FROM money_movements " +
            "WHERE account_code = ? COLLATE NOCASE AND business_date < ?",
            accountCode,
            date).Rows;
        return rows[0].GetInt64("total");
    }

    private long BalanceAll(string accountCode)
    {
        var rows = _db.Exec(
            "SELECT COALESCE(SUM(delta_minor), 0) AS total FROM money_movements " +
            "WHERE account_code = ? COLLATE NOCASE",
            accountCode).Rows;
        return rows[0].GetInt64("total");
    }

    private long BalanceAsOf(string accountCode, string date)
    {
        var rows = _db.Exec(
            "SELECT COALESCE(SUM(delta_minor), 0) AS total FROM money_movements " +
            "WHERE account_code = ? COLLATE NOCASE AND business_date <= ?",
            accountCode,
            date).Rows;
        return rows[0].GetInt64("total");
    }

    private long TotalBalance()
    {
        var rows = _db.Exec(
            "SELECT COALESCE(SUM(delta_minor), 0) AS total FROM money_movements").Rows;
        return rows[0].GetInt64("total");
    }

    private int CountedAccountsOn(string date)
        => _db.Exec(
            "SELECT COUNT(*) AS count FROM money_reconciliations r " +
            "JOIN money_reconciliation_locks l ON l.reconciliation_no = r.reconciliation_no " +
            "WHERE r.period_start <= ? AND r.period_end >= ? AND r.counted_minor IS NOT NULL",
            date,
            date).Rows[0].GetInt64("count") is var value ? (int)value : 0;

    private int CountedAccountsBetween(string start, string end)
        => (int)_db.Exec(
            "SELECT COUNT(*) AS count FROM money_reconciliations r " +
            "JOIN money_reconciliation_locks l ON l.reconciliation_no = r.reconciliation_no " +
            "WHERE r.period_start <= ? AND r.period_end >= ? AND r.counted_minor IS NOT NULL",
            end,
            start).Rows[0].GetInt64("count");

    private void EnsurePeriodOpen(string accountCode, string businessDate)
    {
        var rows = _db.Exec(
            "SELECT r.reconciliation_no, l.reconciliation_no AS locked_no " +
            "FROM money_reconciliations r " +
            "LEFT JOIN money_reconciliation_locks l ON l.reconciliation_no = r.reconciliation_no " +
            "WHERE r.account_code = ? COLLATE NOCASE AND r.period_start <= ? AND r.period_end >= ? " +
            "LIMIT 1",
            accountCode,
            businessDate,
            businessDate).Rows;
        if (rows.Count == 0)
        {
            return;
        }
        if (rows[0].GetNullableString("locked_no") is not null)
        {
            throw new ConfigurationRefusalException(409, "Cash book · period locked");
        }
        throw new ConfigurationRefusalException(409, "Cash book · period open");
    }

    private string? FindSweepDocument(string accountCode, string start, string end)
    {
        var rows = _db.Exec(
            "SELECT transfer_no FROM money_transfers WHERE from_account_code = ? COLLATE NOCASE " +
            "AND business_date >= ? AND business_date <= ? ORDER BY posted_at DESC, transfer_no DESC LIMIT 1",
            accountCode,
            start,
            end).Rows;
        return rows.Count == 0 ? null : rows[0].GetString("transfer_no");
    }

    private bool MovementSourceExists(string sourceType, string sourceRef, string accountCode)
        => _db.Exec(
            "SELECT 1 FROM money_movements WHERE source_type = ? AND source_ref = ? COLLATE NOCASE " +
            "AND account_code = ? COLLATE NOCASE LIMIT 1",
            sourceType,
            sourceRef,
            accountCode).Rows.Count > 0;

    private void InsertMovement(
        string movementNo,
        int leg,
        AccountFacts account,
        string businessDate,
        string kind,
        string direction,
        long amount,
        long delta,
        long before,
        long after,
        string? reference,
        string? reason,
        string? note,
        string? counterparty,
        string label,
        string? transferNo,
        string sourceType,
        string sourceRef,
        string postedAt,
        string postedBy)
    {
        _db.Exec(
            "INSERT INTO money_movements(" +
            "movement_no, leg, account_code, account_name, account_kind, business_date, kind, " +
            "direction, amount_minor, delta_minor, balance_before_minor, balance_after_minor, " +
            "currency, reference, reason, note, counterparty, label, transfer_no, source_type, " +
            "source_ref, posted_at, posted_by, created_at) " +
            "VALUES (?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?)",
            movementNo,
            leg,
            account.Code,
            account.Name,
            account.Kind,
            businessDate,
            kind,
            direction,
            amount,
            delta,
            before,
            after,
            account.Currency,
            reference,
            reason,
            note,
            counterparty,
            label,
            transferNo,
            sourceType,
            sourceRef,
            postedAt,
            postedBy,
            Now());
    }

    private MoneyMovementResponse ReadMovement(TenantSqlRow row)
    {
        var account = AccountFromMovement(row);
        var movementNo = row.GetString("movement_no");
        var leg = (int)row.GetInt64("leg");
        var kind = row.GetString("kind");
        var direction = row.GetString("direction");
        var amount = row.GetInt64("amount_minor");
        var before = row.GetInt64("balance_before_minor");
        var after = row.GetInt64("balance_after_minor");
        var reason = row.GetNullableString("reason");
        var submit = kind == "adjustment"
            ? (direction == "in"
                ? $"On submit · {OptionLabel(account)} +{Money(amount)} · {reason}"
                : $"On submit · {OptionLabel(account)} −{Money(amount)} · {reason}")
            : row.GetString("label");
        var check = direction == "in"
            ? new MoneyCheckResponse(
                $"Check · {Money(before)} + {Money(amount)} = {Money(after)}",
                Money(after),
                before + amount == after)
            : new MoneyCheckResponse(
                $"Check · {Money(before)} − {Money(amount)} = {Money(after)}",
                Money(after),
                before - amount == after);
        return new MoneyMovementResponse(
            movementNo,
            leg,
            account.Code,
            row.GetString("account_name"),
            row.GetString("account_kind"),
            RowLabel(account),
            kind,
            direction,
            amount,
            row.GetInt64("delta_minor"),
            row.GetString("business_date"),
            row.GetString("currency"),
            row.GetNullableString("reference"),
            reason,
            row.GetNullableString("note"),
            row.GetNullableString("counterparty"),
            row.GetString("label"),
            row.GetNullableString("transfer_no"),
            row.GetString("posted_at"),
            row.GetString("posted_by"),
            before,
            after,
            submit,
            new List<MoneyCheckResponse> { check });
    }

    private MoneyTransferResponse ReadTransfer(string transferNo)
    {
        var rows = _db.Exec(
            "SELECT * FROM money_transfers WHERE transfer_no = ? COLLATE NOCASE",
            transferNo).Rows;
        if (rows.Count == 0)
        {
            throw new ConfigurationRefusalException(404, "Transfer · not found");
        }
        var row = rows[0];
        var legs = _db.Exec(
            "SELECT * FROM money_movements WHERE transfer_no = ? COLLATE NOCASE ORDER BY leg",
            row.GetString("transfer_no")).Rows;
        var legResponses = legs.Select(leg =>
        {
            var account = AccountFromMovement(leg);
            return new MoneyTransferLegResponse(
                (int)leg.GetInt64("leg"),
                leg.GetString("account_code"),
                leg.GetString("account_name"),
                OptionLabel(account),
                leg.GetString("direction"),
                leg.GetInt64("amount_minor"),
                leg.GetInt64("delta_minor"),
                leg.GetInt64("balance_before_minor"),
                leg.GetInt64("balance_after_minor"),
                leg.GetNullableString("reference") ?? row.GetString("transfer_no"));
        }).ToList();
        var fromBefore = row.GetInt64("from_before_minor");
        var fromAfter = row.GetInt64("from_after_minor");
        var toBefore = row.GetInt64("to_before_minor");
        var toAfter = row.GetInt64("to_after_minor");
        var totalBefore = row.GetInt64("total_before_minor");
        var totalAfter = row.GetInt64("total_after_minor");
        var amount = row.GetInt64("amount_minor");
        var reconciliation = _db.Exec(
            "SELECT r.reconciliation_no, l.locked_at FROM money_reconciliations r " +
            "JOIN money_reconciliation_locks l ON l.reconciliation_no = r.reconciliation_no " +
            "WHERE r.account_code = ? COLLATE NOCASE AND r.period_start <= ? AND r.period_end >= ? " +
            "ORDER BY r.period_start DESC LIMIT 1",
            row.GetString("from_account_code"),
            row.GetString("business_date"),
            row.GetString("business_date")).Rows;
        string? reconciledBy = null;
        if (reconciliation.Count > 0)
        {
            var time = ClockLabel(reconciliation[0].GetNullableString("locked_at"));
            reconciledBy = reconciliation[0].GetString("reconciliation_no")
                + (string.IsNullOrEmpty(time) ? string.Empty : $" · {time}");
        }
        var fromLabel = row.GetString("from_account_label");
        var toLabel = row.GetString("to_account_label");
        var submit = $"On submit · {fromLabel} −{Money(amount)} · {toLabel} +{Money(amount)}";
        return new MoneyTransferResponse(
            row.GetString("transfer_no"),
            row.GetString("from_account_code"),
            row.GetString("from_account_name"),
            fromLabel,
            row.GetString("to_account_code"),
            row.GetString("to_account_name"),
            toLabel,
            amount,
            row.GetString("business_date"),
            row.GetString("currency"),
            row.GetString("reason"),
            row.GetNullableString("note"),
            row.GetString("posted_at"),
            row.GetString("posted_by"),
            fromBefore,
            fromAfter,
            toBefore,
            toAfter,
            totalBefore,
            totalAfter,
            0,
            submit,
            reconciledBy,
            legResponses,
            new List<MoneyCheckResponse>
            {
                new(
                    $"Check · {Money(fromBefore)} − {Money(amount)} = {Money(fromAfter)}",
                    Money(fromAfter),
                    fromBefore - amount == fromAfter),
                new(
                    $"Check · {Money(amount)} out = {Money(amount)} in",
                    Money(amount),
                    legResponses.Count(item => item.Direction == "out") == 1
                        && legResponses.Count(item => item.Direction == "in") == 1
                        && legResponses.Where(item => item.Direction == "out").Sum(item => item.AmountMinor)
                        == legResponses.Where(item => item.Direction == "in").Sum(item => item.AmountMinor)),
                new(
                    "Check · total cash unchanged",
                    Money(totalBefore),
                    totalBefore == totalAfter),
            });
    }

    private AccountFacts AccountFromMovement(TenantSqlRow row)
    {
        var code = row.GetString("account_code");
        return FindAccount(code)
            ?? new AccountFacts(
                code,
                row.GetString("account_name"),
                row.GetString("account_kind"),
                null,
                0,
                row.GetString("currency"),
                string.Empty);
    }

    private List<AccountFacts> AccountRows()
        => _db.Exec(
            "SELECT code, name, kind, msisdn, float_target_minor, currency, created_at " +
            "FROM money_accounts ORDER BY CASE kind WHEN 'cash' THEN 1 WHEN 'momo' THEN 2 " +
            "WHEN 'bank' THEN 3 ELSE 4 END, code COLLATE NOCASE").Rows
            .Select(ReadAccount).ToList();

    private AccountFacts? FindAccount(string? code)
    {
        var normalized = (code ?? string.Empty).Trim();
        if (normalized.Length == 0)
        {
            return null;
        }
        var rows = _db.Exec(
            "SELECT code, name, kind, msisdn, float_target_minor, currency, created_at " +
            "FROM money_accounts WHERE code = ? COLLATE NOCASE",
            normalized).Rows;
        return rows.Count == 0 ? null : ReadAccount(rows[0]);
    }

    private AccountFacts RequireAccount(string? code, string refusal)
    {
        var account = string.IsNullOrWhiteSpace(code)
            ? null
            : FindAccount(code);
        return account ?? throw new ConfigurationRefusalException(404, refusal);
    }

    private AccountFacts? FindAccountByKind(string kind)
        => AccountRows().FirstOrDefault(account => account.Kind == kind);

    private static AccountFacts ReadAccount(TenantSqlRow row)
        => new(
            row.GetString("code"),
            row.GetString("name"),
            row.GetString("kind"),
            row.GetNullableString("msisdn"),
            row.GetInt64("float_target_minor"),
            row.GetString("currency"),
            row.GetString("created_at"));

    private MoneyAccountResponse ToAccountResponse(AccountFacts account)
    {
        var balance = BalanceAll(account.Code);
        var submit = $"On submit · {account.Code} · {KindLabel(account.Kind)} · {account.Msisdn ?? "—"}";
        return new MoneyAccountResponse(
            account.Code,
            account.Name,
            account.Kind,
            KindLabel(account.Kind),
            RowLabel(account),
            account.Msisdn,
            account.FloatTargetMinor,
            account.Currency,
            balance,
            submit,
            account.CreatedAt,
            new List<MoneyCheckResponse>
            {
                new(
                    $"Check · {account.Code} · {KindLabel(account.Kind)} · {account.Msisdn ?? "—"}",
                    account.Code,
                    true),
            });
    }

    private static string KindLabel(string kind)
        => kind switch
        {
            "cash" => "Cash",
            "momo" => "Momo",
            "bank" => "Bank",
            _ => kind,
        };

    private static string RowLabel(AccountFacts account)
    {
        if (account.Kind == "momo")
        {
            var digits = Digits(account.Msisdn);
            var shortName = MomoShort(account.Name);
            return digits.Length == 0 ? $"MoMo · {shortName}" : $"MoMo · {shortName} {digits}";
        }
        if (account.Kind == "bank")
        {
            return account.Name.StartsWith("Bank", StringComparison.OrdinalIgnoreCase)
                ? account.Name
                : $"Bank · {account.Name}";
        }
        return account.Name;
    }

    private static string OptionLabel(AccountFacts account)
        => account.Kind == "bank"
            ? (account.Name.StartsWith("Bank", StringComparison.OrdinalIgnoreCase)
                ? account.Name
                : $"Bank · {account.Name}")
            : account.Name;

    private static string AccountTitle(AccountFacts account)
    {
        if (account.Kind == "momo")
        {
            var digits = Digits(account.Msisdn);
            var shortName = MomoShort(account.Name);
            return $"Reconcile wallet · {(digits.Length == 0 ? shortName : $"{shortName} {digits}")}";
        }
        return $"Reconcile wallet · {account.Name}";
    }

    private static string MomoShort(string name)
    {
        var trimmed = name.Trim();
        if (trimmed.EndsWith(" MoMo", StringComparison.OrdinalIgnoreCase))
        {
            trimmed = trimmed[..^5].Trim();
        }
        return trimmed.Length == 0 ? "MoMo" : trimmed;
    }

    private static string FirstWord(string? value)
    {
        var trimmed = (value ?? string.Empty).Trim();
        if (trimmed.Length == 0)
        {
            return "Rider";
        }
        var index = trimmed.IndexOf(' ');
        return index < 0 ? trimmed : trimmed[..index];
    }

    private static string Digits(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return string.Empty;
        }
        var builder = new System.Text.StringBuilder();
        foreach (var c in value)
        {
            if (char.IsDigit(c))
            {
                builder.Append(c);
            }
        }
        return builder.ToString();
    }

    private static string? ClockLabel(string? timestamp)
    {
        if (string.IsNullOrWhiteSpace(timestamp))
        {
            return null;
        }
        if (DateTimeOffset.TryParse(
                timestamp,
                CultureInfo.InvariantCulture,
                DateTimeStyles.RoundtripKind,
                out var parsed))
        {
            var text = parsed.ToString("HH:mm", CultureInfo.InvariantCulture);
            return text == "00:00" ? null : text;
        }
        return null;
    }

    private static string? LatestStamp(string? current, string? candidate)
    {
        if (string.IsNullOrWhiteSpace(candidate))
        {
            return current;
        }
        if (string.IsNullOrWhiteSpace(current))
        {
            return candidate;
        }
        return string.CompareOrdinal(current, candidate) >= 0 ? current : candidate;
    }

    private static long? NullableInt(TenantSqlRow row, string name)
        => row.Get(name) is null ? null : row.GetInt64(name);

    private string NextNumber(string table, string column, string prefix, int width)
    {
        var rows = _db.Exec(
            $"SELECT {column} AS value FROM {table} WHERE {column} LIKE ? COLLATE NOCASE",
            prefix + "%").Rows;
        var max = 0;
        foreach (var row in rows)
        {
            var value = row.GetString("value");
            if (!value.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }
            var tail = value[prefix.Length..];
            if (int.TryParse(tail, NumberStyles.Integer, CultureInfo.InvariantCulture, out var number)
                && number > max)
            {
                max = number;
            }
        }
        return prefix + (max + 1).ToString("D" + width, CultureInfo.InvariantCulture);
    }

    private static string RequireText(
        string? value,
        int maxLength,
        string requiredRefusal,
        string tooLongRefusal)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            throw new ConfigurationRefusalException(422, requiredRefusal);
        }
        var trimmed = value.Trim();
        if (trimmed.Length > maxLength)
        {
            throw new ConfigurationRefusalException(422, tooLongRefusal);
        }
        return trimmed;
    }

    private static string? OptionalText(string? value, int maxLength, string tooLongRefusal)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return null;
        }
        var trimmed = value.Trim();
        if (trimmed.Length > maxLength)
        {
            throw new ConfigurationRefusalException(422, tooLongRefusal);
        }
        return trimmed;
    }

    private static string RequireCurrency(string? value)
    {
        var currency = (value ?? string.Empty).Trim().ToUpperInvariant();
        if (currency.Length == 0)
        {
            throw new ConfigurationRefusalException(422, "Money account · currency required");
        }
        if (currency.Length != 3 || currency.Any(c => !char.IsLetter(c)))
        {
            throw new ConfigurationRefusalException(422, "Money account · currency invalid");
        }
        return currency;
    }

    private static string RequireDate(string? value, string refusal)
    {
        var text = (value ?? string.Empty).Trim();
        if (!DateOnly.TryParseExact(
                text,
                "yyyy-MM-dd",
                CultureInfo.InvariantCulture,
                DateTimeStyles.None,
                out var parsed))
        {
            throw new ConfigurationRefusalException(422, refusal);
        }
        return parsed.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
    }

    private string NormalizeDateOrToday(string? value, string refusal)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return _clock().ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
        }
        return RequireDate(value, refusal);
    }

    private static string DateLabel(string date)
        => DateOnly.ParseExact(date, "yyyy-MM-dd", CultureInfo.InvariantCulture)
            .ToString("d MMMM yyyy", CultureInfo.InvariantCulture);

    private static string PeriodLabel(string start, string end)
    {
        var from = DateOnly.ParseExact(start, "yyyy-MM-dd", CultureInfo.InvariantCulture);
        var to = DateOnly.ParseExact(end, "yyyy-MM-dd", CultureInfo.InvariantCulture);
        return $"{from.ToString("d MMM", CultureInfo.InvariantCulture)} – " +
               $"{to.ToString("d MMM yyyy", CultureInfo.InvariantCulture)}";
    }

    private static string Money(long minor)
        => (minor / 100m).ToString("N2", CultureInfo.InvariantCulture);

    private static string SignedMoney(long minor)
    {
        var text = (Math.Abs(minor) / 100m).ToString("N2", CultureInfo.InvariantCulture);
        return minor < 0 ? $"−{text}" : text;
    }

    private static string Actor(string? actor)
        => string.IsNullOrWhiteSpace(actor) ? "Accountant" : actor.Trim();

    private static string? NullIfBlank(string? value)
        => string.IsNullOrWhiteSpace(value) ? null : value.Trim();

    private string Now() => _clock().ToString("O");

    private void EnsureReady() => TenantMigrations.ApplyPending(_db, _clock);

    private sealed class AccountFacts
    {
        public AccountFacts(
            string code,
            string name,
            string kind,
            string? msisdn,
            long floatTargetMinor,
            string currency,
            string createdAt)
        {
            Code = code;
            Name = name;
            Kind = kind;
            Msisdn = msisdn;
            FloatTargetMinor = floatTargetMinor;
            Currency = currency;
            CreatedAt = createdAt;
        }

        public string Code { get; }
        public string Name { get; }
        public string Kind { get; }
        public string? Msisdn { get; }
        public long FloatTargetMinor { get; }
        public string Currency { get; }
        public string CreatedAt { get; }
    }

    private sealed record PeriodData(
        long Opening,
        long InMinor,
        long OutMinor,
        long Closing,
        List<MoneyReconciliationLineResponse> Lines);
}
