using System.Runtime.InteropServices.JavaScript;
using System.Text;
using System.Text.Json;
using SharpFlare.Internal;
using SharpFlare.Interop;

namespace SharpFlare;

/// <summary>
/// Represents a trace item delivered to a Cloudflare Tail Worker's <c>tail</c> handler.
/// </summary>
public sealed class CfTailItem
{
    public string? ScriptName { get; init; }
    public string? Outcome { get; init; }
    public DateTimeOffset? EventTimestamp { get; init; }
    public string LogsJson { get; init; } = "[]";
    public string ExceptionsJson { get; init; } = "[]";

    public static IReadOnlyList<CfTailItem> FromJsArray(JSObject events)
    {
        var json = CfInterop.TailSerializeEventsJson(events);
        var bytes = Encoding.UTF8.GetBytes(json);
        var reader = new Utf8JsonReader(bytes);
        var list = new List<CfTailItem>();
        if (!reader.Read() || reader.TokenType != JsonTokenType.StartArray) return list;

        while (reader.Read() && reader.TokenType != JsonTokenType.EndArray)
        {
            if (reader.TokenType != JsonTokenType.StartObject) { reader.Skip(); continue; }
            string? scriptName = null, outcome = null, logsJson = null, exceptionsJson = null;
            double? ts = null;
            while (reader.Read() && reader.TokenType != JsonTokenType.EndObject)
            {
                if (reader.TokenType != JsonTokenType.PropertyName) continue;
                if (reader.ValueTextEquals("scriptName"u8)) { reader.Read(); scriptName = SharpFlareJson.GetNullableString(ref reader); }
                else if (reader.ValueTextEquals("outcome"u8)) { reader.Read(); outcome = SharpFlareJson.GetNullableString(ref reader); }
                else if (reader.ValueTextEquals("eventTimestamp"u8)) { reader.Read(); ts = SharpFlareJson.GetNullableDouble(ref reader); }
                else if (reader.ValueTextEquals("logsJson"u8)) { reader.Read(); logsJson = SharpFlareJson.GetNullableString(ref reader); }
                else if (reader.ValueTextEquals("exceptionsJson"u8)) { reader.Read(); exceptionsJson = SharpFlareJson.GetNullableString(ref reader); }
                else { reader.Read(); reader.Skip(); }
            }
            list.Add(new CfTailItem
            {
                ScriptName = scriptName,
                Outcome = outcome,
                EventTimestamp = ts.HasValue ? DateTimeOffset.FromUnixTimeMilliseconds((long)ts.Value) : null,
                LogsJson = logsJson ?? "[]",
                ExceptionsJson = exceptionsJson ?? "[]",
            });
        }
        return list;
    }
}
