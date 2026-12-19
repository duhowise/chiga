using System.Text.Json;
using Chiga.Core;
using Xunit;

namespace Chiga.Tests;

public class ProductStoreTests
{
    private static readonly DateTimeOffset FixedNow = new(2026, 12, 17, 12, 0, 0, TimeSpan.Zero);

    private static ProductLineCreateRequest SachetLine() => new()
    {
        Code = "sachet",
        AtomicUnit = "bag",
        UnitsPerSellable = 30,
        UnitVolumeMl = 500,
        Returnable = false,
    };

    private static ProductCreateRequest SachetProduct() => new()
    {
        LineCode = "sachet",
        Sku = "SACHET-500",
        Name = "Sachet 500 ml",
        VolumeMl = 15000,
        ShelfLifeDays = 90,
        TaxRateCode = null,
    };

    private static ProductCreateRequest SachetProductWith(Action<ProductCreateRequest> mutate)
    {
        var request = SachetProduct();
        mutate(request);
        return request;
    }

    [Fact]
    public void ProductLine_Grammar_Create_List_Get_And_Refusals()
    {
        using var db = new SqliteTenantDatabase();
        var store = new ProductLineStore(db, () => FixedNow);
        Assert.Empty(store.List().Items);
        Assert.Null(store.Get("sachet"));

        var sachet = store.Create(SachetLine());
        Assert.Equal(new ProductLineResponse(
            "sachet", "Sachet", "bag", 30, 500, 15000, "bags/hour", false, null, "not configured"),
            sachet);

        var bottled = store.Create(new ProductLineCreateRequest
        {
            Code = "bottled",
            AtomicUnit = "carton",
            UnitsPerSellable = 24,
            UnitVolumeMl = 500,
            Returnable = false,
        });
        Assert.Equal("Bottled", bottled.Label);
        Assert.Equal(12000, bottled.SellableVolumeMl);
        Assert.Equal("bottles/hour", bottled.CapacityUnit);
        Assert.Equal("not configured", bottled.State);

        var dispenser = store.Create(new ProductLineCreateRequest
        {
            Code = "dispenser19l",
            AtomicUnit = "bottle",
            UnitsPerSellable = 1,
            UnitVolumeMl = 19000,
            Returnable = true,
        });
        Assert.Equal("19 L dispenser", dispenser.Label);
        Assert.Equal(19000, dispenser.SellableVolumeMl);
        Assert.Equal("fills/hour", dispenser.CapacityUnit);
        Assert.True(dispenser.Returnable);
        Assert.Equal(sachet, store.Get("SACHET"));

        var list = store.List();
        Assert.Equal(new[] { "sachet", "bottled", "dispenser19l" },
            list.Items.Select(item => item.Code));
        Assert.Equal(3, list.Total);
        Assert.Equal(0, list.InUse);

        AssertRefused(() => store.Create(SachetLine()), 409, "Product line · code exists");
        AssertLineCreateRefused(null, 400, "Product line · unreadable");
        AssertLineCreateRefused(new ProductLineCreateRequest
        {
            Code = "bottle",
            AtomicUnit = "bottle",
            UnitsPerSellable = 1,
            UnitVolumeMl = 500,
        }, 422, "Product line · code invalid");
        AssertLineCreateRefused(new ProductLineCreateRequest
        {
            Code = " ",
            AtomicUnit = "bag",
            UnitsPerSellable = 30,
            UnitVolumeMl = 500,
        }, 422, "Product line · code required");
        AssertLineCreateRefused(new ProductLineCreateRequest
        {
            Code = "bottled",
            AtomicUnit = " ",
            UnitsPerSellable = 24,
            UnitVolumeMl = 500,
        }, 422, "Product line · atomic unit required");
        AssertLineCreateRefused(new ProductLineCreateRequest
        {
            Code = "bottled",
            AtomicUnit = new string('a', 33),
            UnitsPerSellable = 24,
            UnitVolumeMl = 500,
        }, 422, "Product line · atomic unit too long");
        AssertLineCreateRefused(new ProductLineCreateRequest
        {
            Code = "bottled",
            AtomicUnit = "carton",
            UnitsPerSellable = 0,
            UnitVolumeMl = 500,
        }, 422, "Product line · units invalid");
        AssertLineCreateRefused(new ProductLineCreateRequest
        {
            Code = "bottled",
            AtomicUnit = "carton",
            UnitsPerSellable = 24,
            UnitVolumeMl = 0,
        }, 422, "Product line · unit volume invalid");
        AssertLineCreateRefused(new ProductLineCreateRequest
        {
            Code = "bottled",
            AtomicUnit = "carton",
            UnitsPerSellable = int.MaxValue,
            UnitVolumeMl = 2,
        }, 422, "Product line · volume overflow");
    }

    [Fact]
    public void ProductLine_Update_Stays_Within_Product_Volumes()
    {
        using var db = new SqliteTenantDatabase();
        var lines = new ProductLineStore(db, () => FixedNow);
        lines.Create(SachetLine());
        var products = new ProductStore(db, () => FixedNow);
        products.Create(SachetProduct());

        // Same sellable volume: the grammar may change while the product fits.
        var rebalanced = lines.Update("sachet", new ProductLineUpdateRequest
        {
            AtomicUnit = "bag",
            UnitsPerSellable = 60,
            UnitVolumeMl = 250,
            Returnable = false,
        });
        Assert.Equal(15000, rebalanced.SellableVolumeMl);
        Assert.Equal(60, rebalanced.UnitsPerSellable);
        Assert.Equal(250, rebalanced.UnitVolumeMl);

        // A grammar that no longer matches the product's 15 L is refused.
        AssertRefused(() => lines.Update("sachet", new ProductLineUpdateRequest
        {
            AtomicUnit = "bag",
            UnitsPerSellable = 24,
            UnitVolumeMl = 500,
            Returnable = false,
        }), 422, "Product line · in use");
        var unchanged = lines.Get("sachet");
        Assert.Equal(60, unchanged!.UnitsPerSellable);
        Assert.Equal(250, unchanged.UnitVolumeMl);

        lines.Create(new ProductLineCreateRequest
        {
            Code = "bottled",
            AtomicUnit = "carton",
            UnitsPerSellable = 24,
            UnitVolumeMl = 500,
            Returnable = false,
        });
        var changed = lines.Update("bottled", new ProductLineUpdateRequest
        {
            AtomicUnit = "carton",
            UnitsPerSellable = 12,
            UnitVolumeMl = 500,
            Returnable = false,
        });
        Assert.Equal(6000, changed.SellableVolumeMl);

        AssertRefused(() => lines.Update("unknown", new ProductLineUpdateRequest
        {
            AtomicUnit = "bottle",
            UnitsPerSellable = 1,
            UnitVolumeMl = 500,
        }), 404, "Product line · not found");
        AssertRefused(() => lines.Update("sachet", null), 400, "Product line · unreadable");
        AssertRefused(() => lines.Update("sachet", new ProductLineUpdateRequest
        {
            AtomicUnit = "bag",
            UnitsPerSellable = 0,
            UnitVolumeMl = 500,
        }), 422, "Product line · units invalid");
    }

    [Fact]
    public void Product_Create_Update_List_And_Line_State()
    {
        using var db = new SqliteTenantDatabase();
        var lines = new ProductLineStore(db, () => FixedNow);
        lines.Create(SachetLine());
        lines.Create(new ProductLineCreateRequest
        {
            Code = "bottled",
            AtomicUnit = "carton",
            UnitsPerSellable = 24,
            UnitVolumeMl = 500,
            Returnable = false,
        });
        var products = new ProductStore(db, () => FixedNow);
        var taxRates = new TaxRateStore(db, () => FixedNow);
        taxRates.Create(RateRequest("SACHET-EXEMPT", "sachet"), "Auntie Akos");
        taxRates.Create(RateRequest("BOTTLED-EXEMPT", "bottled"), "Auntie Akos");

        var created = products.Create(SachetProduct());
        Assert.Equal(new ProductResponse(
            "SACHET-500", "sachet", "Sachet", "Sachet 500 ml", 15000, 90, null),
            created);
        Assert.Equal(created, products.Get("SACHET-500"));
        Assert.Single(products.List().Items);
        var sachetLine = lines.Get("sachet")!;
        Assert.Equal("in use", sachetLine.State);
        Assert.Null(sachetLine.TaxRateCode);
        Assert.Equal(1, lines.List().InUse);

        var updated = products.Update("SACHET-500", new ProductUpdateRequest
        {
            Name = "Sachet water 500 ml",
            VolumeMl = 15000,
            ShelfLifeDays = 120,
            TaxRateCode = "SACHET-EXEMPT",
        });
        Assert.Equal("Sachet water 500 ml", updated.Name);
        Assert.Equal(120, updated.ShelfLifeDays);
        Assert.Equal("SACHET-EXEMPT", updated.TaxRateCode);
        Assert.Equal("SACHET-EXEMPT", lines.Get("sachet")!.TaxRateCode);

        var bottledProduct = products.Create(new ProductCreateRequest
        {
            LineCode = "bottled",
            Sku = "BOTTLED-500",
            Name = "Bottled water 500 ml",
            VolumeMl = 12000,
            ShelfLifeDays = 180,
            TaxRateCode = "BOTTLED-EXEMPT",
        });
        Assert.Equal("Bottled", bottledProduct.LineLabel);
        Assert.Equal(2, lines.List().InUse);
        Assert.Equal("in use", lines.Get("bottled")!.State);

        AssertRefused(() => products.Create(new ProductCreateRequest
        {
            LineCode = "bottled",
            Sku = "SACHET-500",
            Name = "Duplicate",
            VolumeMl = 12000,
            ShelfLifeDays = 90,
        }), 409, "Product · SKU exists");
        AssertRefused(() => products.Update("SACHET-500", new ProductUpdateRequest
        {
            Name = "Mismatch",
            VolumeMl = 14000,
            ShelfLifeDays = 90,
        }), 422, "Product · volume mismatch");
        AssertRefused(() => products.Update("missing", new ProductUpdateRequest
        {
            Name = "Missing",
            VolumeMl = 15000,
            ShelfLifeDays = 90,
        }), 404, "Product · not found");
        AssertRefused(() => products.Update("SACHET-500", null), 400, "Product · unreadable");
        Assert.Null(products.Get("missing"));

        AssertProductCreateRefused(null, 400, "Product · unreadable");
        AssertProductCreateRefused(SachetProductWith(p => p.LineCode = " "),
            422, "Product · product line required");
        AssertProductCreateRefused(SachetProductWith(p => p.LineCode = "dispenser19l"),
            404, "Product · line not found");
        AssertProductCreateRefused(SachetProductWith(p => p.Sku = " "),
            422, "Product · SKU required");
        AssertProductCreateRefused(SachetProductWith(p => p.Sku = new string('S', 65)),
            422, "Product · SKU too long");
        AssertProductCreateRefused(SachetProductWith(p => p.Name = " "),
            422, "Product · name required");
        AssertProductCreateRefused(SachetProductWith(p => p.Name = new string('n', 201)),
            422, "Product · name too long");
        AssertProductCreateRefused(SachetProductWith(p => p.VolumeMl = 14000),
            422, "Product · volume mismatch");
        AssertProductCreateRefused(SachetProductWith(p => p.ShelfLifeDays = 0),
            422, "Product · shelf life invalid");
        AssertProductCreateRefused(SachetProductWith(p => p.TaxRateCode = new string('T', 65)),
            422, "Product · tax rate too long");
        AssertProductCreateRefused(SachetProductWith(p => p.TaxRateCode = "MISSING-RATE"),
            422, "Product · tax rate not found");
    }

    [Fact]
    public void Product_Dtos_Serialize_CamelCase_With_Source_Generated_Context()
    {
        var line = new ProductLineResponse(
            "sachet", "Sachet", "bag", 30, 500, 15000, "bags/hour", false, null, "in use");
        var lineJson = JsonSerializer.Serialize(
            new ProductLineListResponse(new List<ProductLineResponse> { line }, 1, 1),
            ConfigurationJsonContext.Default.ProductLineListResponse);
        Assert.Contains("\"items\":[", lineJson);
        Assert.Contains("\"total\":1", lineJson);
        Assert.Contains("\"inUse\":1", lineJson);
        Assert.Contains("\"code\":\"sachet\"", lineJson);
        Assert.Contains("\"label\":\"Sachet\"", lineJson);
        Assert.Contains("\"sellableVolumeMl\":15000", lineJson);
        Assert.Contains("\"capacityUnit\":\"bags/hour\"", lineJson);
        Assert.Contains("\"taxRateCode\":null", lineJson);
        Assert.Contains("\"state\":\"in use\"", lineJson);

        var productJson = JsonSerializer.Serialize(
            new ProductResponse("SACHET-500", "sachet", "Sachet", "Sachet 500 ml",
                15000, 90, "SACHET-EXEMPT"),
            ConfigurationJsonContext.Default.ProductResponse);
        Assert.Contains("\"sku\":\"SACHET-500\"", productJson);
        Assert.Contains("\"lineCode\":\"sachet\"", productJson);
        Assert.Contains("\"lineLabel\":\"Sachet\"", productJson);
        Assert.Contains("\"volumeMl\":15000", productJson);
        Assert.Contains("\"shelfLifeDays\":90", productJson);
        Assert.Contains("\"taxRateCode\":\"SACHET-EXEMPT\"", productJson);
    }

    private static TaxRateCreateRequest RateRequest(string code, string lineCode) => new()
    {
        Code = code,
        Name = $"{code} rate",
        LineCode = lineCode,
        Base = "line_net",
        EffectiveFrom = "2026-01-01",
        Parts = new List<TaxRatePartRequest>
        {
            new()
            {
                Seq = 1,
                Name = "Exempt",
                Percent = 0m,
                AmountType = "percent",
                Direction = "output",
                Inclusive = false,
                PostingKey = "2200",
                Base = "line_net",
            },
        },
    };

    private static void AssertLineCreateRefused(
        ProductLineCreateRequest? request,
        int status,
        string state)
    {
        using var db = new SqliteTenantDatabase();
        var store = new ProductLineStore(db, () => FixedNow);
        AssertRefused(() => store.Create(request), status, state);
        Assert.Equal(0, db.Exec("SELECT COUNT(*) AS n FROM configuration_product_lines")
            .Rows[0].GetInt64("n"));
    }

    private static void AssertProductCreateRefused(
        ProductCreateRequest? request,
        int status,
        string state)
    {
        using var db = new SqliteTenantDatabase();
        var lines = new ProductLineStore(db, () => FixedNow);
        lines.Create(SachetLine());
        var products = new ProductStore(db, () => FixedNow);
        AssertRefused(() => products.Create(request), status, state);
        Assert.Equal(0, db.Exec("SELECT COUNT(*) AS n FROM configuration_products")
            .Rows[0].GetInt64("n"));
    }

    private static void AssertRefused(Action action, int status, string state)
    {
        var refused = Assert.Throws<ConfigurationRefusalException>(action);
        Assert.Equal(status, refused.Status);
        Assert.Equal(state, refused.State);
    }
}
