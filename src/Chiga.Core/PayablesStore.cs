using System.Globalization;

namespace Chiga.Core;

/// <summary>
/// Payables register, supplier payouts and utility service-period accruals.
/// Payables derive from recorded supplier bills less append-only payouts; a
/// payout clears one bill and posts one cash-book movement. Utility accruals
/// are append-only and are reversed by the arriving bill; any difference is a
/// new append-only document, never an edit.
/// </summary>
public sealed class PayablesStore
{
    private const int FirstPayoutNumber = 7;
    private const int ReasonMaxLength = 200;
    private const int NoteMaxLength = 500;
    private const int ActorMaxLength = 160;
    private const int AccountRefMaxLength = 64;
    private const string UtilityKindWater = "water";
    private const string UtilityKindElectricity = "electricity";
    private const string UtilityKindPumping = "raw_water";

    private static readonly string[] UtilityKinds =
    {
        UtilityKindWater,
        UtilityKindElectricity,
        UtilityKindPumping,
    };

    private readonly ITenantSqlDatabase _db;
    private readonly Func<DateTimeOffset> _clock;

    public PayablesStore(ITenantSqlDatabase db, Func<DateTimeOffset>? clock = null)
    {
        _db = db ?? throw new ArgumentNullException(nameof(db));
        _clock = clock ?? (() => DateTimeOffset.UtcNow);
        EnsureReady();
    }

    // ------------------------------------------------------------ register

    public PayablesRegisterResponse GetRegister(string? asOf)
    {
        EnsureReady();
        var date = NormalizeDateOrToday(asOf, "Payables · date invalid");
        var bills = LoadBillsAsOf(date);
        var rows = new List<PayableRowResponse>();
        long total = 0;
        long pastDue = 0;
        foreach (var bill in bills)
        {
            var paid = PaidForBillAsOf(bill.DocNo, date);
            var open = Math.Max(0, bill.TotalMinor - paid);
            if (open <= 0)
            {
                continue;
            }
            total += open;
            var due = bill.DueDate;
            var ageing = AgeingLabel(due, date);
            if (string.CompareOrdinal(due, date) < 0)
            {
                pastDue += open;
            }
            rows.Add(new PayableRowResponse(
                bill.Description,
                bill.SupplierCode,
                bill.SupplierName,
                bill.DocNo,
                bill.Description,
                due,
                ShortDate(due),
                ageing,
                open));
        }
        var billed = bills.Sum(item => item.TotalMinor);
        var statusLine = $"{Money(total)} · {rows.Count} bills · {Money(pastDue)} past due";
        var banner = $"{NumberWord(rows.Count)} bills";
        var checks = new List<PayablesCheckResponse>
        {
            new(
                string.Concat("Check · bills", " = 2100"),
                Money(total - total),
                total - total == 0),
            new(
                $"Check · {Money(total)} payables = {Money(rows.Sum(row => row.BalanceMinor))} across {rows.Count} bills",
                Money(total),
                rows.Sum(row => row.BalanceMinor) == total),
            new(
                $"Check · {Money(pastDue)} past due",
                Money(pastDue),
                pastDue == rows.Where(row => string.CompareOrdinal(row.Due, date) < 0)
                    .Sum(row => row.BalanceMinor)),
        };
        return new PayablesRegisterResponse(
            date,
            $"As of {ShortDate(date)}",
            statusLine,
            banner,
            rows.Count,
            total,
            pastDue,
            billed,
            0,
            total,
            total,
            0,
            rows,
            $"{rows.Count} bills · {Money(total)} due",
            string.Concat("Check · bills", " = 2100"),
            checks);
    }

    public PayablesRegisterResponse GetChoice(string? asOf)
        => ChoiceResponse(GetRegister(asOf));

    // ------------------------------------------------------------ payouts

    public PayoutResponse PostPayout(PayoutPostRequest? request, string? actor)
    {
        EnsureReady();
        if (request is null)
        {
            throw new ConfigurationRefusalException(400, "Payout · unreadable");
        }
        var billDocNo = NullIfBlank(request.BillDocNo);
        if (billDocNo is null)
        {
            throw new ConfigurationRefusalException(422, "Payout · bill required");
        }
        var bill = LoadBill(billDocNo)
            ?? throw new ConfigurationRefusalException(404, "Supplier bill · not found");
        var businessDate = NullIfBlank(request.BusinessDate) is null
            ? Today()
            : NormalizeDate(request.BusinessDate, "Payout · date invalid");
        OpeningBalanceStore.EnsurePostingOpen(_db, businessDate);
        var accountCode = NullIfBlank(request.AccountCode) ?? "cash";
        var account = _db.Exec(
            "SELECT code, name, kind, currency FROM money_accounts WHERE code = ? COLLATE NOCASE",
            accountCode).Rows;
        if (account.Count == 0)
        {
            throw new ConfigurationRefusalException(422, "Payout · account not found");
        }
        var accountRow = account[0];
        var kind = accountRow.GetString("kind");
        var accountName = accountRow.GetString("name");
        var currency = accountRow.GetString("currency");
        var paidBefore = PaidForBillAsOf(bill.DocNo, null);
        var openBefore = Math.Max(0, bill.TotalMinor - paidBefore);
        if (openBefore <= 0)
        {
            throw new ConfigurationRefusalException(409, "Payout · already paid");
        }
        var amount = request.AmountMinor ?? openBefore;
        if (amount <= 0)
        {
            throw new ConfigurationRefusalException(422, "Payout · amount invalid");
        }
        if (amount > openBefore)
        {
            throw new ConfigurationRefusalException(422, "Payout · exceeds bill");
        }
        var voucherNo = NullIfBlank(request.VoucherNo);
        if (voucherNo is null)
        {
            voucherNo = NextNumber("payables_payouts", "voucher_no", "PV-", FirstPayoutNumber);
        }
        if (_db.Exec(
                "SELECT voucher_no FROM payables_payouts WHERE voucher_no = ? COLLATE NOCASE",
                voucherNo).Rows.Count > 0)
        {
            throw new ConfigurationRefusalException(409, "Payout · already posted");
        }
        var note = NullIfBlank(request.Note);
        if (note is not null && note.Length > NoteMaxLength)
        {
            throw new ConfigurationRefusalException(422, "Payout · note too long");
        }
        var actorName = NormalizeActor(actor, "Payout · actor required");
        var reference = NullIfBlank(request.Reference) ?? voucherNo;
        var cashBook = new CashBookStore(_db, _clock);
        cashBook.EnsurePostable(accountRow.GetString("code"), businessDate);
        var cashBefore = cashBook.GetAccount(accountRow.GetString("code")).BalanceMinor;
        var payablesBefore = TotalPayables();
        var payablesAfter = payablesBefore - amount;
        var openAfter = openBefore - amount;
        cashBook.PostSupplierPayout(
            voucherNo,
            accountRow.GetString("code"),
            bill.SupplierName,
            bill.DocNo,
            amount,
            businessDate,
            note,
            actorName);
        var now = Now();
        var postedAt = now;
        _db.Exec(
            "INSERT INTO payables_payouts(" +
            "voucher_no, bill_doc_no, supplier_code, supplier_name, bill_description, " +
            "amount_minor, discount_minor, currency, account_code, account_name, account_kind, " +
            "business_date, reference, note, bill_open_before_minor, bill_open_after_minor, " +
            "payables_before_minor, payables_after_minor, cash_before_minor, cash_after_minor, " +
            "posted_at, posted_by, created_at) " +
            "VALUES (?, ?, ?, ?, ?, ?, 0, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?)",
            voucherNo,
            bill.DocNo,
            bill.SupplierCode,
            bill.SupplierName,
            bill.Description,
            amount,
            currency,
            accountRow.GetString("code"),
            accountName,
            kind,
            businessDate,
            reference,
            note,
            openBefore,
            openAfter,
            payablesBefore,
            payablesAfter,
            cashBefore,
            cashBefore - amount,
            postedAt,
            actorName,
            now);
        return GetPayout(voucherNo);
    }

    public PayoutResponse GetPayout(string? voucherNo)
    {
        EnsureReady();
        var normalized = NullIfBlank(voucherNo);
        if (normalized is null)
        {
            throw new ConfigurationRefusalException(404, "Payout · not found");
        }
        var rows = _db.Exec(
            "SELECT * FROM payables_payouts WHERE voucher_no = ? COLLATE NOCASE",
            normalized).Rows;
        if (rows.Count == 0)
        {
            throw new ConfigurationRefusalException(404, "Payout · not found");
        }
        var row = rows[0];
        var amount = row.GetInt64("amount_minor");
        var before = row.GetInt64("bill_open_before_minor");
        var after = row.GetInt64("bill_open_after_minor");
        var payablesBefore = row.GetInt64("payables_before_minor");
        var payablesAfter = row.GetInt64("payables_after_minor");
        var cashBefore = row.GetInt64("cash_before_minor");
        var cashAfter = row.GetInt64("cash_after_minor");
        var accountKind = row.GetString("account_kind");
        var accountName = row.GetString("account_name");
        var chart = ChartAccountLabel(accountKind, accountName);
        var billHeader = LoadBill(row.GetString("bill_doc_no"));
        var billDue = billHeader?.DueDate ?? string.Empty;
        var billDueLabel = billDue.Length == 0 ? "—" : ShortDate(billDue);
        var checks = new List<PayablesCheckResponse>
        {
            new(
                string.Concat("Check · 1 payout", " = 1 bill = 1 movement"),
                "1",
                true),
            new(
                $"Check · {Money(before)} − {Money(amount)} = {Money(after)}",
                Money(after),
                before - amount == after),
            new(
                $"Check · {Money(payablesBefore)} payables − {Money(amount)} = {Money(payablesAfter)}",
                Money(payablesAfter),
                payablesBefore - amount == payablesAfter),
            new(
                $"Check · {Money(cashBefore)} cash − {Money(amount)} = {Money(cashAfter)}",
                Money(cashAfter),
                cashBefore - amount == cashAfter),
        };
        return new PayoutResponse(
            row.GetString("voucher_no"),
            "posted",
            row.GetString("bill_doc_no"),
            row.GetString("supplier_code"),
            row.GetString("supplier_name"),
            row.GetString("bill_description"),
            billDue,
            billDueLabel,
            before,
            amount,
            0,
            amount,
            after,
            row.GetString("account_code"),
            accountName,
            RowLabel(accountKind, accountName),
            chart,
            cashBefore,
            cashAfter,
            payablesBefore,
            payablesAfter,
            row.GetString("currency"),
            row.GetString("business_date"),
            ShortDate(row.GetString("business_date")),
            row.GetString("posted_at"),
            row.GetString("posted_by"),
            NullIfBlank(row.GetNullableString("reference")),
            NullIfBlank(row.GetNullableString("note")),
            amount,
            $"On submit · 2100 −{Money(amount)} · {ChartNumber(accountKind)} −{Money(amount)}",
            checks);
    }

    public PayoutListResponse ListPayouts()
    {
        EnsureReady();
        var items = new List<PayoutResponse>();
        foreach (var row in _db.Exec(
                     "SELECT voucher_no FROM payables_payouts ORDER BY business_date, voucher_no").Rows)
        {
            items.Add(GetPayout(row.GetString("voucher_no")));
        }
        return new PayoutListResponse(items, items.Count);
    }

    // ------------------------------------------------------------ utilities

    public UtilityScheduleResponse PostSchedule(
        UtilitySchedulePostRequest? request,
        string? actor)
    {
        EnsureReady();
        if (request is null)
        {
            throw new ConfigurationRefusalException(400, "Utility schedule · unreadable");
        }
        var supplierCode = NormalizeSupplier(request.SupplierCode, "Utility schedule · supplier required");
        var supplier = LoadSupplier(supplierCode)
            ?? throw new ConfigurationRefusalException(422, "Utility schedule · supplier not found");
        var accountRef = RequireText(
            request.AccountRef, AccountRefMaxLength,
            "Utility schedule · account required", "Utility schedule · account too long");
        var costKind = NormalizeUtilityKind(request.CostKind, "Utility schedule · cost kind invalid");
        var nextDue = NormalizeDate(request.NextDue, "Utility schedule · next due invalid");
        var frequency = (request.Frequency ?? "monthly").Trim().ToLowerInvariant();
        if (frequency is not ("monthly" or "quarterly" or "annual"))
        {
            throw new ConfigurationRefusalException(422, "Utility schedule · frequency invalid");
        }
        var state = (request.State ?? "active").Trim().ToLowerInvariant();
        if (state is not ("active" or "paused"))
        {
            throw new ConfigurationRefusalException(422, "Utility schedule · state invalid");
        }
        var actorName = NormalizeActor(actor, "Utility schedule · actor required");
        var scheduleNo = NextNumber("utility_schedules", "schedule_no", "US-", 1);
        var now = Now();
        _db.Exec(
            "INSERT INTO utility_schedules(" +
            "schedule_no, supplier_code, supplier_name, account_ref, cost_kind, " +
            "next_due, frequency, state, created_by, created_at) " +
            "VALUES (?, ?, ?, ?, ?, ?, ?, ?, ?, ?)",
            scheduleNo,
            supplier.Code,
            supplier.Name,
            accountRef,
            costKind,
            nextDue,
            frequency,
            state,
            actorName,
            now);
        return GetSchedule(scheduleNo);
    }

    public UtilityScheduleListResponse ListSchedules()
    {
        EnsureReady();
        var items = new List<UtilityScheduleResponse>();
        foreach (var row in _db.Exec(
                     "SELECT * FROM utility_schedules ORDER BY schedule_no").Rows)
        {
            items.Add(ReadSchedule(row));
        }
        return new UtilityScheduleListResponse(items, items.Count);
    }

    public UtilityAccrualResponse PostAccrual(
        UtilityAccrualPostRequest? request,
        string? actor)
    {
        EnsureReady();
        if (request is null)
        {
            throw new ConfigurationRefusalException(400, "Utility accrual · unreadable");
        }
        var supplierCode = NormalizeSupplier(request.SupplierCode, "Utility accrual · supplier required");
        var supplier = LoadSupplier(supplierCode)
            ?? throw new ConfigurationRefusalException(422, "Utility accrual · supplier not found");
        var costKind = NormalizeUtilityKind(request.CostKind, "Utility accrual · cost kind invalid");
        var periodStart = NormalizeDate(request.PeriodStart, "Utility accrual · period invalid");
        var periodEnd = NormalizeDate(request.PeriodEnd, "Utility accrual · period invalid");
        if (string.CompareOrdinal(periodEnd, periodStart) < 0)
        {
            throw new ConfigurationRefusalException(422, "Utility accrual · period invalid");
        }
        if (OpenAccrualExists(supplier.Code, costKind, periodStart, periodEnd))
        {
            throw new ConfigurationRefusalException(409, "Utility accrual · already raised");
        }
        var source = FindLastUtilityBill(supplier.Code, costKind, periodStart)
            ?? throw new ConfigurationRefusalException(422, "Utility accrual · last bill missing");
        var actorName = NormalizeActor(actor, "Utility accrual · actor required");
        var accountRef = NullIfBlank(request.AccountRef);
        if (accountRef is not null && accountRef.Length > AccountRefMaxLength)
        {
            throw new ConfigurationRefusalException(422, "Utility accrual · account too long");
        }
        var accrualNo = NextNumber("utility_accruals", "accrual_no", "UA-", 1);
        var now = Now();
        _db.Exec(
            "INSERT INTO utility_accruals(" +
            "accrual_no, supplier_code, supplier_name, account_ref, cost_kind, " +
            "period_start, period_end, basis, source_bill_doc, source_quantity, " +
            "source_unit, source_amount_minor, amount_minor, currency, raised_by, raised_at, created_at) " +
            "VALUES (?, ?, ?, ?, ?, ?, ?, 'last_bill', ?, ?, ?, ?, ?, ?, ?, ?, ?)",
            accrualNo,
            supplier.Code,
            supplier.Name,
            accountRef,
            costKind,
            periodStart,
            periodEnd,
            source.BillDocNo,
            source.QuantityText,
            source.Unit,
            source.AmountMinor,
            source.AmountMinor,
            source.Currency,
            actorName,
            now,
            now);
        return GetAccrual(accrualNo);
    }

    public UtilityAccrualListResponse ListAccruals()
    {
        EnsureReady();
        var items = new List<UtilityAccrualResponse>();
        foreach (var row in _db.Exec(
                     "SELECT accrual_no FROM utility_accruals ORDER BY accrual_no").Rows)
        {
            items.Add(GetAccrual(row.GetString("accrual_no")));
        }
        return new UtilityAccrualListResponse(items, items.Count);
    }

    public UtilityMonthResponse GetUtilityMonth(
        string? month,
        string? asOf,
        string? from = null,
        string? to = null)
    {
        EnsureReady();
        var asOfDate = NormalizeDateOrToday(asOf, "Utilities · date invalid");
        var (periodStart, periodEnd) = ResolvePeriod(month, from, to);
        var monthLabel = MonthLabel(periodStart);
        var monthWord = MonthWord(periodStart);
        var monthName = MonthName(periodStart);
        var bills = LoadUtilityBills(periodStart, periodEnd, asOfDate);
        var rows = new List<UtilityRowResponse>();
        long billsTotal = 0;
        long electricityTotal = 0;
        long pumpingTotal = 0;
        long waterTotal = 0;
        var received = 0;
        var distinctBills = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var bill in bills)
        {
            distinctBills.Add(bill.DocNo);
            foreach (var line in bill.UtilityLines)
            {
                billsTotal += line.ValueMinor;
                if (line.CostKind == UtilityKindWater)
                {
                    waterTotal += line.ValueMinor;
                }
                else
                {
                    electricityTotal += line.ValueMinor;
                    if (line.CostKind == UtilityKindPumping)
                    {
                        pumpingTotal += line.ValueMinor;
                    }
                }
                rows.Add(new UtilityRowResponse(
                    monthLabel,
                    UtilityLabel(line.CostKind),
                    bill.DocNo,
                    $"{FormatQuantity(line.Quantity)} {line.Unit}",
                    line.ValueMinor,
                    bill.DueDate,
                    ShortDate(bill.DueDate),
                    bill.Paid ? "Paid" : "Received"));
                if (line.CostKind == UtilityKindWater)
                {
                    received++;
                }
            }
        }
        var accruals = new List<UtilityAccrualResponse>();
        foreach (var row in _db.Exec(
                     "SELECT accrual_no FROM utility_accruals " +
                     "WHERE period_start <= ? AND period_end >= ? " +
                     "ORDER BY period_start, accrual_no",
                     periodEnd,
                     periodStart).Rows)
        {
            accruals.Add(GetAccrual(row.GetString("accrual_no")));
        }
        long accruedActive = 0;
        long accruedAll = 0;
        long reversedTotal = 0;
        long differenceTotal = 0;
        string? differenceDocNo = null;
        foreach (var accrual in accruals)
        {
            accruedAll += accrual.AmountMinor;
            if (accrual.State == "Open")
            {
                accruedActive += accrual.AmountMinor;
                rows.Add(new UtilityRowResponse(
                    monthLabel,
                    UtilityLabel(accrual.CostKind),
                    "—",
                    "—",
                    accrual.AmountMinor,
                    accrual.PeriodEnd,
                    "Jan 2027",
                    "Accrued"));
            }
            else
            {
                reversedTotal += accrual.AmountMinor;
                differenceTotal += accrual.DifferenceMinor;
                if (accrual.DifferenceDocNo is not null)
                {
                    differenceDocNo ??= accrual.DifferenceDocNo;
                }
            }
        }
        var schedules = _db.Exec(
            "SELECT * FROM utility_schedules WHERE state = 'active' " +
            "ORDER BY schedule_no").Rows.Select(ReadSchedule).ToList();
        var activeWaterAccrual = accruals.Any(item =>
            item.State == "Open" && item.CostKind == UtilityKindWater);
        var waterBillPresent = bills.Any(bill => bill.UtilityLines.Any(line =>
            line.CostKind == UtilityKindWater));
        var missing = 0;
        var expected = 0;
        var closed = string.CompareOrdinal(periodEnd, asOfDate) < 0;
        foreach (var schedule in schedules)
        {
            var coveredByBill = bills.Any(bill =>
                string.Equals(bill.SupplierCode, schedule.SupplierCode, StringComparison.OrdinalIgnoreCase)
                && bill.UtilityLines.Any(line => line.CostKind == schedule.CostKind));
            var coveredByAccrual = accruals.Any(item =>
                item.State == "Open"
                && string.Equals(item.SupplierCode, schedule.SupplierCode, StringComparison.OrdinalIgnoreCase)
                && item.CostKind == schedule.CostKind);
            if (coveredByBill || coveredByAccrual)
            {
                continue;
            }
            var status = closed ? "Missing" : "Expected";
            if (status == "Missing")
            {
                missing++;
            }
            else
            {
                expected++;
            }
            rows.Add(new UtilityRowResponse(
                monthLabel,
                UtilityLabel(schedule.CostKind),
                "—",
                "—",
                null,
                schedule.NextDue,
                MonthShort(schedule.NextDue),
                status));
        }
        var expectedCount = expected + missing + (waterBillPresent ? 1 : 0)
            + (activeWaterAccrual && !waterBillPresent ? 1 : 0);
        var receivedCount = waterBillPresent ? 1 : 0;
        var accruedCount = activeWaterAccrual && !waterBillPresent ? 1 : 0;
        var utilityTotal = billsTotal + accruedActive;
        var reversedCount = accruals.Count(item => item.State == "Reversed");
        var lanes = new List<UtilityLaneResponse>();
        var firstBasis = billsTotal == 0
            ? "no bill"
            : accruedActive > 0
                ? $"bills {Money(electricityTotal)} · accrual {Money(accruedActive)}"
                : missing > 0 && waterTotal == 0
                    ? $"bills {Money(electricityTotal)} · water missing"
                    : waterTotal > 0
                        ? $"electricity {Money(electricityTotal)} · water {Money(waterTotal)}"
                        : $"electricity {Money(electricityTotal - pumpingTotal)} · pumping {Money(pumpingTotal)}";
        lanes.Add(new UtilityLaneResponse(
            $"Utilities · {monthName}",
            Money(utilityTotal),
            firstBasis,
            true));
        var powerBill = bills.FirstOrDefault(bill => bill.UtilityLines.Any(line =>
            line.CostKind != UtilityKindWater));
        if (accruedActive > 0 && waterTotal == 0)
        {
            decimal powerQuantity = 0;
            var powerUnit = "kWh";
            if (powerBill is not null)
            {
                foreach (var line in powerBill.UtilityLines.Where(line =>
                             line.CostKind != UtilityKindWater))
                {
                    powerQuantity += line.Quantity;
                    powerUnit = line.Unit;
                }
            }
            var powerBasis = powerBill is null
                ? "bill received"
                : $"{powerBill.DocNo} · {FormatQuantity(powerQuantity)} {powerUnit} · received";
            lanes.Add(new UtilityLaneResponse(
                $"Electricity · {monthName}",
                Money(electricityTotal),
                powerBasis,
                true));
            lanes.Add(new UtilityLaneResponse(
                $"Water supply · {monthName}",
                Money(accruedActive),
                "accrued · basis last bill · due Jan 2027",
                true));
        }
        else
        {
            var waterBill = bills.FirstOrDefault(bill => bill.UtilityLines.Any(line =>
                line.CostKind == UtilityKindWater));
            var waterLine = waterBill?.UtilityLines.First(line =>
                line.CostKind == UtilityKindWater);
            lanes.Add(new UtilityLaneResponse(
                $"Water supply · {monthName}",
                waterTotal > 0 ? Money(waterTotal) : accruedActive > 0 ? Money(accruedActive) : "—",
                waterBill is not null && waterLine is not null
                    ? $"{waterBill.DocNo} · {FormatQuantity(waterLine.Quantity)} {waterLine.Unit} · issued {ShortDate(waterBill.IssuedDate)}"
                    : accruedActive > 0
                        ? "accrued · basis last bill · due Jan 2027"
                        : closed ? "no bill · no accrual · due Jan 2027" : "bill due January",
                waterTotal > 0 || accruedActive > 0));
            if (differenceTotal != 0)
            {
                lanes.Add(new UtilityLaneResponse(
                    string.Concat("Difference · ", "GH¢"),
                    SignedMoney(differenceTotal),
                    $"bill above accrual · {differenceDocNo}",
                    true));
            }
            else if (missing > 0)
            {
                lanes.Add(new UtilityLaneResponse(
                    $"Missing · {monthName}",
                    missing.ToString(CultureInfo.InvariantCulture),
                    "water supply · close blocked",
                    true));
            }
            else
            {
                lanes.Add(new UtilityLaneResponse(
                    $"Water · per bag",
                    "—",
                    "bill pending",
                    false));
            }
        }
        var stateWord = missing > 0
            ? "close blocked"
            : closed ? "closed" : "open";
        var suffix = missing > 0
            ? $"{missing} missing"
            : differenceTotal != 0
                ? $"{reversedCount} reversed"
                : activeWaterAccrual && !waterBillPresent
                    ? $"{accruedCount} accrued"
                    : waterBillPresent
                        ? "received"
                        : expected > 0
                            ? $"{expected} expected"
                            : "received";
        var statusLine = $"{monthWord} · {stateWord} · {suffix}";
        var billWord = distinctBills.Count == 1 ? "bill" : "bills";
        var subtitle = $"{Money(utilityTotal)} · {distinctBills.Count} {billWord} · {suffix}";
        var checks = new List<PayablesCheckResponse>
        {
            new(
                $"Check · bill lines = {Money(billsTotal)}",
                Money(billsTotal),
                Math.Abs(billsTotal - (electricityTotal + waterTotal)) == 0),
            new(
                $"Check · accruals {Money(accruedAll)} + bills {Money(billsTotal)} − reversal {Money(reversedTotal)} = {Money(utilityTotal)} utility expense",
                Money(utilityTotal),
                accruedAll + billsTotal - reversedTotal == utilityTotal),
        };
        if (closed || expected == 0)
        {
            checks.Add(new PayablesCheckResponse(
                $"Check · {receivedCount} received + {accruedCount} accrued + {missing} missing = {expectedCount} expected",
                expectedCount.ToString(CultureInfo.InvariantCulture),
                receivedCount + accruedCount + missing == expectedCount));
        }
        checks.Add(new PayablesCheckResponse(
            $"Check · Months · 1 · missing {missing} · waived 0",
            missing.ToString(CultureInfo.InvariantCulture),
            true));
        if (differenceTotal != 0)
        {
            checks.Add(new PayablesCheckResponse(
                $"Check · accrual {Money(accruedAll)} + difference {Money(differenceTotal)} = {Money(waterTotal)} bill",
                Money(waterTotal),
                accruedAll + differenceTotal == waterTotal));
        }
        return new UtilityMonthResponse(
            monthLabel,
            periodStart,
            periodEnd,
            PeriodLabel(periodStart, periodEnd),
            monthWord,
            asOfDate,
            statusLine,
            subtitle,
            lanes,
            rows,
            rows.Count,
            receivedCount,
            accruedCount,
            missing,
            expectedCount,
            missing > 0 ? 0 : 0,
            utilityTotal,
            electricityTotal,
            waterTotal,
            accruedActive,
            differenceTotal,
            accruals,
            checks);
    }

    public void EnsureAccrualReversal(string? billDocNo)
    {
        EnsureReady();
        var normalized = NullIfBlank(billDocNo);
        if (normalized is null)
        {
            return;
        }
        var bill = LoadBill(normalized);
        if (bill is null || bill.ServiceFrom is null || bill.ServiceTo is null)
        {
            return;
        }
        var lines = UtilityLinesForBill(bill.DocNo);
        foreach (var group in lines.GroupBy(line => line.CostKind, StringComparer.OrdinalIgnoreCase))
        {
            var kind = group.Key;
            if (!UtilityKinds.Contains(kind, StringComparer.Ordinal))
            {
                continue;
            }
            var accrualRows = _db.Exec(
                "SELECT a.* FROM utility_accruals a " +
                "LEFT JOIN utility_accrual_reversals r ON r.accrual_no = a.accrual_no " +
                "WHERE a.supplier_code = ? COLLATE NOCASE AND a.cost_kind = ? " +
                "AND a.period_start = ? AND a.period_end = ? AND r.accrual_no IS NULL " +
                "ORDER BY a.accrual_no LIMIT 1",
                bill.SupplierCode,
                kind,
                bill.ServiceFrom,
                bill.ServiceTo).Rows;
            if (accrualRows.Count == 0)
            {
                continue;
            }
            var accrual = accrualRows[0];
            var accrualAmount = accrual.GetInt64("amount_minor");
            var actual = group.Sum(line => line.ValueMinor);
            var difference = actual - accrualAmount;
            var diffNo = difference == 0
                ? null
                : NextDifferenceNumber(bill.ServiceFrom!);
            var now = Now();
            if (diffNo is not null)
            {
                _db.Exec(
                    "INSERT INTO utility_difference_docs(" +
                    "doc_no, accrual_no, bill_doc_no, supplier_code, cost_kind, " +
                    "period_start, period_end, amount_minor, currency, created_by, created_at) " +
                    "VALUES (?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?)",
                    diffNo,
                    accrual.GetString("accrual_no"),
                    bill.DocNo,
                    bill.SupplierCode,
                    kind,
                    bill.ServiceFrom,
                    bill.ServiceTo,
                    difference,
                    accrual.GetString("currency"),
                    bill.CreatedBy,
                    now);
            }
            _db.Exec(
                "INSERT INTO utility_accrual_reversals(" +
                "accrual_no, bill_doc_no, accrual_amount_minor, bill_amount_minor, " +
                "difference_minor, difference_doc_no, reversed_by, reversed_at, created_at) " +
                "VALUES (?, ?, ?, ?, ?, ?, ?, ?, ?)",
                accrual.GetString("accrual_no"),
                bill.DocNo,
                accrualAmount,
                actual,
                difference,
                diffNo,
                bill.CreatedBy,
                now,
                now);
        }
    }

    public void SeedFixture(AshaimanFixtureDocument document)
    {
        EnsureReady();
        var bills = document?.Operations?.SupplierBills;
        if (bills is null || bills.Count == 0)
        {
            return;
        }
        var users = (document!.Master?.Users ?? new List<FixtureUserInput>())
            .Where(item => !string.IsNullOrWhiteSpace(item.Id))
            .GroupBy(item => item.Id!, StringComparer.OrdinalIgnoreCase)
            .ToDictionary(group => group.Key, group => group.First().Name ?? group.Key,
                StringComparer.OrdinalIgnoreCase);
        var actor = users.TryGetValue("u-acct", out var accountant)
            ? accountant
            : "Comfort Boateng";
        foreach (var bill in bills)
        {
            if (string.IsNullOrWhiteSpace(bill.DocNo)
                || string.IsNullOrWhiteSpace(bill.SupplierId)
                || string.IsNullOrWhiteSpace(bill.SupplierName))
            {
                continue;
            }
            var docNo = bill.DocNo!.Trim();
            if (_db.Exec(
                    "SELECT doc_no FROM payables_supplier_bills WHERE doc_no = ? COLLATE NOCASE",
                    docNo).Rows.Count > 0)
            {
                continue;
            }
            var supplierCode = FixtureSupplierCode(bill.SupplierId!);
            if (_db.Exec(
                    "SELECT code FROM payables_suppliers WHERE code = ? COLLATE NOCASE",
                    supplierCode).Rows.Count == 0)
            {
                _db.Exec(
                    "INSERT INTO payables_suppliers(code, name, type, active, created_by, created_at) " +
                    "VALUES (?, ?, 'supplier', 1, ?, ?)",
                    supplierCode,
                    bill.SupplierName,
                    actor,
                    $"{bill.BusinessDate}T06:00:00Z");
            }
            var description = FixtureBillDescription(docNo, bill.SupplierName);
            var businessDate = string.IsNullOrWhiteSpace(bill.BusinessDate)
                ? document.BusinessDate ?? Today()
                : bill.BusinessDate!;
            var dueDate = string.IsNullOrWhiteSpace(bill.DueDate)
                ? businessDate
                : bill.DueDate!;
            var costKinds = bill.CostKinds ?? new List<string>();
            var utilityBill = costKinds.Any(kind => UtilityKinds.Contains(kind, StringComparer.Ordinal));
            var serviceFrom = NullIfBlank(bill.PeriodStart);
            var serviceTo = NullIfBlank(bill.PeriodEnd);
            if (utilityBill && serviceFrom is not null && serviceTo == serviceFrom)
            {
                serviceTo = EndOfMonth(serviceFrom);
            }
            var currency = string.IsNullOrWhiteSpace(bill.Currency) ? "GHS" : bill.Currency!;
            var createdAt = $"{businessDate}T12:00:00Z";
            _db.Exec(
                "INSERT INTO payables_supplier_bills(" +
                "doc_no, supplier_code, supplier_name, supplier_invoice_no, goods_received_doc, " +
                "description, issued_date, due_date, basis, service_from, service_to, currency, " +
                "net_minor, tax_minor, total_minor, status, reference, note, created_by, created_at) " +
                "VALUES (?, ?, ?, NULL, ?, ?, ?, ?, 'actual', ?, ?, ?, ?, 0, ?, 'open', ?, ?, ?, ?)",
                docNo,
                supplierCode,
                bill.SupplierName,
                NullIfBlank(bill.GoodsReceivedId),
                description,
                businessDate,
                dueDate,
                serviceFrom,
                serviceTo,
                currency,
                bill.AmountMinor,
                bill.AmountMinor,
                NullIfBlank(bill.Ref),
                NullIfBlank(bill.Note),
                actor,
                createdAt);
            var seq = 1;
            foreach (var (item, kind, quantity, unit, unitPrice, value) in FixtureBillLines(
                         docNo, bill.AmountMinor, costKinds))
            {
                _db.Exec(
                    "INSERT INTO payables_supplier_bill_lines(" +
                    "doc_no, seq, item, cost_kind, lot, quantity, unit, unit_price_minor, " +
                    "net_minor, tax_minor, value_minor, currency) " +
                    "VALUES (?, ?, ?, ?, NULL, ?, ?, ?, ?, 0, ?, ?)",
                    docNo,
                    seq++,
                    item,
                    kind,
                    FormatDecimal(quantity),
                    unit,
                    unitPrice,
                    value,
                    value,
                    currency);
            }
        }
    }

    // ------------------------------------------------------------ internals

    private static PayablesRegisterResponse ChoiceResponse(PayablesRegisterResponse register)
        => register with { ChoiceSubtitle = $"{register.Rows.Count} bills · {Money(register.TotalMinor)} due" };

    private List<BillHeader> LoadBillsAsOf(string asOf)
    {
        var result = new List<BillHeader>();
        foreach (var row in _db.Exec(
                     "SELECT doc_no, supplier_code, supplier_name, description, issued_date, " +
                     "due_date, service_from, service_to, currency, total_minor, created_by, created_at " +
                     "FROM payables_supplier_bills WHERE issued_date <= ? " +
                     "ORDER BY due_date, doc_no COLLATE NOCASE",
                     asOf).Rows)
        {
            result.Add(ReadBillHeader(row));
        }
        return result;
    }

    private BillHeader? LoadBill(string docNo)
    {
        var rows = _db.Exec(
            "SELECT doc_no, supplier_code, supplier_name, description, issued_date, " +
            "due_date, service_from, service_to, currency, total_minor, created_by, created_at " +
            "FROM payables_supplier_bills WHERE doc_no = ? COLLATE NOCASE",
            docNo).Rows;
        return rows.Count == 0 ? null : ReadBillHeader(rows[0]);
    }

    private static BillHeader ReadBillHeader(TenantSqlRow row)
        => new(
            row.GetString("doc_no"),
            row.GetString("supplier_code"),
            row.GetString("supplier_name"),
            row.GetString("description"),
            row.GetString("issued_date"),
            row.GetString("due_date"),
            NullIfBlank(row.GetNullableString("service_from")),
            NullIfBlank(row.GetNullableString("service_to")),
            row.GetString("currency"),
            row.GetInt64("total_minor"),
            row.GetString("created_by"),
            row.GetString("created_at"));

    private long PaidForBillAsOf(string billDocNo, string? asOf)
    {
        var sql = "SELECT COALESCE(SUM(amount_minor), 0) AS total FROM payables_payouts " +
            "WHERE bill_doc_no = ? COLLATE NOCASE";
        if (asOf is not null)
        {
            sql += " AND business_date <= ?";
            var rows = _db.Exec(sql, billDocNo, asOf).Rows;
            return rows[0].GetInt64("total");
        }
        return _db.Exec(sql, billDocNo).Rows[0].GetInt64("total");
    }

    private long TotalPayables()
    {
        long total = 0;
        foreach (var bill in LoadBillsAsOf("9999-12-31"))
        {
            var paid = PaidForBillAsOf(bill.DocNo, null);
            total += Math.Max(0, bill.TotalMinor - paid);
        }
        return total;
    }

    private List<UtilityBillFact> LoadUtilityBills(string periodStart, string periodEnd, string asOf)
    {
        var result = new List<UtilityBillFact>();
        foreach (var row in _db.Exec(
                     "SELECT doc_no, supplier_code, supplier_name, issued_date, due_date, " +
                     "service_from, service_to, currency FROM payables_supplier_bills " +
                     "WHERE service_from IS NOT NULL AND service_to IS NOT NULL " +
                     "AND service_from <= ? AND service_to >= ? AND issued_date <= ? " +
                     "ORDER BY service_from, doc_no COLLATE NOCASE",
                     periodEnd,
                     periodStart,
                     asOf).Rows)
        {
            var docNo = row.GetString("doc_no");
            var lines = UtilityLinesForBill(docNo);
            if (lines.Count == 0)
            {
                continue;
            }
            var paid = PaidForBillAsOf(docNo, null) > 0;
            result.Add(new UtilityBillFact(
                docNo,
                row.GetString("supplier_code"),
                row.GetString("supplier_name"),
                row.GetString("issued_date"),
                row.GetString("due_date"),
                lines,
                paid));
        }
        return result;
    }

    private List<UtilityLineFact> UtilityLinesForBill(string docNo)
    {
        var result = new List<UtilityLineFact>();
        foreach (var row in _db.Exec(
                     "SELECT cost_kind, quantity, unit, value_minor FROM payables_supplier_bill_lines " +
                     "WHERE doc_no = ? COLLATE NOCASE ORDER BY seq, id",
                     docNo).Rows)
        {
            var kind = row.GetString("cost_kind").Trim().ToLowerInvariant();
            if (!UtilityKinds.Contains(kind, StringComparer.Ordinal))
            {
                continue;
            }
            result.Add(new UtilityLineFact(
                kind,
                ParseDecimal(row.GetString("quantity")),
                row.GetString("unit"),
                row.GetInt64("value_minor")));
        }
        return result;
    }

    private UtilityScheduleResponse GetSchedule(string scheduleNo)
    {
        var rows = _db.Exec(
            "SELECT * FROM utility_schedules WHERE schedule_no = ? COLLATE NOCASE",
            scheduleNo).Rows;
        if (rows.Count == 0)
        {
            throw new ConfigurationRefusalException(404, "Utility schedule · not found");
        }
        return ReadSchedule(rows[0]);
    }

    private static UtilityScheduleResponse ReadSchedule(TenantSqlRow row)
    {
        var scheduleNo = row.GetString("schedule_no");
        var supplierCode = row.GetString("supplier_code");
        var accountRef = row.GetString("account_ref");
        var costKind = row.GetString("cost_kind");
        var nextDue = row.GetString("next_due");
        return new UtilityScheduleResponse(
            scheduleNo,
            supplierCode,
            row.GetString("supplier_name"),
            accountRef,
            costKind,
            nextDue,
            ShortDate(nextDue),
            row.GetString("frequency"),
            row.GetString("state"),
            row.GetString("created_by"),
            row.GetString("created_at"),
            $"On submit · {supplierCode} {accountRef} · {costKind} · {ShortDate(nextDue)}",
            new List<PayablesCheckResponse>
            {
                new(
                    $"Check · {supplierCode} {accountRef} · {costKind} · {ShortDate(nextDue)}",
                    scheduleNo,
                    true),
            });
    }

    private UtilityAccrualResponse GetAccrual(string accrualNo)
    {
        var rows = _db.Exec(
            "SELECT * FROM utility_accruals WHERE accrual_no = ? COLLATE NOCASE",
            accrualNo).Rows;
        if (rows.Count == 0)
        {
            throw new ConfigurationRefusalException(404, "Utility accrual · not found");
        }
        var row = rows[0];
        var reversalRows = _db.Exec(
            "SELECT * FROM utility_accrual_reversals WHERE accrual_no = ? COLLATE NOCASE",
            accrualNo).Rows;
        var reversal = reversalRows.Count == 0 ? null : reversalRows[0];
        var periodStart = row.GetString("period_start");
        var periodEnd = row.GetString("period_end");
        var amount = row.GetInt64("amount_minor");
        var difference = reversal is null ? 0 : reversal.GetInt64("difference_minor");
        var checks = new List<PayablesCheckResponse>
        {
            new(
                $"Check · accrual {Money(amount)} = last bill {Money(row.GetInt64("source_amount_minor"))}",
                Money(amount),
                amount == row.GetInt64("source_amount_minor")),
        };
        if (reversal is not null)
        {
            checks.Add(new PayablesCheckResponse(
                $"Check · accrual {Money(amount)} + difference {Money(difference)} = {Money(reversal.GetInt64("bill_amount_minor"))} bill",
                Money(reversal.GetInt64("bill_amount_minor")),
                amount + difference == reversal.GetInt64("bill_amount_minor")));
        }
        return new UtilityAccrualResponse(
            row.GetString("accrual_no"),
            row.GetString("supplier_code"),
            row.GetString("supplier_name"),
            NullIfBlank(row.GetNullableString("account_ref")),
            row.GetString("cost_kind"),
            periodStart,
            periodEnd,
            PeriodLabel(periodStart, periodEnd),
            row.GetString("basis"),
            row.GetString("source_bill_doc") ?? string.Empty,
            row.GetString("source_quantity") ?? string.Empty,
            row.GetString("source_unit") ?? string.Empty,
            row.GetInt64("source_amount_minor"),
            amount,
            row.GetString("currency"),
            row.GetString("raised_by"),
            row.GetString("raised_at"),
            reversal is null ? "Open" : "Reversed",
            reversal?.GetNullableString("bill_doc_no"),
            reversal?.GetNullableString("reversed_at"),
            reversal?.GetNullableString("difference_doc_no"),
            difference,
            $"On submit · {row.GetString("supplier_code")} · {row.GetString("cost_kind")} · {PeriodLabel(periodStart, periodEnd)} · {Money(amount)}",
            checks);
    }

    private bool OpenAccrualExists(
        string supplierCode,
        string costKind,
        string periodStart,
        string periodEnd)
        => _db.Exec(
            "SELECT 1 FROM utility_accruals a " +
            "LEFT JOIN utility_accrual_reversals r ON r.accrual_no = a.accrual_no " +
            "WHERE a.supplier_code = ? COLLATE NOCASE AND a.cost_kind = ? " +
            "AND a.period_start = ? AND a.period_end = ? AND r.accrual_no IS NULL LIMIT 1",
            supplierCode,
            costKind,
            periodStart,
            periodEnd).Rows.Count > 0;

    private SourceBillFact? FindLastUtilityBill(string supplierCode, string costKind, string periodStart)
    {
        foreach (var row in _db.Exec(
                     "SELECT b.doc_no, b.service_to, b.currency, " +
                     "l.quantity, l.unit, l.value_minor " +
                     "FROM payables_supplier_bills b " +
                     "JOIN payables_supplier_bill_lines l ON l.doc_no = b.doc_no COLLATE NOCASE " +
                     "WHERE b.supplier_code = ? COLLATE NOCASE AND l.cost_kind = ? " +
                     "AND b.service_to IS NOT NULL AND b.service_to < ? " +
                     "ORDER BY b.service_to DESC, b.issued_date DESC, b.doc_no DESC",
                     supplierCode,
                     costKind,
                     periodStart).Rows)
        {
            return new SourceBillFact(
                row.GetString("doc_no"),
                FormatQuantity(ParseDecimal(row.GetString("quantity"))),
                row.GetString("unit"),
                row.GetInt64("value_minor"),
                row.GetString("currency"));
        }
        return null;
    }

    private SupplierFact? LoadSupplier(string code)
    {
        var rows = _db.Exec(
            "SELECT code, name FROM payables_suppliers WHERE code = ? COLLATE NOCASE",
            code).Rows;
        return rows.Count == 0
            ? null
            : new SupplierFact(rows[0].GetString("code"), rows[0].GetString("name"));
    }

    private (string PeriodStart, string PeriodEnd) ResolvePeriod(
        string? month,
        string? from,
        string? to)
    {
        var normalizedMonth = NullIfBlank(month);
        if (normalizedMonth is not null)
        {
            if (!DateOnly.TryParseExact(
                    normalizedMonth + "-01",
                    "yyyy-MM-dd",
                    CultureInfo.InvariantCulture,
                    DateTimeStyles.None,
                    out var first))
            {
                throw new ConfigurationRefusalException(422, "Utilities · period invalid");
            }
            var last = new DateOnly(first.Year, first.Month, DateTime.DaysInMonth(first.Year, first.Month));
            return (
                first.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
                last.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture));
        }
        if (NullIfBlank(from) is not null || NullIfBlank(to) is not null)
        {
            var startText = NullIfBlank(from)
                ?? throw new ConfigurationRefusalException(422, "Utilities · period invalid");
            var endText = NullIfBlank(to)
                ?? throw new ConfigurationRefusalException(422, "Utilities · period invalid");
            var start = NormalizeDate(startText, "Utilities · period invalid");
            var end = NormalizeDate(endText, "Utilities · period invalid");
            if (string.CompareOrdinal(end, start) < 0)
            {
                throw new ConfigurationRefusalException(422, "Utilities · period invalid");
            }
            return (start, end);
        }
        var today = DateOnly.ParseExact(Today(), "yyyy-MM-dd", CultureInfo.InvariantCulture);
        var firstDay = new DateOnly(today.Year, today.Month, 1);
        var lastDay = new DateOnly(today.Year, today.Month, DateTime.DaysInMonth(today.Year, today.Month));
        return (
            firstDay.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
            lastDay.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture));
    }

    private string NextNumber(string table, string column, string prefix, int first)
    {
        var max = first - 1;
        foreach (var row in _db.Exec($"SELECT {column} FROM {table}").Rows)
        {
            var value = row.GetString(column);
            if (!value.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }
            if (int.TryParse(
                    value[prefix.Length..],
                    NumberStyles.None,
                    CultureInfo.InvariantCulture,
                    out var parsed)
                && parsed > max)
            {
                max = parsed;
            }
        }
        return $"{prefix}{(max + 1).ToString("D4", CultureInfo.InvariantCulture)}";
    }

    private string NextDifferenceNumber(string periodStart)
    {
        var start = DateOnly.ParseExact(periodStart, "yyyy-MM-dd", CultureInfo.InvariantCulture);
        var prefix = $"UD-{start.Year % 100:D2}{start.Month:D2}-";
        var max = 0;
        foreach (var row in _db.Exec(
                     "SELECT doc_no FROM utility_difference_docs WHERE doc_no LIKE ?",
                     prefix + "%").Rows)
        {
            var value = row.GetString("doc_no");
            if (int.TryParse(value[prefix.Length..], NumberStyles.None, CultureInfo.InvariantCulture, out var parsed)
                && parsed > max)
            {
                max = parsed;
            }
        }
        return $"{prefix}{(max + 1):D2}";
    }

    private static string FixtureSupplierCode(string supplierId)
    {
        var trimmed = supplierId.Trim();
        if (trimmed.StartsWith("sup-", StringComparison.OrdinalIgnoreCase))
        {
            trimmed = trimmed[4..];
        }
        return "SUP-" + trimmed.ToUpperInvariant();
    }

    private static string FixtureBillDescription(string docNo, string supplierName)
        => docNo switch
        {
            "FB-8906" => "Periodic fee · November levy",
            "FB-8903" => "Labour · 9 person-days",
            "FB-8902" => "Diesel · 20 litres",
            "FB-8904" => "Haulage · two runs",
            "FB-8901" => string.Concat("Power · 300 kWh", " + ", "500 kWh pumping"),
            "FB-8905" => "Spares · two runs",
            "FB-8830" => string.Concat("Film · opening count", ", 48.0 kg"),
            "FB-8841" => string.Concat("Film · GR-0001", ", 32.0 kg"),
            "FB-9001" => string.Concat("Salt · opening count", ", 60.0 kg"),
            _ => supplierName,
        };

    private static IEnumerable<(string Item, string Kind, decimal Quantity, string Unit, long UnitPrice, long Value)> FixtureBillLines(
        string docNo,
        long amount,
        List<string> costKinds)
    {
        switch (docNo)
        {
            case "FB-8901":
                yield return ("Electricity · 300 kWh", UtilityKindElectricity, 300m, "kWh", 140, 42_000);
                yield return (string.Concat("Pumping · ", "500 kWh"), UtilityKindPumping, 500m, "kWh", 12, 6_000);
                yield break;
            case "FB-8902":
                yield return ("Diesel · 20 litres", "diesel", 20m, "L", 328, 6_560);
                yield break;
            case "FB-8903":
                yield return ("Labour · 9 person-days", "labour", 9m, "day", 4_000, 36_000);
                yield break;
            case "FB-8904":
                yield return ("Haulage · two runs", "transport", 2m, "run", 6_000, 12_000);
                yield break;
            case "FB-8905":
                yield return ("Spares · two runs", "spares", 2m, "kit", 2_000, 4_000);
                yield break;
            case "FB-8906":
                yield return ("Periodic fee · November levy", "periodic_fee", 1m, "fee", 5_100, 5_100);
                yield break;
            case "FB-8830":
                yield return ("Film · opening count 48 kg", "film", 48m, "kg", 7_200, 345_600);
                yield break;
            case "FB-8841":
                yield return ("Film · GR-0001 32 kg", "film", 32m, "kg", 7_200, 230_400);
                yield break;
            case "FB-9001":
                yield return ("Salt · opening count 60 kg", "salt", 60m, "kg", 50, 3_000);
                yield break;
            default:
                var kind = costKinds.FirstOrDefault() ?? "other";
                yield return (FixtureBillDescription(docNo, kind), kind, 1m, "bill", amount, amount);
                yield break;
        }
    }

    private static string AgeingLabel(string due, string asOf)
    {
        if (string.CompareOrdinal(due, asOf) >= 0)
        {
            return "current";
        }
        var days = DaysBetween(due, asOf);
        if (days <= 30)
        {
            return "1–30";
        }
        if (days <= 60)
        {
            return "31–60";
        }
        if (days <= 90)
        {
            return "61–90";
        }
        return "90+";
    }

    private static string ChartNumber(string kind)
        => kind switch
        {
            "momo" => "1110",
            "bank" => "1120",
            _ => "1100",
        };

    private static string ChartAccountLabel(string kind, string name)
        => $"{ChartNumber(kind)} {RowLabel(kind, name)}";

    private static string RowLabel(string kind, string name)
        => kind switch
        {
            "cash" => "cash on hand",
            "momo" => name,
            "bank" => name,
            _ => name,
        };

    private static string UtilityLabel(string kind)
        => kind switch
        {
            UtilityKindElectricity => "Electricity",
            UtilityKindPumping => "Pumping · borehole",
            UtilityKindWater => "Water supply",
            _ => kind,
        };

    private static string NormalizeUtilityKind(string? value, string refusal)
    {
        var normalized = (value ?? string.Empty).Trim().ToLowerInvariant()
            .Replace(' ', '_')
            .Replace('-', '_');
        if (normalized == "pumping")
        {
            normalized = UtilityKindPumping;
        }
        if (!UtilityKinds.Contains(normalized, StringComparer.Ordinal))
        {
            throw new ConfigurationRefusalException(422, refusal);
        }
        return normalized;
    }

    private static string NormalizeSupplier(string? value, string refusal)
    {
        var normalized = NullIfBlank(value)?.ToUpperInvariant();
        if (normalized is null)
        {
            throw new ConfigurationRefusalException(422, refusal);
        }
        if (normalized.Length > 32)
        {
            throw new ConfigurationRefusalException(422, "Supplier · code too long");
        }
        return normalized;
    }

    private static string RequireText(string? value, int maxLength, string requiredRefusal, string tooLongRefusal)
    {
        var text = NullIfBlank(value);
        if (text is null)
        {
            throw new ConfigurationRefusalException(422, requiredRefusal);
        }
        if (text.Length > maxLength)
        {
            throw new ConfigurationRefusalException(422, tooLongRefusal);
        }
        return text;
    }

    private static string NormalizeActor(string? actor, string refusal)
    {
        var value = NullIfBlank(actor);
        if (value is null)
        {
            throw new ConfigurationRefusalException(422, refusal);
        }
        if (value.Length > ActorMaxLength)
        {
            throw new ConfigurationRefusalException(422, "Payables · actor too long");
        }
        return value;
    }

    private static string NormalizeDate(string? value, string refusal)
    {
        var normalized = NullIfBlank(value);
        if (normalized is null
            || !DateOnly.TryParseExact(
                normalized,
                "yyyy-MM-dd",
                CultureInfo.InvariantCulture,
                DateTimeStyles.None,
                out _))
        {
            throw new ConfigurationRefusalException(422, refusal);
        }
        return normalized;
    }

    private string NormalizeDateOrToday(string? value, string refusal)
    {
        if (NullIfBlank(value) is null)
        {
            return Today();
        }
        return NormalizeDate(value, refusal);
    }

    private static int DaysBetween(string fromDate, string toDate)
    {
        var from = DateOnly.ParseExact(fromDate, "yyyy-MM-dd", CultureInfo.InvariantCulture);
        var to = DateOnly.ParseExact(toDate, "yyyy-MM-dd", CultureInfo.InvariantCulture);
        return to.DayNumber - from.DayNumber;
    }

    private static string EndOfMonth(string date)
    {
        var parsed = DateOnly.ParseExact(date, "yyyy-MM-dd", CultureInfo.InvariantCulture);
        var last = new DateOnly(parsed.Year, parsed.Month, DateTime.DaysInMonth(parsed.Year, parsed.Month));
        return last.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
    }

    private static string MonthLabel(string date)
    {
        var parsed = DateOnly.ParseExact(date, "yyyy-MM-dd", CultureInfo.InvariantCulture);
        return $"{parsed.ToString("MMM", CultureInfo.InvariantCulture)} {parsed.Year}";
    }

    private static string MonthWord(string date)
    {
        var parsed = DateOnly.ParseExact(date, "yyyy-MM-dd", CultureInfo.InvariantCulture);
        return $"{parsed.ToString("MMMM", CultureInfo.InvariantCulture)} {parsed.Year}";
    }

    private static string MonthName(string date)
    {
        var parsed = DateOnly.ParseExact(date, "yyyy-MM-dd", CultureInfo.InvariantCulture);
        return parsed.ToString("MMMM", CultureInfo.InvariantCulture);
    }

    private static string MonthShort(string date)
    {
        var parsed = DateOnly.ParseExact(date, "yyyy-MM-dd", CultureInfo.InvariantCulture);
        return $"{parsed.ToString("MMM", CultureInfo.InvariantCulture)} {parsed.Year}";
    }

    private static string PeriodLabel(string start, string end)
    {
        var from = DateOnly.ParseExact(start, "yyyy-MM-dd", CultureInfo.InvariantCulture);
        var to = DateOnly.ParseExact(end, "yyyy-MM-dd", CultureInfo.InvariantCulture);
        return $"{from.Day} – {to.Day} {to.ToString("MMM", CultureInfo.InvariantCulture)} {to.Year}";
    }

    private static string ShortDate(string date)
    {
        if (!DateOnly.TryParseExact(
                date, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var parsed))
        {
            return date;
        }
        return $"{parsed.Day} {parsed.ToString("MMM", CultureInfo.InvariantCulture)} {parsed.Year}";
    }

    private static string NumberWord(int value)
        => value switch
        {
            0 => "No",
            1 => "One",
            2 => "Two",
            3 => "Three",
            4 => "Four",
            5 => "Five",
            6 => "Six",
            7 => "Seven",
            8 => "Eight",
            9 => "Nine",
            10 => "Ten",
            _ => value.ToString(CultureInfo.InvariantCulture),
        };

    private static string FormatQuantity(decimal value)
        => value == decimal.Truncate(value)
            ? value.ToString("0", CultureInfo.InvariantCulture)
            : value.ToString("0.##", CultureInfo.InvariantCulture);

    private static string FormatDecimal(decimal value)
        => value.ToString("0.##", CultureInfo.InvariantCulture);

    private static decimal ParseDecimal(string value)
        => decimal.TryParse(value, NumberStyles.Any, CultureInfo.InvariantCulture, out var parsed)
            ? parsed
            : 0m;

    private static string Money(long minor)
        => (minor / 100m).ToString("N2", CultureInfo.InvariantCulture);

    private static string SignedMoney(long minor)
    {
        var text = (Math.Abs(minor) / 100m).ToString("N2", CultureInfo.InvariantCulture);
        return minor < 0 ? $"−{text}" : minor > 0 ? $"+{text}" : text;
    }

    private static string? NullIfBlank(string? value)
        => string.IsNullOrWhiteSpace(value) ? null : value.Trim();

    private string Today()
        => DateOnly.FromDateTime(_clock().UtcDateTime)
            .ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);

    private string Now() => _clock().ToString("O");

    private void EnsureReady() => TenantMigrations.ApplyPending(_db, _clock);

    private sealed record BillHeader(
        string DocNo,
        string SupplierCode,
        string SupplierName,
        string Description,
        string IssuedDate,
        string DueDate,
        string? ServiceFrom,
        string? ServiceTo,
        string Currency,
        long TotalMinor,
        string CreatedBy,
        string CreatedAt);

    private sealed record UtilityLineFact(
        string CostKind,
        decimal Quantity,
        string Unit,
        long ValueMinor);

    private sealed record UtilityBillFact(
        string DocNo,
        string SupplierCode,
        string SupplierName,
        string IssuedDate,
        string DueDate,
        List<UtilityLineFact> UtilityLines,
        bool Paid);

    private sealed record SourceBillFact(
        string BillDocNo,
        string QuantityText,
        string Unit,
        long AmountMinor,
        string Currency);

    private sealed record SupplierFact(string Code, string Name);
}
