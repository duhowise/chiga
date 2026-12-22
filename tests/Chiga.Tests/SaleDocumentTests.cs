using Chiga.Core;
using Xunit;

namespace Chiga.Tests;

public class SaleDocumentTests
{
    private static readonly DateTimeOffset FixedNow = new(2026, 12, 1, 18, 40, 0, TimeSpan.Zero);

    private static readonly (string Code, string Name, int Planned, int CreditBags)[] AStops =
    {
        ("C-001", "Maame Serwaa Provisions", 25, 12),
        ("C-002", "Golden Spoon Chop Bar", 30, 8),
        ("C-003", "Kiosk Ama", 20, 0),
        ("C-004", "Market Stall 14", 24, 0),
        ("C-005", "Nii Armah Provisions", 12, 0),
        ("C-006", "Sister Efua", 10, 0),
        ("C-007", "Tema Station Kiosk", 30, 0),
        ("C-008", "Alhaji Fuseini", 25, 0),
        ("C-009", "Mama Adjei", 20, 0),
        ("C-010", "Official Town Shop", 40, 0),
        ("C-011", "Zongo Junction Store", 36, 0),
        ("C-012", "Community 22 Kiosk", 28, 0),
    };

    private static readonly (string Code, string Name, int Planned, int CreditBags)[] BStops =
    {
        ("C-013", "Sebrepor Cold Store", 30, 0),
        ("C-014", "Kwame Asare", 25, 0),
        ("C-015", "Afienya Junction Shop", 20, 0),
        ("C-016", "Michel Camp Canteen", 35, 0),
        ("C-017", "Gbetsile Kiosk", 25, 0),
        ("C-018", "Katamanso Store", 20, 0),
        ("C-019", "Oyibi Market Stall", 15, 0),
        ("C-020", "Adjei Kojo Provisions", 40, 0),
        ("C-021", "Santeo Kiosk", 10, 0),
    };

    private static void SeedTrip(
        SqliteTenantDatabase db,
        string tripNo,
        string routeName,
        string riderCode,
        string riderName,
        string plate,
        (string Code, string Name, int Planned, int CreditBags)[] stops,
        (string BatchCode, int Bags)[] batches)
    {
        TenantMigrations.ApplyPending(db, () => FixedNow);
        var plannedBags = stops.Sum(stop => stop.Planned);
        var creditBags = stops.Sum(stop => stop.CreditBags);
        var creditMinor = creditBags * 1200L;
        var totalValue = stops.Sum(stop => stop.Planned * 1200L);
        db.Exec(
            "INSERT INTO dispatch_trip_snapshots(" +
            "trip_no, business_date, route_name, route_version, rider_code, rider_name, " +
            "vehicle_plate, vehicle_type, vehicle_capacity_bags, created_at) " +
            "VALUES (?, '2026-12-01', ?, 1, ?, ?, ?, 'Kia truck', 1000, '2026-12-01T06:00:00Z')",
            tripNo, routeName, riderCode, riderName, plate);
        db.Exec(
            "INSERT INTO dispatch_load_outs(" +
            "trip_no, business_date, route_name, route_version, status, planned_bags, " +
            "credit_bags, credit_minor, cash_bags, cash_minor, blocked_bags, blocked_minor, " +
            "total_value_minor, currency, created_by, created_at, confirmed_at, confirmed_by) " +
            "VALUES (?, '2026-12-01', ?, 1, 'loaded', ?, ?, ?, ?, ?, 0, 0, ?, 'GHS', " +
            "'Yaw Mensah', '2026-12-01T06:00:00Z', '2026-12-01T06:40:00Z', 'Yaw Mensah')",
            tripNo, routeName, plannedBags, creditBags, creditMinor,
            plannedBags - creditBags, totalValue - creditMinor, totalValue);
        for (var index = 0; index < stops.Length; index++)
        {
            var stop = stops[index];
            var limit = stop.Code switch { "C-001" => 20000L, "C-002" => 15000L, _ => 100000L };
            db.Exec(
                "INSERT OR IGNORE INTO dispatch_customers(" +
                "code, name, area, phone, type, tier, credit_limit_minor, credit_days, " +
                "active, created_by, created_at) " +
                "VALUES (?, ?, 'Ashaiman', NULL, 'retailer', 'retail', ?, 7, 1, " +
                "'Yaw Mensah', '2026-12-01T06:00:00Z')",
                stop.Code, stop.Name, limit);
            db.Exec(
                "INSERT INTO dispatch_load_out_stops(" +
                "trip_no, seq, customer_code, customer_name, planned_bags, unit_price_minor, " +
                "planned_value_minor, credit_bags, credit_minor, cash_bags, cash_minor, " +
                "credit_limit_minor, credit_days, credit_request_bags, blocked_bags, " +
                "blocked_minor, over_limit_minor, still_available_minor, gate_status, " +
                "pending_request_no, offline) " +
                "VALUES (?, ?, ?, ?, ?, 1200, ?, ?, ?, ?, ?, ?, 7, 0, 0, 0, 0, ?, ?, NULL, 0)",
                tripNo, index + 1, stop.Code, stop.Name, stop.Planned,
                stop.Planned * 1200, stop.CreditBags, stop.CreditBags * 1200,
                stop.Planned - stop.CreditBags, (stop.Planned - stop.CreditBags) * 1200,
                limit, limit - stop.CreditBags * 1200,
                stop.CreditBags > 0 ? "approved" : "cash_at_stop");
        }
        var seq = 1;
        foreach (var batch in batches)
        {
            db.Exec(
                "INSERT INTO dispatch_load_out_batches(" +
                "trip_no, seq, batch_code, expiry_date, bags, unit_cost_minor, currency, created_at) " +
                "VALUES (?, ?, ?, '2027-03-01', ?, ?, 'GHS', '2026-12-01T06:00:00Z')",
                tripNo, seq++, batch.BatchCode, batch.Bags,
                batch.BatchCode == "B-0412-B" ? 580 : 560);
            var unitCost = batch.BatchCode == "B-0412-B" ? 580 : 560;
            db.Exec(
                "INSERT OR IGNORE INTO production_batches(" +
                "batch_code, run_no, product_sku, product_name, good_bags, " +
                "cost_per_good_bag_minor, currency, expiry_date, shelf_life_days, " +
                "released_at, released_by, film_lot, created_at) " +
                "VALUES (?, ?, 'SACHET-BAG', 'Sachet bag · 500 ml', ?, ?, 'GHS', " +
                "'2027-03-01', 90, '2026-12-01T08:00:00Z', 'Auntie Akos', NULL, " +
                "'2026-12-01T08:00:00Z')",
                batch.BatchCode,
                $"R-{batch.BatchCode}",
                batch.Bags,
                unitCost);
        }
    }

    private static void InsertAllocation(
        SqliteTenantDatabase db,
        string tripNo,
        int seq,
        string code,
        string name,
        string plate,
        string riderName,
        int bags,
        string kind,
        string batchCode = "B-0412-A")
    {
        db.Exec(
            "INSERT INTO production_batch_allocations(" +
            "batch_code, kind, bags, trip_no, stop_seq, customer_code, customer_name, " +
            "vehicle_plate, rider_name, documents, value_minor, occurred_on, created_by, created_at) " +
            "VALUES (?, ?, ?, ?, ?, ?, ?, ?, ?, NULL, ?, '2026-12-01', 'Yaw Mensah', " +
            "'2026-12-01T18:00:00Z')",
            batchCode, kind, bags, tripNo, seq, code, name, plate, riderName,
            kind == "delivered" ? bags * 1200 : null);
    }

    private static void SeedA(SqliteTenantDatabase db)
    {
        SeedTrip(db, "T-1201-A", "ASH-01 Ashaiman", "R-001", "Musah Ibrahim",
            "GT-4521-24", AStops, new[] { ("B-0412-A", 300) });
        int[] delivered = { 25, 28, 20, 24, 12, 10, 30, 25, 20, 40, 36 };
        for (var index = 0; index < delivered.Length; index++)
        {
            var stop = AStops[index];
            InsertAllocation(db, "T-1201-A", index + 1, stop.Code, stop.Name,
                "GT-4521-24", "Musah Ibrahim", delivered[index], "delivered");
        }
        InsertAllocation(db, "T-1201-A", 2, AStops[1].Code, AStops[1].Name,
            "GT-4521-24", "Musah Ibrahim", 2, "unsold_return");
        InsertAllocation(db, "T-1201-A", 12, AStops[11].Code, AStops[11].Name,
            "GT-4521-24", "Musah Ibrahim", 28, "unsold_return");
    }

    private static void SeedB(SqliteTenantDatabase db)
    {
        SeedTrip(db, "T-1201-B", "ASH-02 Afienya", "R-002", "Kofi Ansah",
            "GT-8832-22", BStops, new[] { ("B-0412-A", 189), ("B-0412-B", 31) });
        int[] deliveredA = { 30, 25, 20, 35, 25, 20, 15, 19 };
        for (var index = 0; index < deliveredA.Length; index++)
        {
            var stop = BStops[index];
            InsertAllocation(db, "T-1201-B", index + 1, stop.Code, stop.Name,
                "GT-8832-22", "Kofi Ansah", deliveredA[index], "delivered");
        }
        InsertAllocation(db, "T-1201-B", 8, BStops[7].Code, BStops[7].Name,
            "GT-8832-22", "Kofi Ansah", 16, "delivered", "B-0412-B");
        InsertAllocation(db, "T-1201-B", 8, BStops[7].Code, BStops[7].Name,
            "GT-8832-22", "Kofi Ansah", 5, "unsold_return", "B-0412-B");
        InsertAllocation(db, "T-1201-B", 9, BStops[8].Code, BStops[8].Name,
            "GT-8832-22", "Kofi Ansah", 10, "unsold_return", "B-0412-B");
    }

    private static TripSettlementPostRequest ARequest()
    {
        return new TripSettlementPostRequest
        {
            Stops = new List<SettlementStopPostRequest>
            {
                Stop(1, "served", 25, 0, 12_000, 3_600, 14_400),
                Stop(2, "partial", 28, 2, 24_000, 0, 9_600, returnReason: "unsold"),
                Stop(3, "served", 20, 0, 0, 24_000, 0),
                Stop(4, "served", 24, 0, 28_800, 0, 0),
                Stop(5, "served", 12, 0, 14_400, 0, 0),
                Stop(6, "served", 10, 0, 12_000, 0, 0),
                Stop(7, "served", 30, 0, 36_000, 0, 0),
                Stop(8, "served", 25, 0, 30_000, 0, 0),
                Stop(9, "served", 20, 0, 24_000, 0, 0),
                Stop(10, "served", 40, 0, 0, 48_000, 0),
                Stop(11, "served", 36, 0, 16_800, 26_400, 0),
                Stop(12, "skipped", 0, 28, 0, 0, 0, skipReason: "shop_closed"),
            },
        };
    }

    private static TripSettlementPostRequest BRequest()
    {
        return new TripSettlementPostRequest
        {
            VarianceReason = "cash_short",
            VarianceNote = "cash short",
            Stops = new List<SettlementStopPostRequest>
            {
                Stop(1, "served", 30, 0, 0, 36_000, 0),
                Stop(2, "served", 25, 0, 18_500, 11_500, 0),
                Stop(3, "served", 20, 0, 24_000, 0, 0),
                Stop(4, "served", 35, 0, 42_000, 0, 0),
                Stop(5, "served", 25, 0, 30_000, 0, 0),
                Stop(6, "served", 20, 0, 24_000, 0, 0),
                Stop(7, "served", 15, 0, 18_000, 0, 0),
                Stop(8, "partial", 35, 5, 33_500, 0, 0, returnReason: "unsold"),
                Stop(9, "skipped", 0, 10, 0, 0, 0, skipReason: "owner_absent"),
            },
        };
    }

    private static SettlementStopPostRequest Stop(
        int seq,
        string outcome,
        int delivered,
        int returned,
        long cash,
        long momo,
        long credit,
        string? returnReason = null,
        string? skipReason = null)
    {
        return new SettlementStopPostRequest
        {
            Seq = seq,
            Outcome = outcome,
            DeliveredBags = delivered,
            ReturnedBags = returned,
            CashMinor = cash,
            MomoMinor = momo,
            CreditMinor = credit,
            ReturnReason = returnReason,
            SkipReason = skipReason,
        };
    }

    private static void SeedMoneyAccounts(SqliteTenantDatabase db)
    {
        db.Exec(
            "INSERT OR IGNORE INTO money_accounts(code, name, kind, msisdn, float_target_minor, currency, created_at) " +
            "VALUES ('cash', 'Cash box', 'cash', NULL, 0, 'GHS', '2026-12-01T06:00:00Z')");
        db.Exec(
            "INSERT OR IGNORE INTO money_accounts(code, name, kind, msisdn, float_target_minor, currency, created_at) " +
            "VALUES ('momo', 'MTN MoMo', 'momo', '024 400 0001', 50000, 'GHS', '2026-12-01T06:00:00Z')");
    }

    [Fact]
    public void Sale_Documents_Post_One_Per_Sale_With_Allocation_Ties_And_Repeat_First()
    {
        using var db = new SqliteTenantDatabase();
        SeedA(db);
        SeedB(db);
        var settlement = new SettlementStore(db, () => FixedNow);
        settlement.Post("T-1201-A", ARequest(), "Yaw Mensah");
        settlement.Post("T-1201-B", BRequest(), "Yaw Mensah");
        var sales = new SaleDocumentStore(db, () => FixedNow);

        var receipt = sales.GetSaleDocument("SR-1201-A02");
        Assert.Equal("sale_receipt", receipt.DocType);
        Assert.Equal("Sale receipt", receipt.DocLabel);
        Assert.Equal("Golden Spoon Chop Bar", receipt.CustomerName);
        Assert.Equal("T-1201-A", receipt.TripNo);
        Assert.Equal(2, receipt.StopSeq);
        Assert.Equal("Sachet bag · 500 ml", receipt.ProductName);
        Assert.Equal(24000, receipt.TotalMinor);
        Assert.Equal(24000, receipt.PaidCashMinor);
        Assert.Equal(0, receipt.PaidMomoMinor);
        Assert.Equal(0, receipt.CreditMinor);
        Assert.Equal(11200, receipt.CostMinor);
        Assert.Equal(12800, receipt.GrossMarginMinor);
        Assert.Equal(new[] { "B-0412-A" }, receipt.BatchCodes);
        Assert.Equal("SR-1201-A02", receipt.ReceiptDocNo);
        Assert.Equal("INV-0892", receipt.InvoiceDocNo);
        Assert.Empty(receipt.CreditNotes);
        Assert.Empty(receipt.Payments);
        Assert.Single(receipt.Lines);
        Assert.Equal(20, receipt.Lines[0].Quantity);
        Assert.Equal(1200, receipt.Lines[0].UnitPriceMinor);
        Assert.Single(receipt.Lines[0].BatchAllocations);
        Assert.Equal("B-0412-A", receipt.Lines[0].BatchAllocations[0].BatchCode);
        Assert.Equal(20, receipt.Lines[0].BatchAllocations[0].Quantity);
        Assert.All(receipt.Checks, check => Assert.True(check.Holds));
        Assert.Contains(receipt.Checks, check =>
            check.Label == "Check · 20 bags × 12.00 = 240.00" && check.Value == "240.00");
        Assert.Contains(receipt.Checks, check =>
            check.Label == "Check · 20 bags allocated = 20 sold" && check.Value == "20");

        var invoice = sales.GetSaleDocument("INV-0891");
        Assert.Equal("invoice", invoice.DocType);
        Assert.Equal("Credit invoice", invoice.DocLabel);
        Assert.Equal("Maame Serwaa Provisions", invoice.CustomerName);
        Assert.Equal(14400, invoice.TotalMinor);
        Assert.Equal(14400, invoice.CreditMinor);
        Assert.Equal(0, invoice.PaidCashMinor);
        Assert.Equal(20000, invoice.CreditLimitMinor);
        Assert.Equal(5600, invoice.LimitAfterMinor);
        Assert.Equal(14400, invoice.OutstandingMinor);
        Assert.Equal("SR-1201-A01", invoice.ReceiptDocNo);
        Assert.Equal("INV-0891", invoice.InvoiceDocNo);
        Assert.Equal(12, invoice.Lines[0].Quantity);
        Assert.Equal(12, invoice.Lines[0].BatchAllocations.Sum(item => item.Quantity));
        Assert.All(invoice.Checks, check => Assert.True(check.Holds));
        Assert.Contains(invoice.Checks, check =>
            check.Label == "Check · 200.00 − 144.00 = 56.00" && check.Value == "56.00");
        Assert.Contains(invoice.Checks, check =>
            check.Label == "Check · 12 bags allocated = 12 credited" && check.Value == "12");

        var splitReceipt = sales.GetSaleDocument("SR-1201-B08");
        Assert.Equal(35, splitReceipt.Lines[0].Quantity);
        Assert.Equal(2, splitReceipt.Lines[0].BatchAllocations.Count);
        Assert.Equal("B-0412-A", splitReceipt.Lines[0].BatchAllocations[0].BatchCode);
        Assert.Equal(19, splitReceipt.Lines[0].BatchAllocations[0].Quantity);
        Assert.Equal("B-0412-B", splitReceipt.Lines[0].BatchAllocations[1].BatchCode);
        Assert.Equal(16, splitReceipt.Lines[0].BatchAllocations[1].Quantity);
        Assert.Equal(42000, splitReceipt.TotalMinor);
        Assert.Equal(33500, splitReceipt.PaidCashMinor);
        Assert.Equal(-8500, splitReceipt.VarianceMinor);
        Assert.Equal(19920, splitReceipt.CostMinor);
        Assert.All(splitReceipt.Checks, check => Assert.True(check.Holds));
        Assert.Contains(splitReceipt.Checks, check =>
            check.Label == "Check · 35 bags × 12.00 = 420.00" && check.Value == "420.00");
        Assert.Contains(splitReceipt.Checks, check =>
            check.Label == "Check · 335.00 + 0.00 + 85.00 short = 420.00" && check.Value == "420.00");

        var all = sales.ListSaleDocuments(null, null, null, null);
        Assert.Equal(21, all.TotalDocuments);
        Assert.Equal(19, all.ReceiptDocuments);
        Assert.Equal(2, all.InvoiceDocuments);
        Assert.Equal(475, all.Bags);
        Assert.Equal(570000, all.ValueMinor);
        Assert.All(all.Checks, check => Assert.True(check.Holds));
        Assert.Contains(all.Checks, check =>
            check.Label == "Check · 19 receipts + 2 invoices = 21 documents" && check.Value == "21");
        Assert.Contains(all.Checks, check =>
            check.Label == "Check · 475 bags documented = 475 sold" && check.Value == "475");
        var tripA = sales.ListSaleDocuments("T-1201-A", null, null, null);
        Assert.Equal(13, tripA.TotalDocuments);
        Assert.Equal(11, tripA.ReceiptDocuments);
        Assert.Equal(2, tripA.InvoiceDocuments);
        Assert.Equal(270, tripA.Bags);
        Assert.Equal(324000, tripA.ValueMinor);

        foreach (var doc in db.Exec("SELECT doc_no, doc_type FROM sale_documents").Rows)
        {
            var docNo = doc.GetString("doc_no");
            var lineQty = db.Exec(
                "SELECT COALESCE(SUM(quantity), 0) AS qty FROM sale_document_lines WHERE doc_no = ? COLLATE NOCASE",
                docNo).Rows[0].GetInt64("qty");
            var batchQty = db.Exec(
                "SELECT COALESCE(SUM(quantity), 0) AS qty FROM sale_document_batches WHERE doc_no = ? COLLATE NOCASE",
                docNo).Rows[0].GetInt64("qty");
            Assert.Equal(lineQty, batchQty);
        }
        foreach (var stop in db.Exec(
                     "SELECT trip_no, seq FROM trip_settlement_stops WHERE delivered_bags > 0").Rows)
        {
            var tripNo = stop.GetString("trip_no");
            var seq = stop.GetInt64("seq");
            var allocated = db.Exec(
                "SELECT COALESCE(SUM(delivered_bags), 0) AS qty FROM trip_settlement_batches " +
                "WHERE trip_no = ? COLLATE NOCASE AND stop_seq = ?",
                tripNo, seq).Rows[0].GetInt64("qty");
            var documented = db.Exec(
                "SELECT COALESCE(SUM(b.quantity), 0) AS qty FROM sale_document_batches b " +
                "JOIN sale_documents d ON d.doc_no = b.doc_no COLLATE NOCASE " +
                "WHERE d.trip_no = ? COLLATE NOCASE AND d.stop_seq = ?",
                tripNo, seq).Rows[0].GetInt64("qty");
            Assert.Equal(allocated, documented);
        }

        var repeat = sales.PostSegment(new SaleDocumentPostRequest
        {
            TripNo = "T-1201-A",
            StopSeq = 2,
            DocType = "sale_receipt",
        }, "Yaw Mensah");
        Assert.False(repeat.Created);
        Assert.Equal("SR-1201-A02", repeat.Document.DocNo);
        Assert.Equal(21, sales.ListSaleDocuments(null, null, null, null).TotalDocuments);

        var none = Assert.Throws<ConfigurationRefusalException>(() =>
            sales.PostSegment(new SaleDocumentPostRequest
            {
                TripNo = "T-1201-A",
                StopSeq = 3,
                DocType = "invoice",
            }, "Yaw Mensah"));
        Assert.Equal(422, none.Status);
        Assert.Equal("Sale document · not a sale", none.State);
        var unposted = Assert.Throws<ConfigurationRefusalException>(() =>
            sales.PostSegment(new SaleDocumentPostRequest
            {
                TripNo = "T-NOPE",
                StopSeq = 1,
                DocType = "sale_receipt",
            }, "Yaw Mensah"));
        Assert.Equal(422, unposted.Status);
        Assert.Equal("Sale document · settlement not posted", unposted.State);

        Assert.ThrowsAny<Exception>(() =>
            db.Exec("UPDATE sale_documents SET total_minor = 1 WHERE doc_no = 'INV-0891'"));
        Assert.ThrowsAny<Exception>(() =>
            db.Exec("DELETE FROM sale_document_batches WHERE doc_no = 'INV-0891'"));
    }

    [Fact]
    public void Credit_Notes_And_Payments_Link_Invoice_And_Keep_Debtors_Tied()
    {
        using var db = new SqliteTenantDatabase();
        SeedA(db);
        SeedB(db);
        SeedMoneyAccounts(db);
        var now = FixedNow;
        var settlement = new SettlementStore(db, () => now);
        settlement.Post("T-1201-A", ARequest(), "Yaw Mensah");
        settlement.Post("T-1201-B", BRequest(), "Yaw Mensah");
        var sales = new SaleDocumentStore(db, () => now);

        now = new DateTimeOffset(2026, 12, 2, 9, 40, 0, TimeSpan.Zero);
        var note = sales.PostCreditNote(new CreditNotePostRequest
        {
            InvoiceDocNo = "INV-0891",
            Bags = 2,
            BusinessDate = "2026-12-02",
        }, "Comfort Boateng");
        Assert.Equal("CN-0001", note.DocNo);
        Assert.Equal("posted", note.Status);
        Assert.Equal("INV-0891", note.InvoiceDocNo);
        Assert.Equal("Maame Serwaa Provisions", note.CustomerName);
        Assert.Equal(14400, note.InvoiceInvoicedMinor);
        Assert.Equal(12000, note.InvoiceLeftOpenMinor);
        Assert.Equal(2, note.Bags);
        Assert.Equal(1200, note.UnitPriceMinor);
        Assert.Equal(2400, note.CreditMinor);
        Assert.Equal(0, note.DiscountMinor);
        Assert.Equal(0, note.TaxMinor);
        Assert.Equal(2400, note.CreditNoteTotalMinor);
        Assert.Equal(12000, note.CreditBalanceMinor);
        Assert.Equal(12000, note.PaymentDueMinor);
        Assert.Equal(12000, note.ReceivablesAfterMinor);
        Assert.Equal(2, note.OpenDebtorsCount);
        Assert.Equal(21600, note.OpenDebtorsMinor);
        Assert.Equal(1, note.OtherDebtorsCount);
        Assert.Equal(9600, note.OtherDebtorsMinor);
        Assert.Equal(0, note.CashMovedMinor);
        Assert.Equal("Receivables", note.ReceivableAccount);
        Assert.Equal("Sales · returned", note.RevenueAccount);
        Assert.All(note.Checks, check => Assert.True(check.Holds));
        Assert.Contains(note.Checks, check =>
            check.Label == "Check · 144.00 − 24.00 = 120.00" && check.Value == "120.00");
        Assert.Contains(note.Checks, check =>
            check.Label == "Check · 2 bags × 12.00 = 24.00" && check.Value == "24.00");
        Assert.Contains(note.Checks, check =>
            check.Label == "Check · payment due = 120.00" && check.Value == "120.00");

        var invoiceAfterNote = sales.GetSaleDocument("INV-0891");
        Assert.Single(invoiceAfterNote.CreditNotes);
        Assert.Equal("CN-0001", invoiceAfterNote.CreditNotes[0].DocNo);
        Assert.Equal(2400, invoiceAfterNote.CreditNotes[0].TotalMinor);
        Assert.Equal(12000, invoiceAfterNote.OutstandingMinor);
        Assert.Empty(invoiceAfterNote.Payments);
        Assert.All(invoiceAfterNote.Checks, check => Assert.True(check.Holds));

        var tooMany = Assert.Throws<ConfigurationRefusalException>(() =>
            sales.PostCreditNote(new CreditNotePostRequest
            {
                InvoiceDocNo = "INV-0891",
                Bags = 11,
                BusinessDate = "2026-12-02",
            }, "Comfort Boateng"));
        Assert.Equal(422, tooMany.Status);
        Assert.Equal("Credit note · bags exceed", tooMany.State);
        var badDate = Assert.Throws<ConfigurationRefusalException>(() =>
            sales.PostCreditNote(new CreditNotePostRequest
            {
                InvoiceDocNo = "INV-0891",
                Bags = 1,
                BusinessDate = "02/12/2026",
            }, "Comfort Boateng"));
        Assert.Equal(422, badDate.Status);
        Assert.Equal("Credit note · date invalid", badDate.State);
        var notInvoice = Assert.Throws<ConfigurationRefusalException>(() =>
            sales.PostCreditNote(new CreditNotePostRequest
            {
                InvoiceDocNo = "SR-1201-A01",
                Bags = 1,
                BusinessDate = "2026-12-02",
            }, "Comfort Boateng"));
        Assert.Equal(404, notInvoice.Status);
        Assert.Equal("Invoice · not found", notInvoice.State);

        now = new DateTimeOffset(2026, 12, 2, 10, 0, 0, TimeSpan.Zero);
        var payment = sales.RecordPayment(new PaymentPostRequest
        {
            CustomerCode = "C-001",
            AmountMinor = 12000,
            Method = "momo",
            AccountCode = "momo",
            Reference = "MM-4502",
            BusinessDate = "2026-12-02",
        }, "Auntie Akos");
        Assert.Equal("PAY-0001", payment.PaymentNo);
        Assert.Equal("posted", payment.Status);
        Assert.Equal("C-001", payment.CustomerCode);
        Assert.Equal("Maame Serwaa Provisions", payment.CustomerName);
        Assert.Equal(14400, payment.InvoiceOpenMinor);
        Assert.Equal(2400, payment.CreditedMinor);
        Assert.Equal(12000, payment.OwesBeforeMinor);
        Assert.Equal(0, payment.OwesAfterMinor);
        Assert.Equal("2026-12-08", payment.OldestDueDate);
        Assert.Equal(1, payment.OpenInvoiceCount);
        Assert.Equal(new[] { "INV-0891" }, payment.OpenInvoiceDocNos);
        Assert.Equal(12000, payment.AmountMinor);
        Assert.Equal(12000, payment.AppliedMinor);
        Assert.Equal(0, payment.UnappliedMinor);
        Assert.Equal("momo", payment.Method);
        Assert.Equal("momo", payment.AccountCode);
        Assert.Equal("MTN MoMo", payment.AccountName);
        Assert.Equal("024 400 0001", payment.AccountMsisdn);
        Assert.Equal("MM-4502", payment.Reference);
        Assert.Equal("2026-12-02", payment.BusinessDate);
        Assert.Equal("Auntie Akos", payment.ReceivedBy);
        Assert.Equal(12000, payment.ReceivableEffectMinor);
        Assert.Equal(12000, payment.CashEffectMinor);
        Assert.Equal(2, payment.DebtorsBeforeCount);
        Assert.Equal(21600, payment.DebtorsBeforeMinor);
        Assert.Equal(1, payment.DebtorsAfterCount);
        Assert.Equal(9600, payment.DebtorsAfterMinor);
        Assert.Single(payment.Allocations);
        Assert.Equal("INV-0891", payment.Allocations[0].InvoiceDocNo);
        Assert.Equal(12000, payment.Allocations[0].AppliedMinor);
        Assert.Equal(new[] { "CN-0001" }, payment.CreditNoteDocNos);
        Assert.All(payment.Checks, check => Assert.True(check.Holds));
        Assert.Contains(payment.Checks, check =>
            check.Label == "Check · 144.00 − 24.00 = 120.00" && check.Value == "120.00");
        Assert.Contains(payment.Checks, check =>
            check.Label == "Check · 120.00 allocated + 0.00 unapplied = 120.00 paid"
            && check.Value == "120.00");
        Assert.Contains(payment.Checks, check =>
            check.Label == "Check · 216.00 debtors − 120.00 = 96.00" && check.Value == "96.00");

        var invoiceAfterPayment = sales.GetSaleDocument("INV-0891");
        Assert.Single(invoiceAfterPayment.Payments);
        Assert.Equal("PAY-0001", invoiceAfterPayment.Payments[0].PaymentNo);
        Assert.Equal(12000, invoiceAfterPayment.Payments[0].AppliedMinor);
        Assert.Equal(0, invoiceAfterPayment.OutstandingMinor);
        Assert.All(invoiceAfterPayment.Checks, check => Assert.True(check.Holds));
        Assert.Contains(invoiceAfterPayment.Checks, check =>
            check.Label == "Check · 144.00 − 24.00 − 120.00 = 0.00" && check.Value == "0.00");

        var noteAfterPayment = sales.GetCreditNote("CN-0001");
        Assert.Equal(0, noteAfterPayment.InvoiceLeftOpenMinor);
        Assert.Equal(0, noteAfterPayment.PaymentDueMinor);
        Assert.Equal(new[] { "PAY-0001" }, noteAfterPayment.PaymentDocNos);
        Assert.All(noteAfterPayment.Checks, check => Assert.True(check.Holds));

        var fetchedPayment = sales.GetPayment("PAY-0001");
        Assert.Equal(payment.AmountMinor, fetchedPayment.AmountMinor);
        Assert.Equal(payment.DebtorsAfterMinor, fetchedPayment.DebtorsAfterMinor);

        var missingCustomer = Assert.Throws<ConfigurationRefusalException>(() =>
            sales.RecordPayment(new PaymentPostRequest
            {
                CustomerCode = "C-NOPE",
                AmountMinor = 100,
                Method = "cash",
            }, "Auntie Akos"));
        Assert.Equal(422, missingCustomer.Status);
        Assert.Equal("Payment · customer not found", missingCustomer.State);
        var zeroAmount = Assert.Throws<ConfigurationRefusalException>(() =>
            sales.RecordPayment(new PaymentPostRequest
            {
                CustomerCode = "C-001",
                AmountMinor = 0,
                Method = "cash",
            }, "Auntie Akos"));
        Assert.Equal(422, zeroAmount.Status);
        Assert.Equal("Payment · amount invalid", zeroAmount.State);
        var missingReference = Assert.Throws<ConfigurationRefusalException>(() =>
            sales.RecordPayment(new PaymentPostRequest
            {
                CustomerCode = "C-001",
                AmountMinor = 100,
                Method = "momo",
            }, "Auntie Akos"));
        Assert.Equal(422, missingReference.Status);
        Assert.Equal("Payment · reference required", missingReference.State);
        var wrongAccount = Assert.Throws<ConfigurationRefusalException>(() =>
            sales.RecordPayment(new PaymentPostRequest
            {
                CustomerCode = "C-001",
                AmountMinor = 100,
                Method = "cash",
                AccountCode = "momo",
            }, "Auntie Akos"));
        Assert.Equal(422, wrongAccount.Status);
        Assert.Equal("Payment · account kind invalid", wrongAccount.State);
        var missingPayment = Assert.Throws<ConfigurationRefusalException>(() =>
            sales.GetPayment("PAY-9999"));
        Assert.Equal(404, missingPayment.Status);
        Assert.Equal("Payment · not found", missingPayment.State);

        Assert.ThrowsAny<Exception>(() =>
            db.Exec("UPDATE credit_notes SET total_minor = 1 WHERE doc_no = 'CN-0001'"));
        Assert.ThrowsAny<Exception>(() =>
            db.Exec("DELETE FROM payment_allocations WHERE payment_no = 'PAY-0001'"));
        Assert.ThrowsAny<Exception>(() =>
            db.Exec("UPDATE customer_payments SET amount_minor = 1 WHERE payment_no = 'PAY-0001'"));
    }
}
