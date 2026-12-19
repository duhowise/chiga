using System.Text;

namespace Chiga.Core;

public sealed record PermissionDefinition(string Name, string Label, string Group);

public sealed record DefaultRoleSeed(
    string Name,
    string Description,
    int SortOrder,
    string[] Grants);

/// <summary>
/// The tenant permission universe and the five default bundles a shop starts
/// with. Names are stable data; a role is a named collection of grants and no
/// endpoint branches on a role name. The default bundle sizes match the Roles
/// frame: owner 53, supervisor 12, qa 3, accountant 12, rider 3.
/// </summary>
public static class AccessCatalog
{
    public const string RolesRead = "IdentityLocal.Roles.Read";
    public const string RolesManage = "IdentityLocal.Roles.Manage";
    public const string RolesDelete = "IdentityLocal.Roles.Delete";
    public const string DefinitionsRead = "Authorization.Definitions.Read";
    public const string GrantsManage = "Authorization.Grants.Manage";
    public const string UsersRead = "Identity.Users.Read";
    public const string UsersManage = "Identity.Users.Manage";
    public const string IdentityRolesRead = "Identity.Roles.Read";
    public const string IdentityRolesManage = "Identity.Roles.Manage";

    private static readonly string[] AccessPermissions =
    {
        RolesRead,
        RolesManage,
        RolesDelete,
        DefinitionsRead,
        GrantsManage,
        UsersRead,
        UsersManage,
        IdentityRolesRead,
        IdentityRolesManage,
    };

    private static readonly string[] ConfigurationPermissions =
    {
        "Configuration.ProductLines.Read",
        "Configuration.ProductLines.Write",
        "Configuration.RateCards.Read",
        "Configuration.RateCards.Write",
        "Configuration.CreditTerms.Read",
        "Configuration.CreditTerms.Write",
        "Configuration.Products.Read",
        "Configuration.Products.Write",
        "Configuration.PriceLists.Read",
        "Configuration.PriceLists.Write",
        "Configuration.TaxRates.Read",
        "Configuration.TaxRates.Write",
        "Configuration.Retention.Read",
        "Configuration.Retention.Write",
        "Configuration.Settings.Read",
        "Configuration.Settings.Write",
    };

    private static readonly string[] ProductPermissions =
    {
        "Overview.Read",
        "Approvals.Read",
        "Approvals.Manage",
        "Receivables.Debtors.Read",
        "Receivables.Payments.Write",
        "Receivables.CreditNotes.Write",
        "Cash.CashBook.Read",
        "Cash.CashBook.Write",
        "Cash.Reconciliation.Accept",
        "Close.DayClose.Read",
        "Close.DayClose.Write",
        "Reporting.Reports.Read",
        "Reporting.Ledger.Read",
        "Reporting.TrialBalance.Read",
        "Reporting.Statements.Read",
        "Reporting.Payables.Read",
        "Reporting.RiderVariance.Read",
        "Reporting.TaxReturn.Read",
        "Reporting.TaxReturn.File",
        "Reporting.ReportSignatures.Prepare",
        "Reporting.ReportSignatures.Approve",
        "Payables.Bills.Write",
        "Production.Runs.Read",
        "Production.Runs.Write",
        "Production.Runs.Submit",
        "Production.Batches.Read",
        "Production.Releases.Manage",
        "Stock.GoodsReceived.Read",
        "Stock.GoodsReceived.Write",
        "Stock.Position.Read",
        "Stock.MaterialIssues.Read",
        "Stock.MaterialIssues.Write",
        "Stock.Counts.Write",
        "Stock.Transfers.Write",
        "Dispatch.LoadOut.Read",
        "Dispatch.LoadOut.Write",
        "Dispatch.Customers.Write",
        "Dispatch.Vehicles.Write",
        "Dispatch.Routes.Write",
        "Dispatch.Summary.Read",
        "Dispatch.Riders.Write",
        "Dispatch.CreditOverride.Read",
        "Dispatch.CreditOverride.Write",
        "Dispatch.CreditOverride.Decide",
        "Settlement.Trips.Read",
        "Settlement.Trips.Read.All",
        "Settlement.Trips.Write",
        "Settlement.Variance.Approve",
        "Rider.Today.Read",
        "Rider.Stops.Write",
    };

    /// <summary>Every permission a tenant may grant, in catalog order.</summary>
    public static readonly IReadOnlyList<string> All =
        AccessPermissions.Concat(ConfigurationPermissions).Concat(ProductPermissions).ToArray();

    private static readonly HashSet<string> Known =
        new(All, StringComparer.Ordinal);

    public static readonly IReadOnlyList<PermissionDefinition> Catalog =
        All.Select(Describe).ToArray();

    public static bool IsKnown(string? name)
        => !string.IsNullOrEmpty(name) && Known.Contains(name);

    public static PermissionDefinition Describe(string name)
    {
        var parts = name.Split('.');
        var group = parts[0] == "IdentityLocal" ? "Identity" : parts[0];
        if (parts.Length == 1)
        {
            return new PermissionDefinition(name, group, group);
        }

        if (parts.Length == 2)
        {
            var action = parts[1].ToLowerInvariant();
            return new PermissionDefinition(name, $"{group} · {action}", group);
        }

        var resource = Humanize(parts[1]);
        var actionWords = string.Join(" ", parts.Skip(2).Select(part => part.ToLowerInvariant()));
        return new PermissionDefinition(name, $"{group} · {resource} · {actionWords}", group);
    }

    /// <summary>The five default bundles every new shop receives.</summary>
    public static readonly IReadOnlyList<DefaultRoleSeed> DefaultRoles = new[]
    {
        new DefaultRoleSeed(
            "owner",
            "Full access; approves limits, overrides, write-offs and thresholds.",
            10,
            new[]
            {
                // Access (9)
                RolesRead, RolesManage, RolesDelete, DefinitionsRead, GrantsManage,
                UsersRead, UsersManage, IdentityRolesRead, IdentityRolesManage,
                // Configuration (16): the owner is the shop's setup authority
                "Configuration.ProductLines.Read",
                "Configuration.ProductLines.Write",
                "Configuration.RateCards.Read",
                "Configuration.RateCards.Write",
                "Configuration.CreditTerms.Read",
                "Configuration.CreditTerms.Write",
                "Configuration.Products.Read",
                "Configuration.Products.Write",
                "Configuration.PriceLists.Read",
                "Configuration.PriceLists.Write",
                "Configuration.TaxRates.Read",
                "Configuration.TaxRates.Write",
                "Configuration.Retention.Read",
                "Configuration.Retention.Write",
                "Configuration.Settings.Read",
                "Configuration.Settings.Write",
                // Core money, books and signatures (12)
                "Overview.Read",
                "Approvals.Read",
                "Approvals.Manage",
                "Receivables.Debtors.Read",
                "Cash.CashBook.Read",
                "Cash.Reconciliation.Accept",
                "Close.DayClose.Read",
                "Close.DayClose.Write",
                "Reporting.Reports.Read",
                "Reporting.Statements.Read",
                "Reporting.RiderVariance.Read",
                "Reporting.ReportSignatures.Approve",
                // Production reads (2): supervisors record runs
                "Production.Runs.Read",
                "Production.Batches.Read",
                // Stock reads (3): supervisors receive and issue
                "Stock.GoodsReceived.Read",
                "Stock.Position.Read",
                "Stock.MaterialIssues.Read",
                // Dispatch master data and decisions (8)
                "Dispatch.LoadOut.Read",
                "Dispatch.Customers.Write",
                "Dispatch.Vehicles.Write",
                "Dispatch.Routes.Write",
                "Dispatch.Summary.Read",
                "Dispatch.Riders.Write",
                "Dispatch.CreditOverride.Read",
                "Dispatch.CreditOverride.Decide",
                // Settlement decisions (3)
                "Settlement.Trips.Read",
                "Settlement.Trips.Read.All",
                "Settlement.Variance.Approve",
            }),
        new DefaultRoleSeed(
            "supervisor",
            "Production, stock and load-out; no price or credit-limit edits.",
            20,
            new[]
            {
                "Production.Runs.Read",
                "Production.Runs.Write",
                "Production.Runs.Submit",
                "Production.Batches.Read",
                "Stock.GoodsReceived.Read",
                "Stock.GoodsReceived.Write",
                "Stock.Position.Read",
                "Stock.MaterialIssues.Read",
                "Stock.MaterialIssues.Write",
                "Dispatch.LoadOut.Read",
                "Dispatch.LoadOut.Write",
                "Dispatch.Summary.Read",
            }),
        new DefaultRoleSeed(
            "qa",
            "Batch release and reject; no production posting.",
            30,
            new[]
            {
                "Production.Releases.Manage",
                "Production.Batches.Read",
                "Production.Runs.Read",
            }),
        new DefaultRoleSeed(
            "accountant",
            "Ledger, payments and statements; no production or QA actions.",
            40,
            new[]
            {
                "Cash.CashBook.Read",
                "Cash.CashBook.Write",
                "Receivables.Debtors.Read",
                "Receivables.Payments.Write",
                "Receivables.CreditNotes.Write",
                "Close.DayClose.Read",
                "Reporting.Reports.Read",
                "Reporting.Ledger.Read",
                "Reporting.TrialBalance.Read",
                "Reporting.Statements.Read",
                "Reporting.TaxReturn.Read",
                "Reporting.TaxReturn.File",
            }),
        new DefaultRoleSeed(
            "rider",
            "Own route, trip and settlement; offline capture.",
            50,
            new[]
            {
                "Rider.Today.Read",
                "Rider.Stops.Write",
                "Settlement.Trips.Read",
            }),
    };

    private static string Humanize(string segment)
    {
        var builder = new StringBuilder(segment.Length + 4);
        for (var i = 0; i < segment.Length; i++)
        {
            var c = segment[i];
            if (i > 0 && char.IsUpper(c)
                && (char.IsLower(segment[i - 1])
                    || (i + 1 < segment.Length && char.IsLower(segment[i + 1]))))
            {
                builder.Append(' ');
            }
            builder.Append(c);
        }
        return builder.ToString();
    }
}
