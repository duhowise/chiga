using System.Globalization;
using System.Text.Json;
using Chiga.Core;
using SharpFlare;
using SharpFlare.Bindings;

namespace Chiga.Worker;

/// <summary>
/// The singleton PLATFORM Durable Object (BO-01, CHIGA-D-156): the platform
/// ledgers — two-operator approvals, the platform audit trail and the shop
/// lifecycle events. OPS KV keeps sessions, operators, mail settings and the
/// shop registry; the ledgers that must be append-only and consistent live
/// here (design §7.1, exception X-2).
/// </summary>
[DurableObject("PlatformDurableObject")]
public sealed class PlatformDurableObject : DurableObjectBase
{
    private PlatformStore? _store;

    private PlatformStore Store
        => _store ??= new PlatformStore(new SharpFlareTenantDatabase(State.Storage.Sql));

    public override async Task<CfResponse> FetchAsync(CfRequest request)
    {
        var path = request.Path;
        var method = request.Method.ToUpperInvariant();
        try
        {
            if (path.EndsWith("/internal/platform/approvals", StringComparison.Ordinal))
            {
                if (method == "GET")
                {
                    return CfResponse.Json(
                        Store.ListApprovals(QueryValue(request, "state")),
                        PlatformJsonContext.Default.PlatformApprovalListResponse);
                }
                if (method == "POST")
                {
                    var payload = await DeserializeAsync(
                        request, PlatformJsonContext.Default.PlatformApprovalRequest);
                    if (payload is null)
                    {
                        return Refuse(400, "Approval · unreadable");
                    }
                    return CfResponse.Json(
                        Store.CreateApproval(payload, request.Headers.Get("x-platform-operator")),
                        PlatformJsonContext.Default.PlatformApprovalResponse,
                        201);
                }
                return Refuse(405, "Method · not available");
            }

            if (path.IndexOf("/internal/platform/approvals/", StringComparison.Ordinal) >= 0)
            {
                var rest = path[(path.IndexOf("/internal/platform/approvals/", StringComparison.Ordinal)
                    + "/internal/platform/approvals/".Length)..].Trim('/');
                var slash = rest.IndexOf('/');
                if (slash <= 0)
                {
                    return Refuse(404, "Approval · not found");
                }
                var approvalNo = Uri.UnescapeDataString(rest[..slash]);
                var action = rest[(slash + 1)..];
                if (action == "decide" && method == "POST")
                {
                    var payload = await DeserializeAsync(
                        request, PlatformJsonContext.Default.PlatformApprovalDecisionRequest);
                    if (payload is null)
                    {
                        return Refuse(400, "Approval · unreadable");
                    }
                    return CfResponse.Json(
                        Store.DecideApproval(approvalNo, payload, request.Headers.Get("x-platform-operator")),
                        PlatformJsonContext.Default.PlatformApprovalResponse);
                }
                if (action == "consume" && method == "POST")
                {
                    var payload = await DeserializeAsync(
                        request, PlatformJsonContext.Default.PlatformApprovalConsumeRequest);
                    if (payload is null)
                    {
                        return Refuse(400, "Approval · unreadable");
                    }
                    return CfResponse.Json(
                        Store.ConsumeApproval(approvalNo, payload.Action, payload.Subject, payload.Actor),
                        PlatformJsonContext.Default.PlatformApprovalResponse);
                }
                return Refuse(405, "Method · not available");
            }

            if (path.EndsWith("/internal/platform/audit", StringComparison.Ordinal))
            {
                if (method == "GET")
                {
                    var subject = QueryValue(request, "subject");
                    var limit = 100;
                    if (int.TryParse(
                            QueryValue(request, "limit"),
                            NumberStyles.Integer,
                            CultureInfo.InvariantCulture,
                            out var requested))
                    {
                        limit = Math.Clamp(requested, 1, 200);
                    }
                    return CfResponse.Json(
                        Store.ListAudit(limit, subject),
                        PlatformJsonContext.Default.PlatformAuditListResponse);
                }
                if (method == "POST")
                {
                    var payload = await DeserializeAsync(
                        request, PlatformJsonContext.Default.PlatformAuditRequest);
                    if (payload is null)
                    {
                        return Refuse(400, "Audit · unreadable");
                    }
                    return CfResponse.Json(
                        Store.AppendAudit(payload),
                        PlatformJsonContext.Default.PlatformAuditRow);
                }
                return Refuse(405, "Method · not available");
            }

            if (path.EndsWith("/internal/platform/lifecycle-events", StringComparison.Ordinal))
            {
                if (method == "GET")
                {
                    return CfResponse.Json(
                        Store.ListLifecycleEvents(QueryValue(request, "tenant")),
                        PlatformJsonContext.Default.PlatformLifecycleEventListResponse);
                }
                if (method == "POST")
                {
                    var payload = await DeserializeAsync(
                        request, PlatformJsonContext.Default.PlatformLifecycleEventRequest);
                    if (payload is null)
                    {
                        return Refuse(400, "Shop state · unreadable");
                    }
                    return CfResponse.Json(
                        Store.AppendLifecycleEvent(payload),
                        PlatformJsonContext.Default.PlatformLifecycleEventRow);
                }
                return Refuse(405, "Method · not available");
            }

            return Refuse(404, "Platform · not found");
        }
        catch (ConfigurationRefusalException refused)
        {
            return Refuse(refused.Status, refused.State);
        }
    }

    private static async Task<T?> DeserializeAsync<T>(
        CfRequest request, System.Text.Json.Serialization.Metadata.JsonTypeInfo<T> typeInfo)
    {
        var body = await request.TextAsync() ?? string.Empty;
        if (string.IsNullOrWhiteSpace(body))
        {
            return default;
        }
        try
        {
            return JsonSerializer.Deserialize(body, typeInfo);
        }
        catch (JsonException)
        {
            return default;
        }
    }

    private static string? QueryValue(CfRequest request, string name)
    {
        var url = request.Url;
        var queryStart = url.IndexOf('?');
        if (queryStart < 0)
        {
            return null;
        }
        var query = url[(queryStart + 1)..];
        var hash = query.IndexOf('#');
        if (hash >= 0)
        {
            query = query[..hash];
        }
        foreach (var part in query.Split('&'))
        {
            if (part.Length == 0)
            {
                continue;
            }
            var equals = part.IndexOf('=');
            var key = equals < 0 ? part : part[..equals];
            var value = equals < 0 ? string.Empty : part[(equals + 1)..];
            if (string.Equals(
                    Uri.UnescapeDataString(key.Replace('+', ' ')),
                    name,
                    StringComparison.OrdinalIgnoreCase))
            {
                return Uri.UnescapeDataString(value.Replace('+', ' '));
            }
        }
        return null;
    }

    private static CfResponse Refuse(int status, string state)
        => CfResponse.Json(new ApiError(state), WorkerJsonContext.Default.ApiError, status);
}
