using System.Runtime.InteropServices.JavaScript;
using System.Text;
using System.Text.Json;
using SharpFlare.Internal;
using SharpFlare.Interop;

namespace SharpFlare;

/// <summary>
/// Represents a structured console log entry captured by a Tail Worker.
/// </summary>
public sealed class CfTailLog
{
    public DateTimeOffset? Timestamp { get; init; }
    public string? Level { get; init; }
    public string Message { get; init; } = string.Empty;
}

/// <summary>
/// Represents an uncaught exception captured by a Tail Worker.
/// </summary>
public sealed class CfTailException
{
    public DateTimeOffset? Timestamp { get; init; }
    public string? Name { get; init; }
    public string? Message { get; init; }
    public string? Stack { get; init; }
}

/// <summary>
/// Summary of the HTTP request and response status attached to a fetch Tail Worker trace.
/// </summary>
public sealed class CfTailRequestInfo
{
    public string? Method { get; init; }
    public string? Url { get; init; }
    public int? Status { get; init; }
}

/// <summary>
/// Represents a trace item delivered to a Cloudflare Tail Worker's <c>tail</c> handler.
/// </summary>
public sealed class CfTailItem
{
    private IReadOnlyList<CfTailLog>? _logs;
    private IReadOnlyList<CfTailException>? _exceptions;

    public string? ScriptName { get; init; }
    public string? Outcome { get; init; }
    public DateTimeOffset? EventTimestamp { get; init; }
    public CfTailRequestInfo? Request { get; init; }
    public string LogsJson { get; init; } = "[]";
    public string ExceptionsJson { get; init; } = "[]";

    /// <summary>Parsed log entries from <see cref="LogsJson"/>.</summary>
    public IReadOnlyList<CfTailLog> Logs => _logs ??= ParseLogs(LogsJson);

    /// <summary>Parsed uncaught exceptions from <see cref="ExceptionsJson"/>.</summary>
    public IReadOnlyList<CfTailException> Exceptions => _exceptions ??= ParseExceptions(ExceptionsJson);

#if NETWASM
    public static IReadOnlyList<CfTailItem> FromJsArray(JSObject events)
        => FromNativeArray(events);
#else
    public static IReadOnlyList<CfTailItem> FromJsArray(JSObject events)
        => throw new PlatformNotSupportedException("JSObject events array is only available inside the Cloudflare Workers WebAssembly runtime.");
#endif

    internal static IReadOnlyList<CfTailItem> FromNativeArray(HostHandle events)
    {
        var json = CfInterop.TailSerializeEventsJson(events);
        return FromJson(json);
    }

    internal static IReadOnlyList<CfTailItem> FromJson(string json)
    {
        var bytes = Encoding.UTF8.GetBytes(json);
        var reader = new Utf8JsonReader(bytes);
        var list = new List<CfTailItem>();
        if (!reader.Read() || reader.TokenType != JsonTokenType.StartArray) return list;

        while (reader.Read() && reader.TokenType != JsonTokenType.EndArray)
        {
            if (reader.TokenType != JsonTokenType.StartObject) { reader.Skip(); continue; }
            string? scriptName = null, outcome = null, logsJson = null, exceptionsJson = null;
            double? ts = null;
            CfTailRequestInfo? requestInfo = null;
            while (reader.Read() && reader.TokenType != JsonTokenType.EndObject)
            {
                if (reader.TokenType != JsonTokenType.PropertyName) continue;
                if (reader.ValueTextEquals("scriptName"u8)) { reader.Read(); scriptName = SharpFlareJson.GetNullableString(ref reader); }
                else if (reader.ValueTextEquals("outcome"u8)) { reader.Read(); outcome = SharpFlareJson.GetNullableString(ref reader); }
                else if (reader.ValueTextEquals("eventTimestamp"u8)) { reader.Read(); ts = SharpFlareJson.GetNullableDouble(ref reader); }
                else if (reader.ValueTextEquals("request"u8)) { reader.Read(); requestInfo = ReadRequestInfo(ref reader); }
                else if (reader.ValueTextEquals("logsJson"u8)) { reader.Read(); logsJson = SharpFlareJson.GetNullableString(ref reader); }
                else if (reader.ValueTextEquals("exceptionsJson"u8)) { reader.Read(); exceptionsJson = SharpFlareJson.GetNullableString(ref reader); }
                else { reader.Read(); reader.Skip(); }
            }
            list.Add(new CfTailItem
            {
                ScriptName = scriptName,
                Outcome = outcome,
                EventTimestamp = ts.HasValue ? DateTimeOffset.FromUnixTimeMilliseconds((long)ts.Value) : null,
                Request = requestInfo,
                LogsJson = logsJson ?? "[]",
                ExceptionsJson = exceptionsJson ?? "[]",
            });
        }
        return list;
    }

    private static CfTailRequestInfo? ReadRequestInfo(ref Utf8JsonReader reader)
    {
        if (reader.TokenType != JsonTokenType.StartObject)
        {
            if (reader.TokenType != JsonTokenType.Null) reader.Skip();
            return null;
        }
        string? method = null, url = null;
        int? status = null;
        while (reader.Read() && reader.TokenType != JsonTokenType.EndObject)
        {
            if (reader.TokenType != JsonTokenType.PropertyName) continue;
            if (reader.ValueTextEquals("method"u8)) { reader.Read(); method = SharpFlareJson.GetNullableString(ref reader); }
            else if (reader.ValueTextEquals("url"u8)) { reader.Read(); url = SharpFlareJson.GetNullableString(ref reader); }
            else if (reader.ValueTextEquals("status"u8)) { reader.Read(); status = SharpFlareJson.GetNullableInt32(ref reader); }
            else { reader.Read(); reader.Skip(); }
        }
        return new CfTailRequestInfo { Method = method, Url = url, Status = status };
    }

    private static List<CfTailLog> ParseLogs(string json)
    {
        var list = new List<CfTailLog>();
        if (string.IsNullOrWhiteSpace(json)) return list;
        using var doc = JsonDocument.Parse(json);
        if (doc.RootElement.ValueKind != JsonValueKind.Array) return list;

        foreach (var el in doc.RootElement.EnumerateArray())
        {
            if (el.ValueKind != JsonValueKind.Object) continue;
            DateTimeOffset? ts = el.TryGetProperty("timestamp", out var t) && t.ValueKind == JsonValueKind.Number && t.TryGetDouble(out var ms)
                ? DateTimeOffset.FromUnixTimeMilliseconds((long)ms)
                : null;
            var level = el.TryGetProperty("level", out var lv) && lv.ValueKind == JsonValueKind.String ? lv.GetString() : null;
            var message = string.Empty;
            if (el.TryGetProperty("message", out var msg))
            {
                if (msg.ValueKind == JsonValueKind.String)
                {
                    message = msg.GetString() ?? string.Empty;
                }
                else if (msg.ValueKind == JsonValueKind.Array)
                {
                    var parts = new List<string>();
                    foreach (var part in msg.EnumerateArray())
                    {
                        parts.Add(part.ValueKind == JsonValueKind.String ? (part.GetString() ?? string.Empty) : part.GetRawText());
                    }
                    message = string.Join(" ", parts);
                }
                else if (msg.ValueKind != JsonValueKind.Null && msg.ValueKind != JsonValueKind.Undefined)
                {
                    message = msg.GetRawText();
                }
            }
            list.Add(new CfTailLog { Timestamp = ts, Level = level, Message = message });
        }
        return list;
    }

    private static List<CfTailException> ParseExceptions(string json)
    {
        var list = new List<CfTailException>();
        if (string.IsNullOrWhiteSpace(json)) return list;
        using var doc = JsonDocument.Parse(json);
        if (doc.RootElement.ValueKind != JsonValueKind.Array) return list;

        foreach (var el in doc.RootElement.EnumerateArray())
        {
            if (el.ValueKind != JsonValueKind.Object) continue;
            DateTimeOffset? ts = el.TryGetProperty("timestamp", out var t) && t.ValueKind == JsonValueKind.Number && t.TryGetDouble(out var ms)
                ? DateTimeOffset.FromUnixTimeMilliseconds((long)ms)
                : null;
            list.Add(new CfTailException
            {
                Timestamp = ts,
                Name = el.TryGetProperty("name", out var n) && n.ValueKind == JsonValueKind.String ? n.GetString() : null,
                Message = el.TryGetProperty("message", out var m) && m.ValueKind == JsonValueKind.String ? m.GetString() : null,
                Stack = el.TryGetProperty("stack", out var s) && s.ValueKind == JsonValueKind.String ? s.GetString() : null,
            });
        }
        return list;
    }
}
