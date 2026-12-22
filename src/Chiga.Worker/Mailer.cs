using System.Globalization;
using System.Text.Json;
using Chiga.Core;
using SharpFlare;
using SharpFlare.Bindings;

namespace Chiga.Worker;

/// <summary>
/// Outbound access mail (CHIGA-D-132). With RESEND_API_KEY set, mail goes
/// through the Resend HTTPS API; without it the dev sink writes the message
/// into the OPS KV namespace, where only the dev-only mail-sink route can
/// read it. Production sets the key and never enables the sink, so the sink
/// route answers 404 there.
/// </summary>
internal static class Mailer
{
    public const string ResendKeyVar = "RESEND_API_KEY";
    public const string MailFromVar = "MAIL_FROM";
    public const string SinkVar = "CHIGA_MAIL_SINK";
    public const string SinkPrefix = "mail:sink:";
    public const string DefaultFrom = "NsuoSika <onboarding@resend.dev>";
    private const string OpsBinding = "OPS";
    private const string ResendEndpoint = "https://api.resend.com/emails";

    public static string Mode(CfEnv env)
    {
        var key = env.TryGetVar(ResendKeyVar);
        if (!string.IsNullOrWhiteSpace(key))
        {
            return "resend";
        }
        var sink = env.TryGetVar(SinkVar);
        return string.Equals(sink, "true", StringComparison.OrdinalIgnoreCase) ? "sink" : "off";
    }

    public static bool Ready(CfEnv env) => Mode(env) != "off";

    public static async Task<bool> SendAsync(CfEnv env, AccessMailMessage mail)
    {
        var mode = Mode(env);
        if (mode == "resend")
        {
            return await SendResendAsync(env, mail);
        }
        if (mode == "sink")
        {
            return await WriteSinkAsync(env, mail);
        }
        return false;
    }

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

    private static async Task<bool> SendResendAsync(CfEnv env, AccessMailMessage mail)
    {
        try
        {
            var key = env.TryGetVar(ResendKeyVar) ?? string.Empty;
            var from = env.TryGetVar(MailFromVar);
            var payload = JsonSerializer.Serialize(
                new ResendMailRequest(
                    string.IsNullOrWhiteSpace(from) ? DefaultFrom : from!.Trim(),
                    new List<string> { mail.To },
                    mail.Subject,
                    mail.Text),
                WorkerJsonContext.Default.ResendMailRequest);
            var headers = new CfHeaders();
            headers.Set("authorization", "Bearer " + key);
            headers.Set("content-type", "application/json");
            using var response = await CfFetch.FetchAsync(
                ResendEndpoint,
                new CfFetchInit
                {
                    Method = "POST",
                    Headers = headers,
                    TextBody = payload,
                });
            return response.Ok;
        }
        catch
        {
            return false;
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
