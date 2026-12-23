using System.Text.Json;
using Chiga.Core;
using Xunit;

namespace Chiga.Tests;

public class PrehashAuthTests
{
    private static readonly DateTimeOffset FixedNow = new(2026, 12, 18, 8, 0, 0, TimeSpan.Zero);
    private const string OwnerLogin = "owner@chiga.local";
    private const string OwnerPassword = "correct-horse-battery";
    private static readonly string Prehash = string.Concat(Enumerable.Repeat("9f", 32));
    private static readonly string OtherPrehash = string.Concat(Enumerable.Repeat("4a", 32));

    [Fact]
    public void Prehash_Hashing_Needs_Sixty_Four_Lowercase_Hex_And_A_Salted_Digest()
    {
        Assert.True(AccessCrypto.IsPrehashShaped(Prehash));
        Assert.False(AccessCrypto.IsPrehashShaped(Prehash[..63]));
        Assert.False(AccessCrypto.IsPrehashShaped(Prehash.ToUpperInvariant()));
        Assert.False(AccessCrypto.IsPrehashShaped("not-a-prehash"));
        Assert.False(AccessCrypto.IsPrehashShaped(null));

        var stored = AccessCrypto.HashPrehash(Prehash);
        Assert.StartsWith("prehash-sha256$", stored);
        Assert.DoesNotContain(Prehash, stored);
        Assert.True(AccessCrypto.IsPrehash(stored));
        Assert.False(AccessCrypto.IsPrehash("pbkdf2-sha256$1000$aa$bb"));
        Assert.True(AccessCrypto.VerifyPrehash(Prehash, stored));
        Assert.False(AccessCrypto.VerifyPrehash(OtherPrehash, stored));
        Assert.False(AccessCrypto.VerifyPrehash(Prehash, "not-a-valid-hash"));
        Assert.False(AccessCrypto.VerifyPassword(Prehash, stored));
        Assert.NotEqual(stored, AccessCrypto.HashPrehash(Prehash));
        Assert.Throws<ArgumentException>(() => AccessCrypto.HashPrehash("plain-password"));
    }

    [Fact]
    public void Bootstrap_With_A_Prehash_Stores_A_Prehash_Row_And_Signs_In_Without_The_Password()
    {
        using var db = new SqliteTenantDatabase();
        var store = new AccessStore(db, "ashaiman", () => FixedNow);

        var owner = store.BootstrapOwner("Auntie Akos", "Owner@Chiga.Local", null, Prehash);
        Assert.Equal(OwnerLogin, owner.Login);
        var storedOwner = db.Exec("SELECT password_hash FROM access_users").Rows.Single().GetString("password_hash");
        Assert.StartsWith("prehash-sha256$", storedOwner);
        Assert.True(AccessCrypto.VerifyPrehash(Prehash, storedOwner));

        Assert.Null(store.SignIn(OwnerLogin, null, "browser", OtherPrehash));
        Assert.Null(store.SignIn(OwnerLogin, OwnerPassword, "browser"));
        var session = store.SignIn(OwnerLogin, null, "browser", Prehash);
        Assert.NotNull(session);
        Assert.Equal("Auntie Akos", session!.User.Name);
        Assert.Equal(53, session.Permissions.Count);

        var reader = store.CreateUser("Yaw Mensah", "yaw@chiga.local", null, OtherPrehash);
        Assert.Equal("yaw@chiga.local", reader.Login);
        var readerSession = store.SignIn("yaw@chiga.local", null, "reader-device", OtherPrehash);
        Assert.NotNull(readerSession);
        Assert.Null(store.SignIn("yaw@chiga.local", null, "reader-device", Prehash));

        var malformed = Assert.Throws<AccessRefusalException>(
            () => store.CreateUser("Bad", "bad@chiga.local", "password", "plain-password"));
        Assert.Equal(400, malformed.Status);
        Assert.Equal("User · refused", malformed.State);

        var empty = Assert.Throws<AccessRefusalException>(
            () => store.CreateUser("Empty", "empty@chiga.local", null, null));
        Assert.Equal(400, empty.Status);
    }

    [Fact]
    public void Legacy_Pbkdf2_Row_Upgrades_To_Prehash_When_SignIn_Carries_Both()
    {
        using var db = new SqliteTenantDatabase();
        var store = new AccessStore(db, "ashaiman", () => FixedNow, passwordIterations: 1000);
        store.BootstrapOwner("Auntie Akos", OwnerLogin, OwnerPassword);
        var legacy = db.Exec("SELECT password_hash FROM access_users").Rows.Single().GetString("password_hash");
        Assert.StartsWith("pbkdf2-sha256$1000$", legacy);

        Assert.Null(store.SignIn(OwnerLogin, "wrong-password", "browser", Prehash));
        var unchanged = db.Exec("SELECT password_hash FROM access_users").Rows.Single().GetString("password_hash");
        Assert.Equal(legacy, unchanged);

        Assert.Null(store.SignIn(OwnerLogin, null, "browser", Prehash));
        var stillLegacy = db.Exec("SELECT password_hash FROM access_users").Rows.Single().GetString("password_hash");
        Assert.Equal(legacy, stillLegacy);

        var upgradedSession = store.SignIn(OwnerLogin, OwnerPassword, "browser", Prehash);
        Assert.NotNull(upgradedSession);
        var upgraded = db.Exec("SELECT password_hash FROM access_users").Rows.Single().GetString("password_hash");
        Assert.StartsWith("prehash-sha256$", upgraded);
        Assert.True(AccessCrypto.VerifyPrehash(Prehash, upgraded));

        Assert.Null(store.SignIn(OwnerLogin, OwnerPassword, "browser"));
        Assert.NotNull(store.SignIn(OwnerLogin, null, "browser", Prehash));
    }

    [Fact]
    public void Retired_Salt_Prehash_Row_Upgrades_When_SignIn_Carries_Both()
    {
        using var db = new SqliteTenantDatabase();
        var store = new AccessStore(db, "ashaiman", () => FixedNow);
        store.BootstrapOwner("Auntie Akos", OwnerLogin, null, Prehash);
        var retired = db.Exec("SELECT password_hash FROM access_users").Rows.Single().GetString("password_hash");

        // A shell built before the rename still sends only the retired prehash.
        Assert.NotNull(store.SignIn(OwnerLogin, null, "old-shell", Prehash));

        // The current prehash alone does not match a row derived with the retired salt.
        Assert.Null(store.SignIn(OwnerLogin, null, "browser", OtherPrehash));
        var unchanged = db.Exec("SELECT password_hash FROM access_users").Rows.Single().GetString("password_hash");
        Assert.Equal(retired, unchanged);

        // A wrong retired prehash beside the current one is refused and changes nothing.
        var wrongLegacy = string.Concat(Enumerable.Repeat("1b", 32));
        Assert.Null(store.SignIn(OwnerLogin, null, "browser", OtherPrehash, wrongLegacy));
        var stillRetired = db.Exec("SELECT password_hash FROM access_users").Rows.Single().GetString("password_hash");
        Assert.Equal(retired, stillRetired);

        // With the retired prehash beside the current one the row moves to the current salt.
        var migrated = store.SignIn(OwnerLogin, null, "browser", OtherPrehash, Prehash);
        Assert.NotNull(migrated);
        var after = db.Exec("SELECT password_hash FROM access_users").Rows.Single().GetString("password_hash");
        Assert.NotEqual(retired, after);
        Assert.StartsWith("prehash-sha256$", after);
        Assert.True(AccessCrypto.VerifyPrehash(OtherPrehash, after));

        Assert.Null(store.SignIn(OwnerLogin, null, "browser", Prehash));
        Assert.NotNull(store.SignIn(OwnerLogin, null, "browser", OtherPrehash));
    }

    [Fact]
    public void SignIn_Request_Accepts_Either_Credential_Shape()
    {
        var byPrehash = JsonSerializer.Deserialize(
            $"{{\"login\":\"{OwnerLogin}\",\"prehash\":\"{Prehash}\"}}",
            AccessJsonContext.Default.AccessSignInRequest);
        Assert.NotNull(byPrehash);
        Assert.Equal(OwnerLogin, byPrehash!.Login);
        Assert.Null(byPrehash.Password);
        Assert.Equal(Prehash, byPrehash.Prehash);
        Assert.Null(byPrehash.LegacyPrehash);

        var byMigration = JsonSerializer.Deserialize(
            $"{{\"login\":\"{OwnerLogin}\",\"prehash\":\"{Prehash}\",\"legacyPrehash\":\"{OtherPrehash}\"}}",
            AccessJsonContext.Default.AccessSignInRequest);
        Assert.NotNull(byMigration);
        Assert.Equal(Prehash, byMigration!.Prehash);
        Assert.Equal(OtherPrehash, byMigration.LegacyPrehash);

        var byPassword = JsonSerializer.Deserialize(
            $"{{\"login\":\"{OwnerLogin}\",\"password\":\"{OwnerPassword}\"}}",
            AccessJsonContext.Default.AccessSignInRequest);
        Assert.NotNull(byPassword);
        Assert.Equal(OwnerLogin, byPassword!.Login);
        Assert.Equal(OwnerPassword, byPassword.Password);
        Assert.Null(byPassword.Prehash);
        Assert.Null(byPassword.LegacyPrehash);
    }

    [Fact]
    public void Onboarding_Accepts_An_Owner_Prehash_And_Signs_In_By_Prehash()
    {
        using var db = new SqliteTenantDatabase();
        var setup = new SetupStore(db, "adom-nsuo", () => FixedNow);
        var request = new OnboardingRequest
        {
            ShopName = "Adom Nsuo Pure Water",
            ShopCode = "adom-nsuo",
            OwnerFirstName = "Ama",
            OwnerLastName = "Mensah",
            OwnerLogin = "owner@adomnsuo.gh",
            OwnerEmail = "owner@adomnsuo.gh",
            OwnerPrehash = Prehash,
            UnitsPerBag = 30,
            SachetVolumeMl = 500,
            ShelfLifeDays = 90,
            ProductSku = "SACHET-BAG",
            ProductName = "Sachet water · bag",
            BagPriceMinor = 1200,
            Currency = "GHS",
            CashAccountName = "Cash box",
        };

        var response = setup.Onboard(request);
        Assert.Equal("adom-nsuo", response.ShopCode);

        var stored = db.Exec("SELECT password_hash FROM access_users").Rows.Single().GetString("password_hash");
        Assert.StartsWith("prehash-sha256$", stored);
        var access = new AccessStore(db, "adom-nsuo", () => FixedNow);
        var session = access.SignIn("owner@adomnsuo.gh", null, "setup-test", Prehash);
        Assert.NotNull(session);
        Assert.Equal(new[] { "owner" }, session!.User.Roles);

        using var refusedDb = new SqliteTenantDatabase();
        var refusedSetup = new SetupStore(refusedDb, "tema", () => FixedNow);
        request.OwnerPrehash = "plain-password";
        var malformed = Assert.Throws<ConfigurationRefusalException>(() => refusedSetup.Onboard(request));
        Assert.Equal(422, malformed.Status);
        Assert.Equal("Setup · password required", malformed.State);

        request.OwnerPrehash = null;
        var missing = Assert.Throws<ConfigurationRefusalException>(() => refusedSetup.Onboard(request));
        Assert.Equal(422, missing.Status);
        Assert.Equal("Setup · password required", missing.State);
    }
}
