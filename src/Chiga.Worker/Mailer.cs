using System.Globalization;
using System.Text.Json;
using Chiga.Core;
using SharpFlare;
using SharpFlare.Bindings;

namespace Chiga.Worker;

/// <summary>
/// Outbound access mail (CHIGA-D-132, CHIGA-D-136). The platform operator can
/// save a Resend key and sender from the platform Mail screen (OPS KV
/// `ops:mail:settings`); a saved key takes priority over the deploy variables
/// RESEND_API_KEY / MAIL_FROM, then the dev sink (CHIGA_MAIL_SINK=true) writes
/// the message into the OPS KV namespace where only the dev-only mail-sink
/// route can read it. Production never enables the sink, so the sink route
/// answers 404 there. The saved key is write-only: it never leaves the Worker
/// in a response.
/// </summary>
internal static class Mailer
{
    public const string ResendKeyVar = "RESEND_API_KEY";
    public const string MailFromVar = "MAIL_FROM";
    public const string SinkVar = "CHIGA_MAIL_SINK";
    public const string SinkPrefix = "mail:sink:";
    public const string SettingsKey = "ops:mail:settings";
    public const string LastKey = "ops:mail:last";
    public const string DefaultFrom = "Chiga <onboarding@resend.dev>";
    private const string OpsBinding = "OPS";
    private const string ResendEndpoint = "https://api.resend.com/emails";

    private sealed record Runtime(string Mode, string Key, string From);

    public static async Task<MailSettingsResponse> ReadAsync(CfEnv env)
    {
        var stored = await LoadSettingsAsync(env);
        var storedKey = Clean(stored?.ApiKey);
        var envKey = Clean(env.TryGetVar(ResendKeyVar));
        var storedFrom = Clean(stored?.From);
        var envFrom = Clean(env.TryGetVar(MailFromVar));
        var sink = SinkEnabled(env);

        var key = storedKey.Length > 0 ? storedKey : envKey;
        var source = storedKey.Length > 0
            ? "platform"
            : envKey.Length > 0 ? "environment" : sink ? "sink" : "off";
        var mode = key.Length > 0 ? "resend" : sink ? "sink" : "off";
        var from = storedFrom.Length > 0
            ? storedFrom
            : envFrom.Length > 0 ? envFrom : DefaultFrom;
        var fromSource = storedFrom.Length > 0
            ? "platform"
            : envFrom.Length > 0 ? "environment" : "default";

        return new MailSettingsResponse(
            mode,
            mode != "off",
            source,
            from,
            fromSource,
            stored is not null,
            stored?.UpdatedAt ?? string.Empty,
            stored?.UpdatedBy ?? string.Empty,
            await ReadLastAsync(env));
    }

    public static async Task<string> ModeAsync(CfEnv env) => (await ResolveAsync(env)).Mode;

    public static async Task<bool> ReadyAsync(CfEnv env) => (await ResolveAsync(env)).Mode != "off";

    public static async Task<bool> SendAsync(CfEnv env, AccessMailMessage mail)
    {
        var runtime = await ResolveAsync(env);
        if (runtime.Mode == "resend")
        {
            return await SendResendAsync(env, runtime, mail);
        }
        if (runtime.Mode == "sink")
        {
            var written = await WriteSinkAsync(env, mail);
            if (written)
            {
                await RecordLastAsync(env, new MailSendRecord(NowStamp(), true, 0, string.Empty));
            }
            return written;
        }
        return false;
    }

    public static async Task<MailSettingsRecord?> LoadSettingsAsync(CfEnv env)
    {
        try
        {
            using var kv = env.GetKv(OpsBinding);
            var raw = await kv.GetTextAsync(SettingsKey, null);
            if (string.IsNullOrWhiteSpace(raw))
            {
                return null;
            }
            return JsonSerializer.Deserialize(raw, WorkerJsonContext.Default.MailSettingsRecord);
        }
        catch
        {
            return null;
        }
    }

    public static async Task SaveSettingsAsync(CfEnv env, MailSettingsRecord record)
    {
        using var kv = env.GetKv(OpsBinding);
        await kv.PutAsync(
            SettingsKey,
            JsonSerializer.Serialize(record, WorkerJsonContext.Default.MailSettingsRecord));
    }

    public static async Task ClearSettingsAsync(CfEnv env)
    {
        using var kv = env.GetKv(OpsBinding);
        await kv.DeleteAsync(SettingsKey);
    }

    private static async Task<Runtime> ResolveAsync(CfEnv env)
    {
        var stored = await LoadSettingsAsync(env);
        var storedKey = Clean(stored?.ApiKey);
        var envKey = Clean(env.TryGetVar(ResendKeyVar));
        var storedFrom = Clean(stored?.From);
        var envFrom = Clean(env.TryGetVar(MailFromVar));
        var key = storedKey.Length > 0 ? storedKey : envKey;
        var from = storedFrom.Length > 0
            ? storedFrom
            : envFrom.Length > 0 ? envFrom : DefaultFrom;
        var mode = key.Length > 0 ? "resend" : SinkEnabled(env) ? "sink" : "off";
        return new Runtime(mode, key, from);
    }

    private static bool SinkEnabled(CfEnv env)
        => string.Equals(env.TryGetVar(SinkVar), "true", StringComparison.OrdinalIgnoreCase);

    private static string Clean(string? value) => (value ?? string.Empty).Trim();

    public static async Task<List<AccessMailMessage>> ReadSinkAsync(CfEnv env)
    {
        var entries = new List<(string Key, AccessMailMessage Mail)>();
        try
        {
            using var kv = env.GetKv(OpsBinding);
            string? cursor = null;
            do
            {
                var page = await kv.ListAsync(SinkPrefix, 1000, cursor);
                foreach (var key in page.Keys)
                {
                    var raw = await kv.GetTextAsync(key.Name, null);
                    if (string.IsNullOrWhiteSpace(raw))
                    {
                        continue;
                    }
                    try
                    {
                        var mail = JsonSerializer.Deserialize(
                            raw,
                            AccessJsonContext.Default.AccessMailMessage);
                        if (mail is not null)
                        {
                            entries.Add((key.Name, mail));
                        }
                    }
                    catch (JsonException)
                    {
                        // A torn dev-sink entry is skipped; the next send reads
                        // the messages around it.
                    }
                }
                cursor = page.ListComplete ? null : page.Cursor;
            } while (cursor is not null);
        }
        catch
        {
            // An unreadable OPS KV leaves the sink empty.
        }
        return entries
            .OrderByDescending(entry => entry.Key, StringComparer.Ordinal)
            .Select(entry => entry.Mail)
            .ToList();
    }

    private static async Task<bool> SendResendAsync(CfEnv env, Runtime runtime, AccessMailMessage mail)
    {
        try
        {
            var payload = JsonSerializer.Serialize(
                new ResendMailRequest(
                    runtime.From,
                    new List<string> { mail.To },
                    mail.Subject,
                    mail.Text,
                    mail.Html),
                WorkerJsonContext.Default.ResendMailRequest);
            var headers = new CfHeaders();
            headers.Set("authorization", "Bearer " + runtime.Key);
            headers.Set("content-type", "application/json");
            using var response = await CfFetch.FetchAsync(
                ResendEndpoint,
                new CfFetchInit
                {
                    Method = "POST",
                    Headers = headers,
                    TextBody = payload,
                });
            if (response.Ok)
            {
                await RecordLastAsync(env, new MailSendRecord(NowStamp(), true, response.Status, string.Empty));
                return true;
            }
            var detail = await ReadProviderDetailAsync(response);
            await RecordLastAsync(env, new MailSendRecord(NowStamp(), false, response.Status, detail));
            return false;
        }
        catch
        {
            await RecordLastAsync(env,
                new MailSendRecord(NowStamp(), false, 0, "Provider unreachable"));
            return false;
        }
    }

    private static string NowStamp()
        => DateTimeOffset.UtcNow.ToString("O", CultureInfo.InvariantCulture);

    // The provider's reply is stored for the platform Mail screen so an
    // operator can see why a send was refused (CHIGA-D-150).
    private static async Task<string> ReadProviderDetailAsync(CfResponse response)
    {
        try
        {
            var raw = await response.TextAsync() ?? string.Empty;
            var message = raw;
            try
            {
                using var document = JsonDocument.Parse(raw);
                if (document.RootElement.ValueKind == JsonValueKind.Object
                    && document.RootElement.TryGetProperty("message", out var property)
                    && property.ValueKind == JsonValueKind.String)
                {
                    message = property.GetString() ?? string.Empty;
                }
            }
            catch (JsonException)
            {
                // A plain-text refusal is reported as received.
            }
            var cleaned = message.Replace('\r', ' ').Replace('\n', ' ').Trim();
            return cleaned.Length > 200 ? cleaned[..200] : cleaned;
        }
        catch
        {
            return string.Empty;
        }
    }

    private static async Task RecordLastAsync(CfEnv env, MailSendRecord record)
    {
        try
        {
            using var kv = env.GetKv(OpsBinding);
            await kv.PutAsync(
                LastKey,
                JsonSerializer.Serialize(record, WorkerJsonContext.Default.MailSendRecord));
        }
        catch
        {
            // The last-send note is a diagnostic; a failed write never fails mail.
        }
    }

    private static async Task<MailSendRecord?> ReadLastAsync(CfEnv env)
    {
        try
        {
            using var kv = env.GetKv(OpsBinding);
            var raw = await kv.GetTextAsync(LastKey, null);
            if (string.IsNullOrWhiteSpace(raw))
            {
                return null;
            }
            return JsonSerializer.Deserialize(raw, WorkerJsonContext.Default.MailSendRecord);
        }
        catch
        {
            return null;
        }
    }

    private static async Task<bool> WriteSinkAsync(CfEnv env, AccessMailMessage mail)
    {
        try
        {
            using var kv = env.GetKv(OpsBinding);
            var stamp = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds()
                .ToString("D13", CultureInfo.InvariantCulture);
            var suffix = Random.Shared.Next(0x100000, 0x7fffffff)
                .ToString("x", CultureInfo.InvariantCulture);
            await kv.PutAsync(
                SinkPrefix + stamp + ":" + suffix,
                JsonSerializer.Serialize(mail, AccessJsonContext.Default.AccessMailMessage),
                new CfKvPutOptions { ExpirationTtl = 3600 });
            return true;
        }
        catch
        {
            return false;
        }
    }
}
