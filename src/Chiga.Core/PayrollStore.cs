using System.Globalization;
using System.Text.Json;

namespace Chiga.Core;

/// <summary>
/// Staff register, advances and append-only payroll runs. Employees carry
/// daily or monthly terms; a payroll run computes gross, employee deductions,
/// advance repayment, net pay and employer cost from caller-supplied rates and
/// deduction lines (no statutory rate is hardcoded), posts one net-pay cash
/// movement and records the run in the audit trail.
/// </summary>
public sealed class PayrollStore
{
    public const string EmployeesKey = "payroll.employees";
    public const string AdvancesKey = "payroll.advances";
    public const string RunsKey = "payroll.runs";
    public const string SequenceKey = "payroll.movement_sequence";

    private readonly ITenantSqlDatabase _db;
    private readonly Func<DateTimeOffset> _clock;

    public PayrollStore(ITenantSqlDatabase db, Func<DateTimeOffset>? clock = null)
    {
        _db = db ?? throw new ArgumentNullException(nameof(db));
        _clock = clock ?? (() => DateTimeOffset.UtcNow);
    }

    public PayrollEmployeeListResponse ListEmployees()
    {
        EnsureReady();
        var items = ReadEmployees();
        return new PayrollEmployeeListResponse(items, items.Count);
    }

    public PayrollEmployeeResponse CreateEmployee(
        PayrollEmployeeCreateRequest? request, string? actor)
    {
        EnsureReady();
        if (request is null)
        {
            throw new ConfigurationRefusalException(400, "Payroll · unreadable");
        }
        var code = RequireText(request.Code, "Payroll · employee code required", 64)
            .ToUpperInvariant();
        var name = RequireText(request.Name, "Payroll · employee name required", 160);
        var basis = NormalizePayBasis(request.PayBasis);
        if (request.RateMinor is null || request.RateMinor.Value <= 0)
        {
            throw new ConfigurationRefusalException(422, "Payroll · rate required");
        }
        var actorName = RequireText(actor, "Payroll · actor required", 160);
        var employees = ReadEmployees();
        if (employees.Any(item => string.Equals(item.Code, code, StringComparison.OrdinalIgnoreCase)))
        {
            throw new ConfigurationRefusalException(409, "Payroll · employee exists");
        }
        var created = new PayrollEmployeeResponse(
            code,
            name,
            basis,
            request.RateMinor.Value,
            request.Active ?? true,
            0,
            actorName,
            Now());
        employees.Add(created);
        WriteEmployees(employees);
        new AuditTrailStore(_db, _clock).Append(
            actorName, "Payroll employee", "Created", $"{code} · {basis} · {request.RateMinor.Value}",
            code, "payroll");
        return created;
    }

    public PayrollAdvanceListResponse ListAdvances()
    {
        EnsureReady();
        var items = ReadAdvances();
        return new PayrollAdvanceListResponse(items, items.Count,
            items.Sum(item => item.OutstandingMinor));
    }

    public PayrollAdvanceResponse PostAdvance(
        PayrollAdvanceRequest? request, string? actor)
    {
        EnsureReady();
        if (request is null)
        {
            throw new ConfigurationRefusalException(400, "Payroll · unreadable");
        }
        var employeeCode = RequireText(
            request.EmployeeCode, "Payroll · employee required", 64).ToUpperInvariant();
        var employees = ReadEmployees();
        var employeeIndex = employees.FindIndex(item =>
            string.Equals(item.Code, employeeCode, StringComparison.OrdinalIgnoreCase));
        if (employeeIndex < 0)
        {
            throw new ConfigurationRefusalException(404, "Payroll · employee not found");
        }
        var employee = employees[employeeIndex];
        if (!employee.Active)
        {
            throw new ConfigurationRefusalException(422, "Payroll · employee inactive");
        }
        if (request.AmountMinor is null || request.AmountMinor.Value <= 0)
        {
            throw new ConfigurationRefusalException(422, "Payroll · amount required");
        }
        var businessDate = RequireDate(request.BusinessDate, "Payroll · date required");
        OpeningBalanceStore.EnsurePostingOpen(_db, businessDate);
        var actorName = RequireText(actor, "Payroll · actor required", 160);
        var account = RequireAccount(request.PayAccountCode);
        var amount = request.AmountMinor.Value;
        var advanceNo = $"ADV-{NextNumber():D4}";
        var evidence = string.IsNullOrWhiteSpace(request.Evidence)
            ? "Staff advance"
            : request.Evidence.Trim();
        var movementNo = PostMovement(
            account,
            businessDate,
            "staff_advance",
            -amount,
            $"Staff advance {employeeCode}",
            advanceNo,
            evidence,
            $"Staff advance · {employee.Name}",
            actorName);
        var advance = new PayrollAdvanceResponse(
            advanceNo,
            employee.Code,
            employee.Name,
            businessDate,
            amount,
            amount,
            account.Code,
            evidence,
            actorName,
            Now());
        var advances = ReadAdvances();
        advances.Add(advance);
        WriteAdvances(advances);
        employees[employeeIndex] = employee with
        {
            AdvanceBalanceMinor = employee.AdvanceBalanceMinor + amount,
        };
        WriteEmployees(employees);
        new AuditTrailStore(_db, _clock).Append(
            actorName,
            $"Payroll advance {advanceNo}",
            "Posted",
            $"{employee.Code} · {amount} · {movementNo}",
            advanceNo,
            "payroll_advance");
        return advance;
    }

    public PayrollRunListResponse ListRuns()
    {
        EnsureReady();
        var items = ReadRuns();
        return new PayrollRunListResponse(
            items,
            items.Count,
            items.Sum(item => item.GrossMinor),
            items.Sum(item => item.NetMinor));
    }

    public PayrollRunResponse? GetRun(string? runNo)
    {
        EnsureReady();
        var normalized = (runNo ?? string.Empty).Trim();
        if (normalized.Length == 0)
        {
            return null;
        }
        return ReadRuns().FirstOrDefault(item =>
            string.Equals(item.RunNo, normalized, StringComparison.OrdinalIgnoreCase));
    }

    public PayrollRunResponse PostRun(PayrollRunPostRequest? request, string? actor)
    {
        EnsureReady();
        if (request is null)
        {
            throw new ConfigurationRefusalException(400, "Payroll · unreadable");
        }
        var runNo = RequireText(request.RunNo, "Payroll · run number required", 64)
            .ToUpperInvariant();
        var periodKey = RequirePeriod(request.PeriodKey);
        var businessDate = RequireDate(request.BusinessDate, "Payroll · date required");
        OpeningBalanceStore.EnsurePostingOpen(_db, businessDate);
        var actorName = RequireText(actor, "Payroll · actor required", 160);
        var account = RequireAccount(request.PayAccountCode);
        var runs = ReadRuns();
        if (runs.Any(item => string.Equals(item.RunNo, runNo, StringComparison.OrdinalIgnoreCase)
                || string.Equals(item.PeriodKey, periodKey, StringComparison.OrdinalIgnoreCase)))
        {
            throw new ConfigurationRefusalException(409, "Payroll · already posted");
        }
        if (request.Lines is null || request.Lines.Count == 0)
        {
            throw new ConfigurationRefusalException(422, "Payroll · lines required");
        }
        var employees = ReadEmployees();
        var advances = ReadAdvances();
        var lines = new List<PayrollRunLineResponse>();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        long grossTotal = 0;
        long deductionTotal = 0;
        long advanceTotal = 0;
        long netTotal = 0;
        long employerTotal = 0;
        long taxWithheld = 0;
        var repaidByEmployee = new Dictionary<string, long>(StringComparer.OrdinalIgnoreCase);
        foreach (var line in request.Lines)
        {
            if (line is null)
            {
                throw new ConfigurationRefusalException(422, "Payroll · line required");
            }
            var code = RequireText(line.EmployeeCode, "Payroll · employee required", 64)
                .ToUpperInvariant();
            if (!seen.Add(code))
            {
                throw new ConfigurationRefusalException(422, "Payroll · employee repeated");
            }
            var employeeIndex = employees.FindIndex(item =>
                string.Equals(item.Code, code, StringComparison.OrdinalIgnoreCase));
            if (employeeIndex < 0)
            {
                throw new ConfigurationRefusalException(404, "Payroll · employee not found");
            }
            var employee = employees[employeeIndex];
            if (!employee.Active)
            {
                throw new ConfigurationRefusalException(422, "Payroll · employee inactive");
            }
            int daysWorked;
            long gross;
            if (line.GrossMinor is not null)
            {
                if (line.GrossMinor.Value <= 0)
                {
                    throw new ConfigurationRefusalException(422, "Payroll · gross invalid");
                }
                gross = line.GrossMinor.Value;
                daysWorked = line.DaysWorked ?? 0;
            }
            else if (employee.PayBasis == "daily")
            {
                if (line.DaysWorked is null || line.DaysWorked.Value <= 0)
                {
                    throw new ConfigurationRefusalException(422, "Payroll · days required");
                }
                daysWorked = line.DaysWorked.Value;
                try
                {
                    gross = checked(employee.RateMinor * daysWorked);
                }
                catch (OverflowException)
                {
                    throw new ConfigurationRefusalException(422, "Payroll · gross invalid");
                }
            }
            else
            {
                daysWorked = line.DaysWorked ?? 0;
                gross = employee.RateMinor;
            }
            var deductions = NormalizeDeductions(
                line.Deductions, "Payroll · deduction invalid", out var lineDeductionTotal);
            var employer = NormalizeDeductions(
                line.EmployerContributions, "Payroll · contribution invalid", out var lineEmployerTotal);
            var advanceRepayment = line.AdvanceRepaymentMinor ?? 0;
            if (advanceRepayment < 0)
            {
                throw new ConfigurationRefusalException(422, "Payroll · advance repayment invalid");
            }
            if (advanceRepayment > employee.AdvanceBalanceMinor)
            {
                throw new ConfigurationRefusalException(422, "Payroll · advance exceeds balance");
            }
            var net = gross - lineDeductionTotal - advanceRepayment;
            if (net < 0)
            {
                throw new ConfigurationRefusalException(422, "Payroll · net invalid");
            }
            lines.Add(new PayrollRunLineResponse(
                employee.Code,
                employee.Name,
                employee.PayBasis,
                daysWorked,
                gross,
                deductions,
                lineDeductionTotal,
                advanceRepayment,
                net,
                employer,
                lineEmployerTotal));
            grossTotal = checked(grossTotal + gross);
            deductionTotal = checked(deductionTotal + lineDeductionTotal);
            advanceTotal = checked(advanceTotal + advanceRepayment);
            netTotal = checked(netTotal + net);
            employerTotal = checked(employerTotal + lineEmployerTotal);
            taxWithheld += deductions
                .Where(item => string.Equals(item.Code, "PAYE", StringComparison.OrdinalIgnoreCase))
                .Sum(item => item.AmountMinor);
            if (advanceRepayment > 0)
            {
                repaidByEmployee[employee.Code] = advanceRepayment;
            }
        }
        if (netTotal > 0)
        {
            PostMovement(
                account,
                businessDate,
                "payroll_payout",
                -netTotal,
                $"Payroll {periodKey}",
                runNo,
                null,
                $"Payroll {periodKey} · {runNo}",
                actorName);
        }
        foreach (var (code, amount) in repaidByEmployee)
        {
            var employeeIndex = employees.FindIndex(item =>
                string.Equals(item.Code, code, StringComparison.OrdinalIgnoreCase));
            var remaining = amount;
            for (var i = 0; i < advances.Count && remaining > 0; i++)
            {
                var advance = advances[i];
                if (!string.Equals(advance.EmployeeCode, code, StringComparison.OrdinalIgnoreCase)
                    || advance.OutstandingMinor <= 0)
                {
                    continue;
                }
                var take = Math.Min(advance.OutstandingMinor, remaining);
                advances[i] = advance with { OutstandingMinor = advance.OutstandingMinor - take };
                remaining -= take;
            }
            var employee = employees[employeeIndex];
            employees[employeeIndex] = employee with
            {
                AdvanceBalanceMinor = Math.Max(0, employee.AdvanceBalanceMinor - amount),
            };
        }
        WriteAdvances(advances);
        WriteEmployees(employees);
        var postedAt = Now();
        var posted = new PayrollRunResponse(
            runNo,
            periodKey,
            businessDate,
            account.Code,
            "posted",
            grossTotal,
            deductionTotal,
            advanceTotal,
            netTotal,
            employerTotal,
            taxWithheld,
            lines,
            string.IsNullOrWhiteSpace(request.Note) ? string.Empty : request.Note.Trim(),
            actorName,
            postedAt);
        runs.Add(posted);
        WriteRuns(runs);
        new AuditTrailStore(_db, _clock).Append(
            actorName,
            $"Payroll run {runNo}",
            "Posted",
            $"{periodKey} · gross {grossTotal} · net {netTotal}",
            runNo,
            "payroll");
        return posted;
    }

    private List<PayrollDeductionResponse> NormalizeDeductions(
        List<PayrollDeductionRequest>? lines, string refusal, out long total)
    {
        total = 0;
        var result = new List<PayrollDeductionResponse>();
        if (lines is null)
        {
            return result;
        }
        foreach (var line in lines)
        {
            if (line is null)
            {
                throw new ConfigurationRefusalException(422, refusal);
            }
            var code = RequireText(line.Code, refusal, 32).ToUpperInvariant();
            var label = string.IsNullOrWhiteSpace(line.Label) ? code : line.Label.Trim();
            if (label.Length > 120)
            {
                throw new ConfigurationRefusalException(422, refusal);
            }
            if (line.AmountMinor is null || line.AmountMinor.Value < 0)
            {
                throw new ConfigurationRefusalException(422, refusal);
            }
            result.Add(new PayrollDeductionResponse(code, label, line.AmountMinor.Value));
            total = checked(total + line.AmountMinor.Value);
        }
        return result;
    }

    private MoneyAccountInfo RequireAccount(string? code)
    {
        var normalized = RequireText(code, "Payroll · account required", 32).ToUpperInvariant();
        var rows = _db.Exec(
            "SELECT code, name, kind, currency FROM money_accounts WHERE code = ? COLLATE NOCASE",
            normalized).Rows;
        if (rows.Count == 0)
        {
            throw new ConfigurationRefusalException(422, "Payroll · account not found");
        }
        return new MoneyAccountInfo(
            rows[0].GetString("code"),
            rows[0].GetString("name"),
            rows[0].GetString("kind"),
            rows[0].GetString("currency"));
    }

    private string PostMovement(
        MoneyAccountInfo account,
        string businessDate,
        string kind,
        long delta,
        string reason,
        string sourceRef,
        string? note,
        string label,
        string actor)
    {
        var movementNo = $"PR-{NextNumber():D4}";
        var before = _db.Exec(
            "SELECT COALESCE(SUM(delta_minor), 0) AS before FROM money_movements " +
            "WHERE account_code = ? COLLATE NOCASE", account.Code).Rows[0].GetInt64("before");
        var amount = Math.Abs(delta);
        var now = Now();
        _db.Exec(
            "INSERT INTO money_movements(" +
            "movement_no, leg, account_code, account_name, account_kind, business_date, kind, " +
            "direction, amount_minor, delta_minor, balance_before_minor, balance_after_minor, " +
            "currency, reference, reason, note, counterparty, label, transfer_no, source_type, " +
            "source_ref, posted_at, posted_by, created_at) " +
            "VALUES (?, 0, ?, ?, ?, ?, ?, 'out', ?, ?, ?, ?, ?, ?, ?, ?, '', ?, NULL, " +
            "'payroll', ?, ?, ?, ?)",
            movementNo,
            account.Code,
            account.Name,
            account.Kind,
            businessDate,
            kind,
            amount,
            delta,
            before,
            before + delta,
            account.Currency,
            sourceRef,
            reason,
            note,
            $"{movementNo} · {label}",
            sourceRef,
            now,
            actor,
            now);
        return movementNo;
    }

    private int NextNumber()
    {
        var rows = _db.Exec("SELECT value FROM tenant_meta WHERE key = ?", SequenceKey).Rows;
        var current = rows.Count == 0 || !int.TryParse(rows[0].GetString("value"),
            NumberStyles.Integer, CultureInfo.InvariantCulture, out var parsed)
            ? 0
            : parsed;
        var next = current + 1;
        PutMeta(SequenceKey, next.ToString(CultureInfo.InvariantCulture));
        return next;
    }

    private List<PayrollEmployeeResponse> ReadEmployees() => ReadList(
        EmployeesKey, PayrollJsonContext.Default.ListPayrollEmployeeResponse)
        ?? new List<PayrollEmployeeResponse>();

    private List<PayrollAdvanceResponse> ReadAdvances() => ReadList(
        AdvancesKey, PayrollJsonContext.Default.ListPayrollAdvanceResponse)
        ?? new List<PayrollAdvanceResponse>();

    private List<PayrollRunResponse> ReadRuns() => ReadList(
        RunsKey, PayrollJsonContext.Default.ListPayrollRunResponse)
        ?? new List<PayrollRunResponse>();

    private List<T>? ReadList<T>(
        string key, System.Text.Json.Serialization.Metadata.JsonTypeInfo<List<T>> typeInfo)
    {
        var rows = _db.Exec("SELECT value FROM tenant_meta WHERE key = ?", key).Rows;
        if (rows.Count == 0)
        {
            return null;
        }
        var raw = rows[0].GetNullableString("value");
        if (string.IsNullOrWhiteSpace(raw))
        {
            return null;
        }
        try
        {
            return JsonSerializer.Deserialize(raw, typeInfo);
        }
        catch (JsonException)
        {
            return null;
        }
    }

    private void WriteEmployees(List<PayrollEmployeeResponse> items)
        => WriteMeta(EmployeesKey, JsonSerializer.Serialize(
            items, PayrollJsonContext.Default.ListPayrollEmployeeResponse));

    private void WriteAdvances(List<PayrollAdvanceResponse> items)
        => WriteMeta(AdvancesKey, JsonSerializer.Serialize(
            items, PayrollJsonContext.Default.ListPayrollAdvanceResponse));

    private void WriteRuns(List<PayrollRunResponse> items)
        => WriteMeta(RunsKey, JsonSerializer.Serialize(
            items, PayrollJsonContext.Default.ListPayrollRunResponse));

    private void WriteMeta(string key, string value) => PutMeta(key, value);

    private void PutMeta(string key, string value)
        => _db.Exec(
            "INSERT INTO tenant_meta(key, value, updated_at) VALUES (?, ?, ?) " +
            "ON CONFLICT(key) DO UPDATE SET value = excluded.value, updated_at = excluded.updated_at",
            key,
            value,
            Now());

    private static string NormalizePayBasis(string? value)
    {
        var basis = (value ?? string.Empty).Trim().ToLowerInvariant();
        if (basis is not ("daily" or "monthly"))
        {
            throw new ConfigurationRefusalException(422, "Payroll · pay basis invalid");
        }
        return basis;
    }

    private static string RequirePeriod(string? value)
    {
        var text = (value ?? string.Empty).Trim();
        if (text.Length != 7
            || !DateOnly.TryParseExact(
                text + "-01", "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out _))
        {
            throw new ConfigurationRefusalException(422, "Payroll · period invalid");
        }
        return text;
    }

    private static string RequireDate(string? value, string refusal)
    {
        if (string.IsNullOrWhiteSpace(value)
            || !DateOnly.TryParseExact(value.Trim(), "yyyy-MM-dd", CultureInfo.InvariantCulture,
                DateTimeStyles.None, out var date))
        {
            throw new ConfigurationRefusalException(422, refusal);
        }
        return date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
    }

    private static string RequireText(string? value, string refusal, int maxLength)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            throw new ConfigurationRefusalException(422, refusal);
        }
        var trimmed = value.Trim();
        if (trimmed.Length > maxLength)
        {
            throw new ConfigurationRefusalException(422, refusal);
        }
        return trimmed;
    }

    private string Now() => _clock().ToUniversalTime().ToString("O", CultureInfo.InvariantCulture);

    private void EnsureReady() => TenantMigrations.ApplyPending(_db, _clock);

    private sealed record MoneyAccountInfo(string Code, string Name, string Kind, string Currency);
}
