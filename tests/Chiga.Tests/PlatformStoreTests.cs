using Chiga.Core;
using Xunit;

namespace Chiga.Tests;

public class PlatformStoreTests
{
    [Fact]
    public void Approval_Needs_A_Second_Operator_And_Is_Single_Use()
    {
        using var db = new SqliteTenantDatabase();
        var now = new DateTimeOffset(2026, 12, 20, 9, 0, 0, TimeSpan.Zero);
        var store = new PlatformStore(db, () => now);

        var created = store.CreateApproval(new PlatformApprovalRequest
        {
            Action = PlatformStore.ActionSuspend,
            Subject = "adom-nsuo",
            Reason = "Invoice SB-0001 overdue",
        }, "billing@chiga.local");
        Assert.Equal("AP-0001", created.ApprovalNo);
        Assert.Equal(PlatformStore.ActionSuspend, created.Action);
        Assert.Equal("adom-nsuo", created.Subject);
        Assert.Equal("pending", created.State);
        Assert.Equal("billing@chiga.local", created.RequestedBy);
        Assert.Equal(now.ToString("O"), created.RequestedAt);
        Assert.Equal(now.AddMinutes(PlatformStore.ApprovalMinutes).ToString("O"), created.ExpiresAt);

        var self = Assert.Throws<ConfigurationRefusalException>(() =>
            store.DecideApproval("AP-0001", new PlatformApprovalDecisionRequest { Decision = "approve" }, "billing@chiga.local"));
        Assert.Equal(422, self.Status);
        Assert.Equal("Approval · self approval", self.State);

        var badDecision = Assert.Throws<ConfigurationRefusalException>(() =>
            store.DecideApproval("AP-0001", new PlatformApprovalDecisionRequest { Decision = "maybe" }, "owner@chiga.local"));
        Assert.Equal(422, badDecision.Status);
        Assert.Equal("Approval · decision invalid", badDecision.State);

        var pendingConsume = Assert.Throws<ConfigurationRefusalException>(() =>
            store.ConsumeApproval("AP-0001", PlatformStore.ActionSuspend, "adom-nsuo", "billing@chiga.local"));
        Assert.Equal(422, pendingConsume.Status);
        Assert.Equal("Approval · required", pendingConsume.State);

        var approved = store.DecideApproval("AP-0001", new PlatformApprovalDecisionRequest { Decision = "approve" }, "owner@chiga.local");
        Assert.Equal("approved", approved.State);
        Assert.Equal("owner@chiga.local", approved.DecidedBy);
        Assert.Equal(now.ToString("O"), approved.DecidedAt);

        var decidedAgain = Assert.Throws<ConfigurationRefusalException>(() =>
            store.DecideApproval("AP-0001", new PlatformApprovalDecisionRequest { Decision = "decline" }, "second@chiga.local"));
        Assert.Equal(409, decidedAgain.Status);
        Assert.Equal("Approval · already decided", decidedAgain.State);

        var wrongSubject = Assert.Throws<ConfigurationRefusalException>(() =>
            store.ConsumeApproval("AP-0001", PlatformStore.ActionSuspend, "tema", "billing@chiga.local"));
        Assert.Equal(422, wrongSubject.Status);
        Assert.Equal("Approval · required", wrongSubject.State);

        var wrongAction = Assert.Throws<ConfigurationRefusalException>(() =>
            store.ConsumeApproval("AP-0001", PlatformStore.ActionCancel, "adom-nsuo", "billing@chiga.local"));
        Assert.Equal(422, wrongAction.Status);
        Assert.Equal("Approval · required", wrongAction.State);

        var used = store.ConsumeApproval("AP-0001", PlatformStore.ActionSuspend, "adom-nsuo", "billing@chiga.local");
        Assert.Equal("used", used.State);
        Assert.Equal("billing@chiga.local", used.UsedBy);
        Assert.Equal(now.ToString("O"), used.UsedAt);

        var twice = Assert.Throws<ConfigurationRefusalException>(() =>
            store.ConsumeApproval("AP-0001", PlatformStore.ActionSuspend, "adom-nsuo", "billing@chiga.local"));
        Assert.Equal(409, twice.Status);
        Assert.Equal("Approval · already decided", twice.State);

        var missing = Assert.Throws<ConfigurationRefusalException>(() =>
            store.ConsumeApproval("AP-0042", PlatformStore.ActionSuspend, "adom-nsuo", "billing@chiga.local"));
        Assert.Equal(404, missing.Status);
        Assert.Equal("Approval · not found", missing.State);
    }

    [Fact]
    public void Approval_Expires_After_Thirty_Minutes_And_Declined_Is_Refused()
    {
        using var db = new SqliteTenantDatabase();
        var now = new DateTimeOffset(2026, 12, 20, 9, 0, 0, TimeSpan.Zero);
        var store = new PlatformStore(db, () => now);

        store.CreateApproval(new PlatformApprovalRequest
        {
            Action = PlatformStore.ActionCancel,
            Subject = "adom-nsuo",
            Reason = "Owner asked to close",
        }, "support@chiga.local");
        now = now.AddMinutes(PlatformStore.ApprovalMinutes).AddMinutes(1);
        var expired = Assert.Throws<ConfigurationRefusalException>(() =>
            store.DecideApproval("AP-0001", new PlatformApprovalDecisionRequest { Decision = "approve" }, "owner@chiga.local"));
        Assert.Equal(422, expired.Status);
        Assert.Equal("Approval · expired", expired.State);
        var listed = store.ListApprovals();
        Assert.Single(listed.Approvals);
        Assert.Equal("expired", listed.Approvals[0].State);

        var declined = store.CreateApproval(new PlatformApprovalRequest
        {
            Action = PlatformStore.ActionCancel,
            Subject = "adom-nsuo",
            Reason = "Owner asked to close",
        }, "support@chiga.local");
        Assert.Equal("AP-0002", declined.ApprovalNo);
        var decision = store.DecideApproval("AP-0002", new PlatformApprovalDecisionRequest { Decision = "decline" }, "owner@chiga.local");
        Assert.Equal("declined", decision.State);
        var refused = Assert.Throws<ConfigurationRefusalException>(() =>
            store.ConsumeApproval("AP-0002", PlatformStore.ActionCancel, "adom-nsuo", "support@chiga.local"));
        Assert.Equal(422, refused.Status);
        Assert.Equal("Approval · required", refused.State);
    }

    [Fact]
    public void Approval_Create_Validates_Action_Subject_And_Reason()
    {
        using var db = new SqliteTenantDatabase();
        var now = new DateTimeOffset(2026, 12, 20, 9, 0, 0, TimeSpan.Zero);
        var store = new PlatformStore(db, () => now);

        var badAction = Assert.Throws<ConfigurationRefusalException>(() =>
            store.CreateApproval(new PlatformApprovalRequest
            {
                Action = "tenant.delete",
                Subject = "adom-nsuo",
                Reason = "x",
            }, "owner@chiga.local"));
        Assert.Equal(422, badAction.Status);
        Assert.Equal("Approval · action invalid", badAction.State);

        var noSubject = Assert.Throws<ConfigurationRefusalException>(() =>
            store.CreateApproval(new PlatformApprovalRequest
            {
                Action = PlatformStore.ActionSuspend,
                Subject = " ",
                Reason = "x",
            }, "owner@chiga.local"));
        Assert.Equal(422, noSubject.Status);
        Assert.Equal("Approval · subject required", noSubject.State);

        var noReason = Assert.Throws<ConfigurationRefusalException>(() =>
            store.CreateApproval(new PlatformApprovalRequest
            {
                Action = PlatformStore.ActionSuspend,
                Subject = "adom-nsuo",
                Reason = "",
            }, "owner@chiga.local"));
        Assert.Equal(422, noReason.Status);
        Assert.Equal("Approval · reason required", noReason.State);

        store.CreateApproval(new PlatformApprovalRequest
        {
            Action = PlatformStore.ActionSuspend,
            Subject = "adom-nsuo",
            Reason = "first",
        }, "owner@chiga.local");
        store.CreateApproval(new PlatformApprovalRequest
        {
            Action = PlatformStore.ActionCancel,
            Subject = "tema",
            Reason = "second",
        }, "owner@chiga.local");
        Assert.Equal("AP-0001", PlatformStore.FormatApprovalNo(1));
        Assert.Equal(1, PlatformStore.ParseApprovalNo("AP-0001"));
        Assert.Equal(0, PlatformStore.ParseApprovalNo("AP-"));
        Assert.Equal(0, PlatformStore.ParseApprovalNo("nope"));
        Assert.Equal(2, store.ListApprovals().Count);
        Assert.Equal(2, store.ListApprovals("pending").Count);
        Assert.Empty(store.ListApprovals("approved").Approvals);
    }

    [Fact]
    public void Audit_And_Lifecycle_Events_Append_And_List()
    {
        using var db = new SqliteTenantDatabase();
        var now = new DateTimeOffset(2026, 12, 20, 9, 0, 0, TimeSpan.Zero);
        var store = new PlatformStore(db, () => now);

        var first = store.AppendAudit(new PlatformAuditRequest
        {
            Actor = "owner@chiga.local",
            Role = "owner",
            Action = "tenant.suspend",
            Subject = "adom-nsuo",
            Detail = "from active to suspended",
        });
        now = now.AddMinutes(5);
        var second = store.AppendAudit(new PlatformAuditRequest
        {
            Actor = "billing@chiga.local",
            Role = "billing",
            Action = "tenant.restrict",
            Subject = "tema",
        });
        Assert.True(second.Id > first.Id);
        Assert.Equal("owner", first.Role);
        Assert.Equal("adom-nsuo", first.Subject);

        var all = store.ListAudit();
        Assert.Equal(2, all.Count);
        Assert.Equal("tenant.restrict", all.Rows[0].Action);
        Assert.Equal("tenant.suspend", all.Rows[1].Action);
        var filtered = store.ListAudit(100, "adom-nsuo");
        Assert.Single(filtered.Rows);
        Assert.Equal("tenant.suspend", filtered.Rows[0].Action);

        var noAction = Assert.Throws<ConfigurationRefusalException>(() =>
            store.AppendAudit(new PlatformAuditRequest { Actor = "owner@chiga.local" }));
        Assert.Equal(400, noAction.Status);

        var eventRow = store.AppendLifecycleEvent(new PlatformLifecycleEventRequest
        {
            Tenant = "adom-nsuo",
            FromState = TenantLifecycle.Active,
            ToState = TenantLifecycle.Grace,
            ReasonCode = "invoice_overdue",
            InvoiceNo = "SB-0001",
            Note = "due date passed",
            Actor = "owner@chiga.local",
            ApprovalNo = "AP-0001",
        });
        Assert.Equal("adom-nsuo", eventRow.Tenant);
        Assert.Equal("active", eventRow.FromState);
        Assert.Equal("grace", eventRow.ToState);
        Assert.Equal("SB-0001", eventRow.InvoiceNo);
        Assert.Equal("AP-0001", eventRow.ApprovalNo);

        var events = store.ListLifecycleEvents("adom-nsuo");
        Assert.Single(events.Events);
        Assert.Empty(store.ListLifecycleEvents("tema").Events);
    }
}
