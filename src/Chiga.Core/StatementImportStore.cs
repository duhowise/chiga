using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace Chiga.Core;

/// <summary>
/// Bank and MoMo statement imports: original narration/payee are retained,
/// duplicate lines are deduplicated by fingerprint, candidates are matched to
/// existing movements without auto-posting, and only explicit acceptance posts
/// a movement (or links an existing matched movement). Rejected lines never
/// post.
/// </summary>
public sealed class StatementImportStore
{
    public const string BatchesKey = "statement_import.batches";
    public const string SequenceKey = "statement_import.sequence";

    private readonly ITenantSqlDatabase _db;
    private readonly Func<DateTimeOffset> _clock;

    public StatementImportStore(ITenantSqlDatabase db, Func<DateTimeOffset>? clock = null)
    {
        _db = db ?? throw new ArgumentNullException(nameof(db));
        _clock = clock ?? (() => DateTimeOffset.UtcNow);
    }

    public StatementImportBatchListResponse ListBatches()
    {
        EnsureReady();
        var items = ReadBatches();
        return new StatementImportBatchListResponse(
            items,
            items.Count,
            items.Sum(item => item.Lines.Count));
    }

    public StatementImportBatchResponse? GetBatch(string? batchNo)
    {
        EnsureReady();
        var normalized = (batchNo ?? string.Empty).Trim();
        if (normalized.Length == 0)
        {
            return null;
        }
        return ReadBatches().FirstOrDefault(item =>
            string.Equals(item.BatchNo, normalized, StringComparison.OrdinalIgnoreCase));
    }

    public StatementImportBatchResponse Import(
        StatementImportRequest? request, string? actor)
    {
        EnsureReady();
        if (request is null)
        {
            throw new ConfigurationRefusalException(400, "Statement import · unreadable");
        }
        var actorName = RequireText(actor, "Statement import · actor required", 160);
        var accountCode = RequireText(
            request.AccountCode, "Statement import · account required", 32).ToUpperInvariant();
        var accounts = _db.Exec(
            "SELECT code, name, currency FROM money_accounts WHERE code = ? COLLATE NOCASE",
            accountCode).Rows;
        if (accounts.Count == 0)
        {
            throw new ConfigurationRefusalException(422, "Statement import · account not found");
        }
        var account = accounts[0];
        var sourceName = RequireText(
            request.SourceName, "Statement import · source required", 120);
        var statementRef = string.IsNullOrWhiteSpace(request.StatementRef)
            ? null
            : request.StatementRef.Trim();
        if (statementRef is not null && statementRef.Length > 120)
        {
            throw new ConfigurationRefusalException(422, "Statement import · reference too long");
        }
        if (request.Lines is null || request.Lines.Count == 0)
        {
            throw new ConfigurationRefusalException(422, "Statement import · lines required");
        }

        var batches = ReadBatches();
        var seenFingerprints = new HashSet<string>(
            batches.SelectMany(batch => batch.Lines.Select(line => line.Fingerprint)),
            StringComparer.OrdinalIgnoreCase);
        var usedMovements = new HashSet<string>(
            batches.SelectMany(batch => batch.Lines
                .Where(line => !string.IsNullOrWhiteSpace(line.MatchedMovementNo))
                .Select(line => line.MatchedMovementNo!)),
            StringComparer.OrdinalIgnoreCase);
        var added = new List<StatementImportLineResponse>();
        var duplicateCount = 0;
        var lineNumbers = new HashSet<int>();
        var sequence = 0;
        foreach (var line in request.Lines)
        {
            if (line is null)
            {
                throw new ConfigurationRefusalException(422, "Statement import · line required");
            }
            sequence++;
            var lineNo = line.LineNo ?? sequence;
            if (lineNo <= 0 || !lineNumbers.Add(lineNo))
            {
                throw new ConfigurationRefusalException(422, "Statement import · line number invalid");
            }
            var valueDate = RequireDate(line.ValueDate, "Statement import · date invalid");
            if (string.IsNullOrWhiteSpace(line.Narration)
                || line.Narration.Length > 500)
            {
                throw new ConfigurationRefusalException(422, "Statement import · narration required");
            }
            var payee = line.Payee;
            if (payee is not null && payee.Length > 200)
            {
                throw new ConfigurationRefusalException(422, "Statement import · payee too long");
            }
            if (line.AmountMinor is null || line.AmountMinor.Value <= 0)
            {
                throw new ConfigurationRefusalException(422, "Statement import · amount required");
            }
            var direction = (line.Direction ?? string.Empty).Trim().ToLowerInvariant();
            if (direction is not ("in" or "out"))
            {
                throw new ConfigurationRefusalException(422, "Statement import · direction invalid");
            }
            var reference = string.IsNullOrWhiteSpace(line.Reference)
                ? null
                : line.Reference.Trim();
            if (reference is not null && reference.Length > 120)
            {
                throw new ConfigurationRefusalException(422, "Statement import · reference too long");
            }
            var fingerprint = Fingerprint(
                account.GetString("code"),
                valueDate,
                line.Narration,
                payee,
                line.AmountMinor.Value,
                direction);
            if (!seenFingerprints.Add(fingerprint))
            {
                duplicateCount++;
                continue;
            }
            var matchedMovementNo = FindMatch(
                account.GetString("code"),
                valueDate,
                direction,
                line.AmountMinor.Value,
                usedMovements);
            if (matchedMovementNo is not null)
            {
                usedMovements.Add(matchedMovementNo);
            }
            added.Add(new StatementImportLineResponse(
                lineNo,
                valueDate,
                line.Narration,
                payee,
                line.AmountMinor.Value,
                direction,
                reference,
                fingerprint,
                matchedMovementNo is null ? "unmatched" : "matched",
                matchedMovementNo is null ? "Unmatched" : "Matched",
                matchedMovementNo,
                null,
                null,
                null));
        }

        if (added.Count == 0)
        {
            var existing = batches.LastOrDefault();
            if (existing is null)
            {
                throw new ConfigurationRefusalException(409, "Statement import · nothing to import");
            }
            return existing with { AddedCount = 0, DuplicateCount = duplicateCount };
        }
        var batchNo = $"STMT-{NextNumber():D4}";
        var batch = BuildResponse(
            batchNo,
            account.GetString("code"),
            account.GetString("name"),
            sourceName,
            statementRef,
            Now(),
            actorName,
            added.Count,
            duplicateCount,
            added);
        batches.Add(batch);
        WriteBatches(batches);
        new AuditTrailStore(_db, _clock).Append(
            actorName,
            $"Statement import {batchNo}",
            "Imported",
            $"{sourceName} · {added.Count} lines · {duplicateCount} duplicates",
            batchNo,
            "statement_import");
        return batch;
    }

    public StatementImportBatchResponse AcceptLine(
        string? batchNo, int lineNo, string? actor)
    {
        EnsureReady();
        var actorName = RequireText(actor, "Statement import · actor required", 160);
        var batches = ReadBatches();
        var (batchIndex, lineIndex) = FindLine(batches, batchNo, lineNo);
        var batch = batches[batchIndex];
        var line = batch.Lines[lineIndex];
        if (line.State == "accepted")
        {
            throw new ConfigurationRefusalException(409, "Statement import · already accepted");
        }
        if (line.State == "rejected")
        {
            throw new ConfigurationRefusalException(409, "Statement import · already rejected");
        }
        var now = Now();
        string movementNo;
        if (line.State == "matched" && line.MatchedMovementNo is not null)
        {
            movementNo = line.MatchedMovementNo;
        }
        else
        {
            OpeningBalanceStore.EnsurePostingOpen(_db, line.ValueDate);
            new CashBookStore(_db, _clock).EnsurePostable(batch.AccountCode, line.ValueDate);
            movementNo = PostMovement(batch, line, actorName, now);
        }
        var accepted = line with
        {
            State = "accepted",
            StateLabel = "Accepted",
            PostedMovementNo = movementNo,
            PostedAt = now,
        };
        batch.Lines[lineIndex] = accepted;
        batches[batchIndex] = Rebuild(batch);
        WriteBatches(batches);
        new AuditTrailStore(_db, _clock).Append(
            actorName,
            $"Statement import {batch.BatchNo}",
            "Accepted",
            $"line {line.LineNo} · {movementNo}",
            batch.BatchNo,
            "statement_import");
        return batches[batchIndex];
    }

    public StatementImportBatchResponse RejectLine(
        string? batchNo, int lineNo, StatementImportLineActionRequest? request, string? actor)
    {
        EnsureReady();
        var actorName = RequireText(actor, "Statement import · actor required", 160);
        var batches = ReadBatches();
        var (batchIndex, lineIndex) = FindLine(batches, batchNo, lineNo);
        var batch = batches[batchIndex];
        var line = batch.Lines[lineIndex];
        if (line.State == "accepted")
        {
            throw new ConfigurationRefusalException(409, "Statement import · already accepted");
        }
        if (line.State == "rejected")
        {
            throw new ConfigurationRefusalException(409, "Statement import · already rejected");
        }
        var reason = string.IsNullOrWhiteSpace(request?.Reason)
            ? "Rejected"
            : request!.Reason!.Trim();
        if (reason.Length > 300)
        {
            throw new ConfigurationRefusalException(422, "Statement import · reason too long");
        }
        batch.Lines[lineIndex] = line with
        {
            State = "rejected",
            StateLabel = "Rejected",
            RejectReason = reason,
        };
        batches[batchIndex] = Rebuild(batch);
        WriteBatches(batches);
        new AuditTrailStore(_db, _clock).Append(
            actorName,
            $"Statement import {batch.BatchNo}",
            "Rejected",
            $"line {line.LineNo} · {reason}",
            batch.BatchNo,
            "statement_import");
        return batches[batchIndex];
    }

    private string PostMovement(
        StatementImportBatchResponse batch,
        StatementImportLineResponse line,
        string actor,
        string postedAt)
    {
        var account = _db.Exec(
            "SELECT code, name, kind, currency FROM money_accounts WHERE code = ? COLLATE NOCASE",
            batch.AccountCode).Rows[0];
        var movementNo = $"SI-{NextNumber():D4}";
        var before = _db.Exec(
            "SELECT COALESCE(SUM(delta_minor), 0) AS before FROM money_movements " +
            "WHERE account_code = ? COLLATE NOCASE", batch.AccountCode).Rows[0].GetInt64("before");
        var delta = line.Direction == "in" ? line.AmountMinor : -line.AmountMinor;
        var party = line.Payee ?? string.Empty;
        _db.Exec(
            "INSERT INTO money_movements(" +
            "movement_no, leg, account_code, account_name, account_kind, business_date, kind, " +
            "direction, amount_minor, delta_minor, balance_before_minor, balance_after_minor, " +
            "currency, reference, reason, note, counterparty, label, transfer_no, source_type, " +
            "source_ref, posted_at, posted_by, created_at) " +
            "VALUES (?, 0, ?, ?, ?, ?, 'statement_import', ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, NULL, " +
            "'statement_import', ?, ?, ?, ?)",
            movementNo,
            account.GetString("code"),
            account.GetString("name"),
            account.GetString("kind"),
            line.ValueDate,
            line.Direction,
            line.AmountMinor,
            delta,
            before,
            before + delta,
            account.GetString("currency"),
            line.Reference ?? batch.BatchNo,
            line.Narration,
            $"Imported {batch.SourceName} · {batch.BatchNo} · line {line.LineNo}",
            party,
            $"{movementNo} · {line.Narration} · {party}".Trim(),
            $"{batch.BatchNo}:{line.LineNo}",
            postedAt,
            actor,
            postedAt);
        return movementNo;
    }

    private string? FindMatch(
        string accountCode,
        string valueDate,
        string direction,
        long amountMinor,
        HashSet<string> usedMovements)
    {
        foreach (var row in _db.Exec(
                     "SELECT movement_no FROM money_movements " +
                     "WHERE account_code = ? COLLATE NOCASE AND business_date = ? " +
                     "AND direction = ? AND amount_minor = ? AND kind <> 'statement_import' " +
                     "ORDER BY posted_at, movement_no", accountCode, valueDate, direction, amountMinor).Rows)
        {
            var movementNo = row.GetString("movement_no");
            if (!usedMovements.Contains(movementNo))
            {
                return movementNo;
            }
        }
        return null;
    }

    private static (int BatchIndex, int LineIndex) FindLine(
        List<StatementImportBatchResponse> batches, string? batchNo, int lineNo)
    {
        var normalized = (batchNo ?? string.Empty).Trim();
        if (normalized.Length == 0)
        {
            throw new ConfigurationRefusalException(404, "Statement import · batch not found");
        }
        var batchIndex = batches.FindIndex(item =>
            string.Equals(item.BatchNo, normalized, StringComparison.OrdinalIgnoreCase));
        if (batchIndex < 0)
        {
            throw new ConfigurationRefusalException(404, "Statement import · batch not found");
        }
        var lineIndex = batches[batchIndex].Lines.FindIndex(item => item.LineNo == lineNo);
        if (lineIndex < 0)
        {
            throw new ConfigurationRefusalException(404, "Statement import · line not found");
        }
        return (batchIndex, lineIndex);
    }

    private static StatementImportBatchResponse Rebuild(StatementImportBatchResponse batch)
        => BuildResponse(
            batch.BatchNo,
            batch.AccountCode,
            batch.AccountName,
            batch.SourceName,
            batch.StatementRef,
            batch.ImportedAt,
            batch.ImportedBy,
            batch.AddedCount,
            batch.DuplicateCount,
            batch.Lines);

    private static StatementImportBatchResponse BuildResponse(
        string batchNo,
        string accountCode,
        string accountName,
        string sourceName,
        string? statementRef,
        string importedAt,
        string importedBy,
        int addedCount,
        int duplicateCount,
        List<StatementImportLineResponse> lines)
        => new(
            batchNo,
            accountCode,
            accountName,
            sourceName,
            statementRef,
            importedAt,
            importedBy,
            addedCount,
            duplicateCount,
            lines.Count(line => line.State == "matched"),
            lines.Count(line => line.State == "unmatched"),
            lines.Count(line => line.State == "accepted"),
            lines.Count(line => line.State == "rejected"),
            lines);

    private List<StatementImportBatchResponse> ReadBatches()
    {
        var rows = _db.Exec(
            "SELECT value FROM tenant_meta WHERE key = ?", BatchesKey).Rows;
        if (rows.Count == 0)
        {
            return new List<StatementImportBatchResponse>();
        }
        var raw = rows[0].GetNullableString("value");
        if (string.IsNullOrWhiteSpace(raw))
        {
            return new List<StatementImportBatchResponse>();
        }
        try
        {
            return JsonSerializer.Deserialize(
                raw,
                StatementImportJsonContext.Default.ListStatementImportBatchResponse)
                ?? new List<StatementImportBatchResponse>();
        }
        catch (JsonException)
        {
            return new List<StatementImportBatchResponse>();
        }
    }

    private void WriteBatches(List<StatementImportBatchResponse> items)
        => PutMeta(BatchesKey, JsonSerializer.Serialize(
            items,
            StatementImportJsonContext.Default.ListStatementImportBatchResponse));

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

    private void PutMeta(string key, string value)
        => _db.Exec(
            "INSERT INTO tenant_meta(key, value, updated_at) VALUES (?, ?, ?) " +
            "ON CONFLICT(key) DO UPDATE SET value = excluded.value, updated_at = excluded.updated_at",
            key, value, Now());

    private static string Fingerprint(
        string accountCode,
        string valueDate,
        string narration,
        string? payee,
        long amountMinor,
        string direction)
    {
        var text = string.Join(
            "|",
            accountCode.Trim().ToLowerInvariant(),
            valueDate,
            narration,
            payee ?? string.Empty,
            amountMinor.ToString(CultureInfo.InvariantCulture),
            direction);
        return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(text)))
            .ToLowerInvariant();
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
}
