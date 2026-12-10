using System.Runtime.InteropServices.JavaScript;
using System.Text;
using System.Text.Json;
using SharpFlare.Internal;
using SharpFlare.Interop;

namespace SharpFlare;

/// <summary>
/// Represents a <c>TailLog</c> entry recording a console log call captured from a producer Worker by a Tail Worker.
/// </summary>
public sealed class CfTailLog
{
    /// <summary>
    /// Gets the UTC timestamp when the console log entry was recorded (<c>log.timestamp</c>), or <see langword="null"/> if unavailable.
    /// </summary>
    public DateTimeOffset? Timestamp { get; init; }

    /// <summary>
    /// Gets the console function severity level that was called (<c>log.level</c>), such as
    /// <c>"debug"</c>, <c>"info"</c>, <c>"log"</c>, <c>"warn"</c>, or <c>"error"</c>.
    /// </summary>
    public string? Level { get; init; }

    /// <summary>
    /// Gets the formatted log message produced from the arguments passed to the console function (<c>log.message</c>).
    /// </summary>
    public string Message { get; init; } = string.Empty;
}

/// <summary>
/// Represents a <c>TailException</c> entry recording an unhandled exception that occurred during a producer Worker invocation.
/// </summary>
public sealed class CfTailException
{
    /// <summary>
    /// Gets the UTC timestamp when the unhandled exception was thrown (<c>exception.timestamp</c>), or <see langword="null"/> if unavailable.
    /// </summary>
    public DateTimeOffset? Timestamp { get; init; }

    /// <summary>
    /// Gets the error type name (<c>exception.name</c>, for example <c>"Error"</c> or <c>"TypeError"</c>).
    /// </summary>
    public string? Name { get; init; }

    /// <summary>
    /// Gets the error description (<c>exception.message</c>).
    /// </summary>
    public string? Message { get; init; }

    /// <summary>
    /// Gets the captured stack trace for the exception, if available.
    /// </summary>
    public string? Stack { get; init; }
}

/// <summary>
/// Summarizes the HTTP request and response metadata (<c>FetchEventInfo</c>) attached to a fetch Tail Worker trace item.
/// </summary>
public sealed class CfTailRequestInfo
{
    /// <summary>
    /// Gets the HTTP request method (for example, <c>"GET"</c> or <c>"POST"</c>).
    /// </summary>
    public string? Method { get; init; }

    /// <summary>
    /// Gets the HTTP request URL. Sensitive hex or base64-like tokens in the URL are redacted by default by Cloudflare.
    /// </summary>
    public string? Url { get; init; }

    /// <summary>
    /// Gets the HTTP response status code returned by the producer Worker, or <see langword="null"/> if no response was produced.
    /// </summary>
    public int? Status { get; init; }
}

/// <summary>
/// Represents a <c>TraceItem</c> (<c>TailItem</c>) delivered to a Cloudflare Tail Worker's
/// <see cref="WorkerEntrypoint.TailAsync"/> handler for a single producer Worker invocation.
/// </summary>
public sealed class CfTailItem
{
    private IReadOnlyList<CfTailLog>? _logs;
    private IReadOnlyList<CfTailException>? _exceptions;

    /// <summary>
    /// Gets the name of the producer Worker script (<c>event.scriptName</c>).
    /// </summary>
    public string? ScriptName { get; init; }

    /// <summary>
    /// Gets the exit outcome of the producer Worker invocation (<c>event.outcome</c>).
    /// </summary>
    /// <remarks>
    /// Standard Cloudflare Workers outcome values are:
    /// <c>"unknown"</c> (not set), <c>"ok"</c> (succeeded), <c>"exception"</c> (unhandled exception, missing response, or internal error),
    /// <c>"exceededCpu"</c> (exceeded CPU limits), <c>"exceededMemory"</c> (exceeded memory limits),
    /// <c>"scriptNotFound"</c> (failed to retrieve script), <c>"canceled"</c> (canceled before completion, e.g. client disconnect),
    /// and <c>"responseStreamDisconnected"</c> (response stream disconnected during deferred proxying).
    /// Note that <see cref="Outcome"/> reflects script execution status and is distinct from the HTTP response status code.
    /// </remarks>
    public string? Outcome { get; init; }

    /// <summary>
    /// Gets the UTC timestamp indicating when the triggering event occurred (<c>event.eventTimestamp</c>),
    /// or <see langword="null"/> if not reported.
    /// </summary>
    public DateTimeOffset? EventTimestamp { get; init; }

    /// <summary>
    /// Gets the summarized HTTP request and response information for <c>fetch</c> invocations,
    /// or <see langword="null"/> for non-fetch triggering events.
    /// </summary>
    public CfTailRequestInfo? Request { get; init; }

    /// <summary>
    /// Gets the raw JSON array string of captured console log entries (<c>event.logs</c>).
    /// </summary>
    public string LogsJson { get; init; } = "[]";

    /// <summary>
    /// Gets the raw JSON array string of captured unhandled exceptions (<c>event.exceptions</c>).
    /// </summary>
    public string ExceptionsJson { get; init; } = "[]";

    /// <summary>
    /// Gets the parsed list of console log entries lazily materialized from <see cref="LogsJson"/>.
    /// </summary>
    public IReadOnlyList<CfTailLog> Logs => _logs ??= ParseLogs(LogsJson);

    /// <summary>
    /// Gets the parsed list of unhandled exceptions lazily materialized from <see cref="ExceptionsJson"/>.
    /// A single Worker invocation can record multiple exceptions when concurrent asynchronous tasks fail.
    /// </summary>
    public IReadOnlyList<CfTailException> Exceptions => _exceptions ??= ParseExceptions(ExceptionsJson);

#if NETWASM
    /// <summary>
    /// Converts a JavaScript array of Cloudflare <c>TraceItem</c> objects into a read-only list of <see cref="CfTailItem"/> instances.
    /// </summary>
    /// <param name="events">The JavaScript array handle passed to the Tail Worker's <c>tail(events, env, ctx)</c> handler.</param>
    /// <returns>A read-only list of deserialized <see cref="CfTailItem"/> entries.</returns>
    public static IReadOnlyList<CfTailItem> FromJsArray(JSObject events)
        => FromNativeArray(events);
#else
    /// <summary>
    /// Converts a JavaScript array of Cloudflare <c>TraceItem</c> objects into a read-only list of <see cref="CfTailItem"/> instances.
    /// </summary>
    /// <param name="events">The JavaScript array handle passed to the Tail Worker's <c>tail(events, env, ctx)</c> handler.</param>
    /// <returns>A read-only list of deserialized <see cref="CfTailItem"/> entries.</returns>
    /// <exception cref="PlatformNotSupportedException">
    /// Always thrown outside the Cloudflare Workers NetWasm WebAssembly runtime.
    /// </exception>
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
