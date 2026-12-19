using Chiga.Core;
using Xunit;

namespace Chiga.Tests;

public class TelemetryTests
{
    private static readonly DateTimeOffset FixedNow =
        new(2026, 12, 15, 6, 10, 0, TimeSpan.Zero);

    private static SqliteTenantDatabase NewTenant(bool withNorm = true)
    {
        var db = new SqliteTenantDatabase();
        TenantMigrations.ApplyPending(db, () => FixedNow);
        db.Exec(
            "INSERT INTO production_runs(run_no, batch_code, business_date, machine, shift, " +
            "operator_name, product_sku, product_name, shelf_life_days, expiry_date, " +
            "water_source, water_drawn_litres, bags_produced, bags_rejected, status, " +
            "created_by, created_at) VALUES ('R-0411', 'B-0412-A', '2026-12-15', 'M-01', " +
            "'A', 'Yaw Mensah', 'SACHET-BAG', 'Sachet water · bag', 90, '2027-03-15', " +
            "'borehole', '7335', 495, 6, 'planned', 'Yaw Mensah', '2026-12-15T06:00:00Z')");
        if (withNorm)
        {
            var settings = new SettingsStore(db, () => FixedNow);
            settings.Put("production.film.grams_per_bag", new SettingPutRequest
            {
                Value = "60.0",
                EffectiveFrom = "2026-11-01",
            });
            settings.Put("production.film.tolerance.percent", new SettingPutRequest
            {
                Value = "2.0",
                EffectiveFrom = "2026-11-01",
            });
        }
        return db;
    }

    private static TelemetryEventRequest Event(
        string id,
        string channel,
        long sequence,
        decimal reading,
        string machine = "M-01",
        string runNo = "R-0411") => new()
        {
            EventId = id,
            Machine = machine,
            Channel = channel,
            Sequence = sequence,
            Reading = reading,
            RunNo = runNo,
        };

    private static long Count(SqliteTenantDatabase db, string table)
        => db.Exec($"SELECT COUNT(*) AS n FROM {table}").Rows[0].GetInt64("n");

    private static void AssertRefused(
        Action action,
        int status,
        string state)
    {
        var refused = Assert.Throws<ConfigurationRefusalException>(action);
        Assert.Equal(status, refused.Status);
        Assert.Equal(state, refused.State);
    }

    [Fact]
    public void Ingest_Accepts_Machine_Channels_And_Derives_Film_Grams_Per_Bag()
    {
        using var db = NewTenant();
        var store = new TelemetryStore(db, () => FixedNow);

        var bags = store.Ingest(
            Event("EV-0042", TelemetryStore.ChannelSealerCount, 42, 495m),
            "Telemetry gateway");
        Assert.True(bags.Accepted);
        Assert.False(bags.Duplicate);
        Assert.Equal("accepted", bags.State);
        Assert.Equal("Accepted", bags.StateLabel);
        Assert.Null(bags.Error);
        Assert.Equal("Sealing count", bags.ChannelLabel);
        Assert.Equal("495 bags", bags.ReadingLabel);
        Assert.Null(bags.FilmGramsPerBag);

        var film = store.Ingest(
            Event("EV-0043", TelemetryStore.ChannelFilmKg, 43, 30.5m),
            "Telemetry gateway");
        Assert.True(film.Accepted);
        Assert.Equal("30.5 kg", film.ReadingLabel);
        Assert.Equal(61.62m, film.FilmGramsPerBag);

        var water = store.Ingest(
            Event("EV-0118", TelemetryStore.ChannelWaterPulse, 118, 12450m),
            "Telemetry gateway");
        var ecg = store.Ingest(
            Event("EV-0119", TelemetryStore.ChannelEcgPulse, 119, 8920m),
            "Telemetry gateway");
        var summary = store.GetRunSummary("R-0411");
        Assert.NotNull(summary);
        Assert.Equal("R-0411", summary!.RunNo);
        Assert.Equal("B-0412-A", summary.BatchCode);
        Assert.Equal("M-01", summary.Machine);
        Assert.Equal(495, summary.Bags);
        Assert.Equal(30.5m, summary.FilmKg);
        Assert.Equal(61.62m, summary.FilmGramsPerBag);
        Assert.Equal(60.0m, summary.FilmNormGramsPerBag);
        Assert.Equal(2.0m, summary.TolerancePercent);
        Assert.Equal(2.7m, summary.DeviationPercent);
        Assert.Equal("flagged", summary.NormState);
        Assert.Equal("Flagged", summary.NormStateLabel);
        Assert.Equal(12450, summary.WaterPulses);
        Assert.Equal(8920, summary.EcgPulses);
        Assert.Equal(4, summary.AcceptedEvents);
        Assert.True(film.Accepted);
        Assert.True(water.Accepted);
        Assert.True(ecg.Accepted);

        var list = store.List();
        Assert.Equal(4, list.AcceptedCount);
        Assert.Equal(0, list.DuplicateCount);
        Assert.Equal(4, list.Rows.Count);
        Assert.Equal(TelemetryStore.Note, list.Note);
        Assert.Equal("15 Dec 2026", list.AsOfLabel);
        Assert.Equal(
            "Check · 4 accepted + 0 duplicate = 4 events",
            list.Checks[0].Label);
        Assert.True(list.Checks[0].Holds);
        Assert.Equal(
            "Check · 30.5 kg × 1000 ÷ 495 bags = 61.62 g/bag",
            list.Checks[1].Label);
        Assert.True(list.Checks[1].Holds);
        Assert.Equal("30.5 kg", list.Rows[1].ReadingLabel);
        Assert.Equal("Accepted", list.Rows[1].StateLabel);
        Assert.Equal("15 Dec 06:10", list.Rows[1].RecordedLabel);
    }

    [Fact]
    public void Duplicate_Stream_Or_Event_Is_Rejected_And_Logged_Without_A_Second_Event()
    {
        using var db = NewTenant();
        var store = new TelemetryStore(db, () => FixedNow);
        var first = store.Ingest(
            Event("EV-0042", TelemetryStore.ChannelSealerCount, 42, 495m),
            "Telemetry gateway");
        Assert.True(first.Accepted);

        var sameEvent = store.Ingest(
            Event("EV-0042", TelemetryStore.ChannelSealerCount, 43, 495m),
            "Telemetry gateway");
        Assert.False(sameEvent.Accepted);
        Assert.True(sameEvent.Duplicate);
        Assert.Equal("duplicate", sameEvent.State);
        Assert.Equal("Duplicate", sameEvent.StateLabel);
        Assert.Equal("Telemetry · duplicate", sameEvent.Error);

        var sameStream = store.Ingest(
            Event("EV-0042-B", TelemetryStore.ChannelSealerCount, 42, 495m),
            "Telemetry gateway");
        Assert.False(sameStream.Accepted);
        Assert.True(sameStream.Duplicate);
        Assert.Equal("Telemetry · duplicate", sameStream.Error);

        Assert.Equal(1, Count(db, "production_telemetry_events"));
        Assert.Equal(2, Count(db, "production_telemetry_rejections"));
        var list = store.List();
        Assert.Equal(1, list.AcceptedCount);
        Assert.Equal(2, list.DuplicateCount);
        Assert.Equal(3, list.Rows.Count);
        Assert.Equal(2, list.Rows.Count(row => row.State == "duplicate"
            && row.StateLabel == "Duplicate"));
        Assert.Equal(
            "Check · 1 accepted + 2 duplicate = 3 events",
            list.Checks[0].Label);
        Assert.True(list.Checks[0].Holds);
    }

    [Fact]
    public void Film_Grams_Per_Bag_Updates_On_Each_Accepted_Reading()
    {
        using var db = NewTenant();
        var store = new TelemetryStore(db, () => FixedNow);
        var bags = store.Ingest(
            Event("EV-1", TelemetryStore.ChannelSealerCount, 1, 500m),
            "Telemetry gateway");
        Assert.True(bags.Accepted);
        Assert.Null(bags.FilmGramsPerBag);
        var normWaiting = store.GetRunSummary("R-0411");
        Assert.Equal("no_reading", normWaiting!.NormState);
        Assert.Equal("No reading", normWaiting.NormStateLabel);

        var firstFilm = store.Ingest(
            Event("EV-2", TelemetryStore.ChannelFilmKg, 1, 30.0m),
            "Telemetry gateway");
        Assert.Equal(60.0m, firstFilm.FilmGramsPerBag);
        var inNorm = store.GetRunSummary("R-0411");
        Assert.Equal("in_norm", inNorm!.NormState);
        Assert.Equal("In norm", inNorm.NormStateLabel);
        Assert.Equal(0m, inNorm.DeviationPercent);

        var secondFilm = store.Ingest(
            Event("EV-3", TelemetryStore.ChannelFilmKg, 2, 1.5m),
            "Telemetry gateway");
        Assert.Equal(63.0m, secondFilm.FilmGramsPerBag);
        var flagged = store.GetRunSummary("R-0411");
        Assert.Equal("flagged", flagged!.NormState);
        Assert.Equal(5.0m, flagged.DeviationPercent);
        Assert.Equal(31.5m, flagged.FilmKg);
        Assert.Equal(500, flagged.Bags);
        Assert.Equal(3, flagged.AcceptedEvents);
    }

    [Fact]
    public void Summary_Reports_No_Norm_When_Settings_Are_Missing()
    {
        using var db = NewTenant(withNorm: false);
        var store = new TelemetryStore(db, () => FixedNow);
        store.Ingest(Event("EV-1", TelemetryStore.ChannelSealerCount, 1, 495m), "gw");
        var film = store.Ingest(Event("EV-2", TelemetryStore.ChannelFilmKg, 2, 30.5m), "gw");
        Assert.Equal(61.62m, film.FilmGramsPerBag);
        var summary = store.GetRunSummary("R-0411");
        Assert.Equal("no_norm", summary!.NormState);
        Assert.Equal("No norm", summary.NormStateLabel);
        Assert.Null(summary.FilmNormGramsPerBag);
        Assert.Null(summary.DeviationPercent);
    }

    [Fact]
    public void List_Filters_By_Run_And_Empty_Run_List_Holds_Zeros()
    {
        using var db = NewTenant();
        var store = new TelemetryStore(db, () => FixedNow);
        store.Ingest(Event("EV-1", TelemetryStore.ChannelSealerCount, 1, 495m), "gw");
        var filtered = store.List("R-0411");
        Assert.Equal(1, filtered.AcceptedCount);
        Assert.Single(filtered.Rows);
        Assert.Single(filtered.Runs);
        var empty = store.List("R-9999");
        Assert.Equal(0, empty.AcceptedCount);
        Assert.Equal(0, empty.DuplicateCount);
        Assert.Empty(empty.Rows);
        Assert.Empty(empty.Runs);
        Assert.Equal("Check · 0 accepted + 0 duplicate = 0 events", empty.Checks[0].Label);
        Assert.True(empty.Checks[0].Holds);
        Assert.Null(store.GetRunSummary("R-9999"));
    }

    [Fact]
    public void Prepare_Normalizes_The_Event_For_The_Queue()
    {
        using var db = NewTenant();
        var store = new TelemetryStore(db, () => FixedNow);
        var prepared = store.Prepare(new TelemetryEventRequest
        {
            EventId = " EV-0042 ",
            Machine = " m-01 ",
            Channel = " SEALER_COUNT ",
            Sequence = 42,
            Reading = 495m,
            RunNo = " r-0411 ",
            OccurredAt = "2026-12-15T06:05:00Z",
        });

        Assert.Equal("EV-0042", prepared.EventId);
        Assert.Equal("M-01", prepared.Machine);
        Assert.Equal("sealer_count", prepared.Channel);
        Assert.Equal(42, prepared.Sequence);
        Assert.Equal(495m, prepared.Reading);
        Assert.Equal("R-0411", prepared.RunNo);
        Assert.Equal("2026-12-15T06:05:00.0000000+00:00", prepared.OccurredAt);
    }

    [Fact]
    public void Validation_Refuses_Missing_Fields_Unknown_Channel_Run_And_Machine_Mismatch()
    {
        using var db = NewTenant();
        var store = new TelemetryStore(db, () => FixedNow);
        var good = Event("EV-1", TelemetryStore.ChannelSealerCount, 1, 495m);

        AssertRefused(
            () => store.Ingest(Event(" ", TelemetryStore.ChannelSealerCount, 1, 495m), "gw"),
            422,
            "Telemetry · event required");
        AssertRefused(
            () => store.Ingest(Event(new string('E', 81), TelemetryStore.ChannelSealerCount, 1, 495m), "gw"),
            422,
            "Telemetry · event too long");
        AssertRefused(
            () => store.Ingest(Event("EV-1", TelemetryStore.ChannelSealerCount, 1, 495m, machine: " "), "gw"),
            422,
            "Telemetry · machine required");
        AssertRefused(
            () => store.Ingest(Event("EV-1", "temperature", 1, 495m), "gw"),
            422,
            "Telemetry · channel invalid");
        AssertRefused(
            () => store.Ingest(Event("EV-1", TelemetryStore.ChannelSealerCount, 0, 495m), "gw"),
            422,
            "Telemetry · sequence invalid");
        AssertRefused(
            () => store.Ingest(new TelemetryEventRequest
            {
                EventId = "EV-1",
                Machine = "M-01",
                Channel = TelemetryStore.ChannelSealerCount,
                Sequence = 1,
                Reading = null,
                RunNo = "R-0411",
            }, "gw"),
            422,
            "Telemetry · reading required");
        AssertRefused(
            () => store.Ingest(Event("EV-1", TelemetryStore.ChannelSealerCount, 1, 0m), "gw"),
            422,
            "Telemetry · reading invalid");
        AssertRefused(
            () => store.Ingest(Event("EV-1", TelemetryStore.ChannelSealerCount, 1, 1.5m), "gw"),
            422,
            "Telemetry · reading invalid");
        AssertRefused(
            () => store.Ingest(Event("EV-1", TelemetryStore.ChannelSealerCount, 1, 495m, runNo: " "), "gw"),
            422,
            "Telemetry · run required");
        AssertRefused(
            () => store.Ingest(Event("EV-1", TelemetryStore.ChannelSealerCount, 1, 495m, runNo: "R-9999"), "gw"),
            422,
            "Telemetry · run not found");
        AssertRefused(
            () => store.Ingest(Event("EV-1", TelemetryStore.ChannelSealerCount, 1, 495m, machine: "M-02"), "gw"),
            422,
            "Telemetry · machine mismatch");
        var badOccurred = good;
        badOccurred.OccurredAt = "not-a-date";
        AssertRefused(
            () => store.Ingest(badOccurred, "gw"),
            422,
            "Telemetry · occurred invalid");
        AssertRefused(
            () => store.Ingest(null, "gw"),
            400,
            "Telemetry · unreadable");
        Assert.Equal(0, Count(db, "production_telemetry_events"));
    }

    [Fact]
    public void AppendOnly_Triggers_Refuse_Update_And_Delete_On_Events_And_Rejections()
    {
        using var db = NewTenant();
        var store = new TelemetryStore(db, () => FixedNow);
        store.Ingest(Event("EV-1", TelemetryStore.ChannelSealerCount, 1, 495m), "gw");
        store.Ingest(Event("EV-1", TelemetryStore.ChannelSealerCount, 1, 495m), "gw");

        Assert.ThrowsAny<Exception>(() => db.Exec(
            "UPDATE production_telemetry_events SET reading = 0 WHERE event_id = 'EV-1'"));
        Assert.ThrowsAny<Exception>(() => db.Exec(
            "DELETE FROM production_telemetry_events WHERE event_id = 'EV-1'"));
        Assert.ThrowsAny<Exception>(() => db.Exec(
            "UPDATE production_telemetry_rejections SET reason = 'x'"));
        Assert.ThrowsAny<Exception>(() => db.Exec(
            "DELETE FROM production_telemetry_rejections"));
        Assert.Equal(1, Count(db, "production_telemetry_events"));
        Assert.Equal(1, Count(db, "production_telemetry_rejections"));
    }
}
