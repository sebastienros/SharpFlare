using System.Runtime.InteropServices.JavaScript;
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
        var dtos = JsonSerializer.Deserialize(json, SharpFlareJsonContext.Default.ListTailItemDto) ?? [];
        var list = new List<CfTailItem>(dtos.Count);
        foreach (var dto in dtos)
        {
            list.Add(new CfTailItem
            {
                ScriptName = dto.ScriptName,
                Outcome = dto.Outcome,
                EventTimestamp = dto.EventTimestamp.HasValue
                    ? DateTimeOffset.FromUnixTimeMilliseconds((long)dto.EventTimestamp.Value)
                    : null,
                LogsJson = dto.LogsJson ?? "[]",
                ExceptionsJson = dto.ExceptionsJson ?? "[]",
            });
        }
        return list;
    }
}
