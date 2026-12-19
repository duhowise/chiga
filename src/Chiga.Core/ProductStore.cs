namespace Chiga.Core;

/// <summary>
/// The product-line grammar. A line fixes the atomic unit, how many atomic
/// units make one sellable unit and how much each unit holds; the sellable
/// volume and the capacity unit are derived, never stored as separate facts.
/// </summary>
public sealed class ProductLineStore
{
    public const int AtomicUnitMaxLength = 32;

    public static readonly IReadOnlyList<(string Code, string Label)> KnownLines = new[]
    {
        ("sachet", "Sachet"),
        ("bottled", "Bottled"),
        ("dispenser19l", "19 L dispenser"),
    };

    public static readonly IReadOnlyDictionary<string, string> LineLabels =
        KnownLines.ToDictionary(pair => pair.Code, pair => pair.Label, StringComparer.Ordinal);

    public static readonly IReadOnlyDictionary<string, string> CapacityUnits =
        new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["sachet"] = "bags/hour",
            ["bottled"] = "bottles/hour",
            ["dispenser19l"] = "fills/hour",
        };

    private readonly ITenantSqlDatabase _db;
    private readonly Func<DateTimeOffset> _clock;

    public ProductLineStore(ITenantSqlDatabase db, Func<DateTimeOffset>? clock = null)
    {
        _db = db ?? throw new ArgumentNullException(nameof(db));
        _clock = clock ?? (() => DateTimeOffset.UtcNow);
    }

    public static string NormalizeCode(string? code)
        => (code ?? string.Empty).Trim().ToLowerInvariant();

    public static string LabelFor(string code)
        => LineLabels.TryGetValue(code, out var label) ? label : code;

    public static string CapacityUnitFor(string code)
        => CapacityUnits.TryGetValue(code, out var unit) ? unit : $"{code}s/hour";

    public ProductLineListResponse List()
    {
        EnsureReady();
        var items = new List<ProductLineResponse>();
        foreach (var row in _db.Exec(
                     "SELECT code, atomic_unit, units_per_sellable, unit_volume_ml, returnable " +
                     "FROM configuration_product_lines " +
                     "ORDER BY CASE code " +
                     "WHEN 'sachet' THEN 1 WHEN 'bottled' THEN 2 WHEN 'dispenser19l' THEN 3 ELSE 99 END, code").Rows)
        {
            items.Add(ToResponse(ReadRow(row)));
        }
        return new ProductLineListResponse(
            items,
            items.Count,
            items.Count(item => item.State == "in use"));
    }

    public ProductUnitResponse? UnitForSku(string? sku)
    {
        EnsureReady();
        var normalized = (sku ?? string.Empty).Trim();
        if (normalized.Length == 0)
        {
            return null;
        }
        var rows = _db.Exec(
            "SELECT p.sku, p.name, p.line_code, l.atomic_unit, l.units_per_sellable, " +
            "l.unit_volume_ml, l.returnable " +
            "FROM configuration_products p " +
            "JOIN configuration_product_lines l ON l.code = p.line_code " +
            "WHERE p.sku = ? COLLATE NOCASE",
            normalized).Rows;
        if (rows.Count == 0)
        {
            return null;
        }
        var row = rows[0];
        var line = row.GetString("line_code");
        var units = (int)row.GetInt64("units_per_sellable");
        var volume = (int)row.GetInt64("unit_volume_ml");
        return new ProductUnitResponse(
            row.GetString("sku"),
            row.GetString("name"),
            line,
            LabelFor(line),
            row.GetString("atomic_unit"),
            units,
            volume,
            units * volume,
            CapacityUnitFor(line),
            row.GetInt64("returnable") == 1);
    }

    public ProductLineResponse? Get(string? code)
    {
        EnsureReady();
        var normalized = NormalizeCode(code);
        if (!LineLabels.ContainsKey(normalized))
        {
            return null;
        }
        var row = FindRow(normalized);
        return row is null ? null : ToResponse(row);
    }

    public ProductLineResponse Create(ProductLineCreateRequest? request)
    {
        EnsureReady();
        if (request is null)
        {
            throw new ConfigurationRefusalException(400, "Product line · unreadable");
        }

        var code = NormalizeCode(request.Code);
        if (code.Length == 0)
        {
            throw new ConfigurationRefusalException(422, "Product line · code required");
        }
        if (!LineLabels.ContainsKey(code))
        {
            throw new ConfigurationRefusalException(422, "Product line · code invalid");
        }
        if (FindRow(code) is not null)
        {
            throw new ConfigurationRefusalException(409, "Product line · code exists");
        }

        var grammar = ValidateGrammar(request.AtomicUnit, request.UnitsPerSellable, request.UnitVolumeMl);
        _db.Exec(
            "INSERT INTO configuration_product_lines(" +
            "code, atomic_unit, units_per_sellable, unit_volume_ml, returnable, created_at) " +
            "VALUES (?, ?, ?, ?, ?, ?)",
            code,
            grammar.AtomicUnit,
            grammar.UnitsPerSellable,
            grammar.UnitVolumeMl,
            request.Returnable ? 1 : 0,
            Now());
        return Get(code)!;
    }

    public ProductLineResponse Update(string? code, ProductLineUpdateRequest? request)
    {
        EnsureReady();
        if (request is null)
        {
            throw new ConfigurationRefusalException(400, "Product line · unreadable");
        }

        var normalized = NormalizeCode(code);
        var existing = normalized.Length == 0 ? null : FindRow(normalized);
        if (existing is null)
        {
            throw new ConfigurationRefusalException(404, "Product line · not found");
        }

        var grammar = ValidateGrammar(request.AtomicUnit, request.UnitsPerSellable, request.UnitVolumeMl);
        var mismatched = _db.Exec(
            "SELECT COUNT(*) AS n FROM configuration_products " +
            "WHERE line_code = ? AND volume_ml <> ?",
            normalized,
            grammar.SellableVolumeMl).Rows[0].GetInt64("n");
        if (mismatched > 0)
        {
            throw new ConfigurationRefusalException(422, "Product line · in use");
        }

        _db.Exec(
            "UPDATE configuration_product_lines " +
            "SET atomic_unit = ?, units_per_sellable = ?, unit_volume_ml = ?, returnable = ? " +
            "WHERE code = ?",
            grammar.AtomicUnit,
            grammar.UnitsPerSellable,
            grammar.UnitVolumeMl,
            request.Returnable ? 1 : 0,
            normalized);
        return Get(normalized)!;
    }

    private ProductLineRow? FindRow(string code)
    {
        var rows = _db.Exec(
            "SELECT code, atomic_unit, units_per_sellable, unit_volume_ml, returnable " +
            "FROM configuration_product_lines WHERE code = ?",
            code).Rows;
        return rows.Count == 0 ? null : ReadRow(rows[0]);
    }

    private ProductLineResponse ToResponse(ProductLineRow row)
    {
        var products = _db.Exec(
            "SELECT tax_rate_code FROM configuration_products " +
            "WHERE line_code = ? ORDER BY sku",
            row.Code).Rows;
        var taxRateCode = products
            .Select(product => NullIfBlank(product.GetNullableString("tax_rate_code")))
            .FirstOrDefault(value => value is not null);
        return new ProductLineResponse(
            row.Code,
            LabelFor(row.Code),
            row.AtomicUnit,
            row.UnitsPerSellable,
            row.UnitVolumeMl,
            row.SellableVolumeMl,
            CapacityUnitFor(row.Code),
            row.Returnable,
            taxRateCode,
            products.Count > 0 ? "in use" : "not configured");
    }

    private static ProductLineRow ReadRow(TenantSqlRow row)
        => new(
            row.GetString("code"),
            row.GetString("atomic_unit"),
            (int)row.GetInt64("units_per_sellable"),
            (int)row.GetInt64("unit_volume_ml"),
            row.GetBool("returnable"));

    private static ValidatedGrammar ValidateGrammar(string? atomicUnit, int unitsPerSellable, int unitVolumeMl)
    {
        var atomic = (atomicUnit ?? string.Empty).Trim();
        if (atomic.Length == 0)
        {
            throw new ConfigurationRefusalException(422, "Product line · atomic unit required");
        }
        if (atomic.Length > AtomicUnitMaxLength)
        {
            throw new ConfigurationRefusalException(422, "Product line · atomic unit too long");
        }
        if (unitsPerSellable <= 0)
        {
            throw new ConfigurationRefusalException(422, "Product line · units invalid");
        }
        if (unitVolumeMl <= 0)
        {
            throw new ConfigurationRefusalException(422, "Product line · unit volume invalid");
        }
        if (unitsPerSellable > int.MaxValue / unitVolumeMl)
        {
            throw new ConfigurationRefusalException(422, "Product line · volume overflow");
        }
        return new ValidatedGrammar(atomic, unitsPerSellable, unitVolumeMl);
    }

    private void EnsureReady() => TenantMigrations.ApplyPending(_db, _clock);

    private string Now() => _clock().ToString("O");

    private static string? NullIfBlank(string? value)
        => string.IsNullOrWhiteSpace(value) ? null : value.Trim();

    private sealed record ProductLineRow(
        string Code,
        string AtomicUnit,
        int UnitsPerSellable,
        int UnitVolumeMl,
        bool Returnable)
    {
        public int SellableVolumeMl => checked(UnitsPerSellable * UnitVolumeMl);
    }

    private sealed record ValidatedGrammar(
        string AtomicUnit,
        int UnitsPerSellable,
        int UnitVolumeMl)
    {
        public int SellableVolumeMl => checked(UnitsPerSellable * UnitVolumeMl);
    }
}

/// <summary>
/// Sellable products and their form validation. A product's volume must equal
/// the sellable volume of its line grammar; the SKU and line are immutable.
/// </summary>
public sealed class ProductStore
{
    public const int SkuMaxLength = 64;
    public const int NameMaxLength = 200;
    public const int TaxRateCodeMaxLength = 64;

    private readonly ITenantSqlDatabase _db;
    private readonly Func<DateTimeOffset> _clock;

    public ProductStore(ITenantSqlDatabase db, Func<DateTimeOffset>? clock = null)
    {
        _db = db ?? throw new ArgumentNullException(nameof(db));
        _clock = clock ?? (() => DateTimeOffset.UtcNow);
    }

    public ProductListResponse List()
    {
        EnsureReady();
        var items = new List<ProductResponse>();
        foreach (var row in _db.Exec(
                     "SELECT sku, line_code, name, volume_ml, shelf_life_days, tax_rate_code " +
                     "FROM configuration_products ORDER BY sku").Rows)
        {
            items.Add(ToResponse(row));
        }
        return new ProductListResponse(items);
    }

    public ProductResponse? Get(string? sku)
    {
        EnsureReady();
        var normalized = NormalizeSku(sku);
        if (normalized.Length == 0)
        {
            return null;
        }
        var rows = _db.Exec(
            "SELECT sku, line_code, name, volume_ml, shelf_life_days, tax_rate_code " +
            "FROM configuration_products WHERE sku = ?",
            normalized).Rows;
        return rows.Count == 0 ? null : ToResponse(rows[0]);
    }

    public ProductResponse Create(ProductCreateRequest? request)
    {
        EnsureReady();
        if (request is null)
        {
            throw new ConfigurationRefusalException(400, "Product · unreadable");
        }

        var lineCode = ProductLineStore.NormalizeCode(request.LineCode);
        if (lineCode.Length == 0)
        {
            throw new ConfigurationRefusalException(422, "Product · product line required");
        }
        var lineVolume = FindLineVolume(lineCode);
        if (lineVolume is null)
        {
            throw new ConfigurationRefusalException(404, "Product · line not found");
        }

        var sku = NormalizeSku(request.Sku);
        if (sku.Length == 0)
        {
            throw new ConfigurationRefusalException(422, "Product · SKU required");
        }
        if (sku.Length > SkuMaxLength)
        {
            throw new ConfigurationRefusalException(422, "Product · SKU too long");
        }
        if (ExistsSku(sku))
        {
            throw new ConfigurationRefusalException(409, "Product · SKU exists");
        }

        var name = ValidateName(request.Name);
        var taxRateCode = ValidateTaxRateCode(request.TaxRateCode);
        ValidateVolumeAndShelfLife(lineVolume.Value, request.VolumeMl, request.ShelfLifeDays);

        _db.Exec(
            "INSERT INTO configuration_products(" +
            "sku, line_code, name, volume_ml, shelf_life_days, tax_rate_code, created_at) " +
            "VALUES (?, ?, ?, ?, ?, ?, ?)",
            sku,
            lineCode,
            name,
            request.VolumeMl,
            request.ShelfLifeDays,
            taxRateCode,
            Now());
        return Get(sku)!;
    }

    public ProductResponse Update(string? sku, ProductUpdateRequest? request)
    {
        EnsureReady();
        if (request is null)
        {
            throw new ConfigurationRefusalException(400, "Product · unreadable");
        }

        var normalized = NormalizeSku(sku);
        var rows = normalized.Length == 0
            ? new List<TenantSqlRow>()
            : _db.Exec(
                "SELECT sku, line_code, name, volume_ml, shelf_life_days, tax_rate_code " +
                "FROM configuration_products WHERE sku = ?",
                normalized).Rows;
        if (rows.Count == 0)
        {
            throw new ConfigurationRefusalException(404, "Product · not found");
        }

        var lineCode = rows[0].GetString("line_code");
        var lineVolume = FindLineVolume(lineCode)
            ?? throw new ConfigurationRefusalException(404, "Product · line not found");
        var name = ValidateName(request.Name);
        var taxRateCode = ValidateTaxRateCode(request.TaxRateCode);
        ValidateVolumeAndShelfLife(lineVolume, request.VolumeMl, request.ShelfLifeDays);

        _db.Exec(
            "UPDATE configuration_products SET name = ?, volume_ml = ?, shelf_life_days = ?, " +
            "tax_rate_code = ? WHERE sku = ?",
            name,
            request.VolumeMl,
            request.ShelfLifeDays,
            taxRateCode,
            normalized);
        return Get(normalized)!;
    }

    private static string NormalizeSku(string? sku)
        => (sku ?? string.Empty).Trim();

    private static string ValidateName(string? name)
    {
        var trimmed = (name ?? string.Empty).Trim();
        if (trimmed.Length == 0)
        {
            throw new ConfigurationRefusalException(422, "Product · name required");
        }
        if (trimmed.Length > NameMaxLength)
        {
            throw new ConfigurationRefusalException(422, "Product · name too long");
        }
        return trimmed;
    }

    private string? ValidateTaxRateCode(string? taxRateCode)
    {
        var trimmed = (taxRateCode ?? string.Empty).Trim();
        if (trimmed.Length > TaxRateCodeMaxLength)
        {
            throw new ConfigurationRefusalException(422, "Product · tax rate too long");
        }
        if (trimmed.Length == 0)
        {
            return null;
        }
        var exists = _db.Exec(
            "SELECT COUNT(*) AS n FROM configuration_tax_rates WHERE code = ?",
            trimmed).Rows[0].GetInt64("n") > 0;
        if (!exists)
        {
            throw new ConfigurationRefusalException(422, "Product · tax rate not found");
        }
        return trimmed;
    }

    private static void ValidateVolumeAndShelfLife(int lineVolumeMl, int volumeMl, int shelfLifeDays)
    {
        if (volumeMl != lineVolumeMl)
        {
            throw new ConfigurationRefusalException(422, "Product · volume mismatch");
        }
        if (shelfLifeDays <= 0)
        {
            throw new ConfigurationRefusalException(422, "Product · shelf life invalid");
        }
    }

    private int? FindLineVolume(string lineCode)
    {
        var rows = _db.Exec(
            "SELECT units_per_sellable, unit_volume_ml FROM configuration_product_lines " +
            "WHERE code = ?",
            lineCode).Rows;
        if (rows.Count == 0)
        {
            return null;
        }
        var units = (int)rows[0].GetInt64("units_per_sellable");
        var volume = (int)rows[0].GetInt64("unit_volume_ml");
        return checked(units * volume);
    }

    private bool ExistsSku(string sku)
        => _db.Exec("SELECT COUNT(*) AS n FROM configuration_products WHERE sku = ?", sku)
            .Rows[0].GetInt64("n") > 0;

    private ProductResponse ToResponse(TenantSqlRow row)
    {
        var lineCode = row.GetString("line_code");
        return new ProductResponse(
            row.GetString("sku"),
            lineCode,
            ProductLineStore.LabelFor(lineCode),
            row.GetString("name"),
            (int)row.GetInt64("volume_ml"),
            (int)row.GetInt64("shelf_life_days"),
            NullIfBlank(row.GetNullableString("tax_rate_code")));
    }

    private void EnsureReady() => TenantMigrations.ApplyPending(_db, _clock);

    private string Now() => _clock().ToString("O");

    private static string? NullIfBlank(string? value)
        => string.IsNullOrWhiteSpace(value) ? null : value.Trim();
}
