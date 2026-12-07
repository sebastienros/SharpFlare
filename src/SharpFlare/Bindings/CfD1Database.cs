using System.Buffers;
using System.Runtime.InteropServices.JavaScript;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization.Metadata;
using SharpFlare.Internal;
using SharpFlare.Interop;

namespace SharpFlare.Bindings;

public sealed class CfD1Meta
{
    public double Duration { get; init; }
    public long SizeAfter { get; init; }
    public long RowsRead { get; init; }
    public long RowsWritten { get; init; }
    public long LastRowId { get; init; }
    public bool ChangedDb { get; init; }
    public long Changes { get; init; }

    internal static CfD1Meta FromJsonElement(JsonElement el) => el.ValueKind != JsonValueKind.Object ? new CfD1Meta() : new CfD1Meta
    {
        Duration = el.TryGetProperty("duration", out var d) && d.ValueKind == JsonValueKind.Number ? d.GetDouble() : 0,
        SizeAfter = el.TryGetProperty("size_after", out var sa) && sa.ValueKind == JsonValueKind.Number && sa.TryGetInt64(out var saV) ? saV : 0,
        RowsRead = el.TryGetProperty("rows_read", out var rr) && rr.ValueKind == JsonValueKind.Number && rr.TryGetInt64(out var rrV) ? rrV : 0,
        RowsWritten = el.TryGetProperty("rows_written", out var rw) && rw.ValueKind == JsonValueKind.Number && rw.TryGetInt64(out var rwV) ? rwV : 0,
        LastRowId = el.TryGetProperty("last_row_id", out var lr) && lr.ValueKind == JsonValueKind.Number && lr.TryGetInt64(out var lrV) ? lrV : 0,
        ChangedDb = el.TryGetProperty("changed_db", out var cd) && cd.ValueKind == JsonValueKind.True,
        Changes = el.TryGetProperty("changes", out var ch) && ch.ValueKind == JsonValueKind.Number && ch.TryGetInt64(out var chV) ? chV : 0,
    };
}

public sealed class CfD1Result
{
    public bool Success { get; init; }
    public string? Error { get; init; }
    public CfD1Meta Meta { get; init; } = new();
    public IReadOnlyList<JsonElement> Results { get; init; } = [];

    public List<T> DeserializeResults<T>(JsonTypeInfo<T> jsonTypeInfo)
    {
        var list = new List<T>(Results.Count);
        foreach (var el in Results)
        {
            var item = JsonSerializer.Deserialize(el.GetRawText(), jsonTypeInfo);
            if (item is not null) list.Add(item);
        }
        return list;
    }

    internal static CfD1Result FromJsonElement(JsonElement el)
    {
        var results = new List<JsonElement>();
        if (el.TryGetProperty("results", out var resEl) && resEl.ValueKind == JsonValueKind.Array)
        {
            foreach (var row in resEl.EnumerateArray())
            {
                results.Add(row.Clone());
            }
        }

        return new CfD1Result
        {
            Success = el.TryGetProperty("success", out var s) && s.ValueKind == JsonValueKind.True,
            Error = el.TryGetProperty("error", out var e) && e.ValueKind == JsonValueKind.String ? e.GetString() : null,
            Meta = el.TryGetProperty("meta", out var m) ? CfD1Meta.FromJsonElement(m) : new CfD1Meta(),
            Results = results,
        };
    }

    internal static CfD1Result FromJson(string json)
    {
        using var doc = JsonDocument.Parse(json);
        return FromJsonElement(doc.RootElement);
    }
}

public sealed class CfD1ExecResult
{
    public int Count { get; init; }
    public double Duration { get; init; }
}

/// <summary>
/// A prepared SQL statement bound to a Cloudflare D1 database.
/// </summary>
public sealed class CfD1PreparedStatement
{
    internal JSObject Handle { get; }

    internal CfD1PreparedStatement(JSObject handle)
    {
        Handle = handle ?? throw new ArgumentNullException(nameof(handle));
    }

    /// <summary>
    /// Binds positional parameters (<c>?</c>) to the prepared statement.
    /// Supports <c>null</c>, <c>string</c>, <c>bool</c>, <c>int</c>, <c>long</c>, <c>float</c>, <c>double</c>, <c>decimal</c>, and <c>byte[]</c>.
    /// </summary>
    public CfD1PreparedStatement Bind(params object?[] values)
    {
        var buffer = new ArrayBufferWriter<byte>();
        using (var writer = new Utf8JsonWriter(buffer))
        {
            writer.WriteStartArray();
            foreach (var v in values)
            {
                switch (v)
                {
                    case null:
                        writer.WriteNullValue();
                        break;
                    case string s:
                        writer.WriteStringValue(s);
                        break;
                    case bool b:
                        writer.WriteNumberValue(b ? 1 : 0);
                        break;
                    case int i:
                        writer.WriteNumberValue(i);
                        break;
                    case long l:
                        writer.WriteNumberValue(l);
                        break;
                    case float f:
                        writer.WriteNumberValue(f);
                        break;
                    case double d:
                        writer.WriteNumberValue(d);
                        break;
                    case decimal m:
                        writer.WriteNumberValue(m);
                        break;
                    case byte[] bytes:
                        writer.WriteStartObject();
                        writer.WriteString("__sharpflare_bytes", Convert.ToBase64String(bytes));
                        writer.WriteEndObject();
                        break;
                    default:
                        writer.WriteStringValue(v.ToString());
                        break;
                }
            }
            writer.WriteEndArray();
        }

        var paramsJson = Encoding.UTF8.GetString(buffer.WrittenSpan);
        return new CfD1PreparedStatement(CfInterop.D1BindJson(Handle, paramsJson));
    }

    public async Task<CfD1Result> AllAsync()
    {
        var json = await CfInterop.D1AllJsonAsync(Handle);
        return CfD1Result.FromJson(json);
    }

    public async Task<JsonElement?> FirstAsync(string? columnName = null)
    {
        var json = await CfInterop.D1FirstJsonAsync(Handle, columnName);
        if (json is null) return null;
        using var doc = JsonDocument.Parse(json);
        return doc.RootElement.Clone();
    }

    public async Task<T?> FirstAsync<T>(JsonTypeInfo<T> jsonTypeInfo, string? columnName = null)
    {
        var json = await CfInterop.D1FirstJsonAsync(Handle, columnName);
        return json is null ? default : JsonSerializer.Deserialize(json, jsonTypeInfo);
    }

    public async Task<CfD1Result> RunAsync()
    {
        var json = await CfInterop.D1RunJsonAsync(Handle);
        return CfD1Result.FromJson(json);
    }

    public Task<string> RawJsonAsync(bool includeColumnNames = false)
        => CfInterop.D1RawJsonAsync(Handle, includeColumnNames);
}

/// <summary>
/// Wraps a Cloudflare D1 serverless SQLite database binding (<c>D1Database</c>).
/// </summary>
public sealed class CfD1Database
{
    public JSObject Handle { get; }

    internal CfD1Database(JSObject handle)
    {
        Handle = handle ?? throw new ArgumentNullException(nameof(handle));
    }

    public CfD1PreparedStatement Prepare(string sql)
        => new(CfInterop.D1Prepare(Handle, sql));

    public async Task<CfD1ExecResult> ExecAsync(string sql)
    {
        var json = await CfInterop.D1ExecJsonAsync(Handle, sql);
        var bytes = Encoding.UTF8.GetBytes(json);
        var reader = new Utf8JsonReader(bytes);
        var count = 0;
        var duration = 0.0;
        if (reader.Read() && reader.TokenType == JsonTokenType.StartObject)
        {
            while (reader.Read() && reader.TokenType != JsonTokenType.EndObject)
            {
                if (reader.TokenType != JsonTokenType.PropertyName) continue;
                if (reader.ValueTextEquals("count"u8)) { reader.Read(); count = SharpFlareJson.GetNullableInt32(ref reader) ?? 0; }
                else if (reader.ValueTextEquals("duration"u8)) { reader.Read(); duration = SharpFlareJson.GetNullableDouble(ref reader) ?? 0; }
                else { reader.Read(); reader.Skip(); }
            }
        }
        return new CfD1ExecResult
        {
            Count = count,
            Duration = duration,
        };
    }

    public async Task<IReadOnlyList<CfD1Result>> BatchAsync(params CfD1PreparedStatement[] statements)
    {
        var handles = new JSObject[statements.Length];
        for (var i = 0; i < statements.Length; i++)
        {
            handles[i] = statements[i].Handle;
        }
        var json = await CfInterop.D1BatchJsonAsync(Handle, handles);
        using var doc = JsonDocument.Parse(json);
        var list = new List<CfD1Result>();
        if (doc.RootElement.ValueKind == JsonValueKind.Array)
        {
            foreach (var item in doc.RootElement.EnumerateArray())
            {
                list.Add(CfD1Result.FromJsonElement(item));
            }
        }
        return list;
    }
}
