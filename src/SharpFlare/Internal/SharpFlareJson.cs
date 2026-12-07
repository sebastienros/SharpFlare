using System.Buffers;
using System.Text;
using System.Text.Json;

namespace SharpFlare.Internal;

/// <summary>
/// Compact, zero-JsonSerializer JSON helpers for SharpFlare's internal host-bridge payloads.
/// Using <see cref="Utf8JsonReader"/> and <see cref="Utf8JsonWriter"/> directly avoids pulling
/// in <see cref="System.Text.Json.Serialization.JsonSerializerContext"/> metadata and monomorphized
/// converters for unused bindings.
/// </summary>
internal static class SharpFlareJson
{
    internal static string WriteObject(Action<Utf8JsonWriter> writeProperties)
    {
        var buffer = new ArrayBufferWriter<byte>(128);
        using (var writer = new Utf8JsonWriter(buffer))
        {
            writer.WriteStartObject();
            writeProperties(writer);
            writer.WriteEndObject();
        }
        return Encoding.UTF8.GetString(buffer.WrittenSpan);
    }

    internal static string WriteString(string value)
    {
        var buffer = new ArrayBufferWriter<byte>(value.Length + 16);
        using (var writer = new Utf8JsonWriter(buffer))
        {
            writer.WriteStringValue(value);
        }
        return Encoding.UTF8.GetString(buffer.WrittenSpan);
    }

    internal static string? ReadStringValue(string json)
    {
        var bytes = Encoding.UTF8.GetBytes(json);
        var reader = new Utf8JsonReader(bytes);
        if (reader.Read())
        {
            if (reader.TokenType == JsonTokenType.String) return reader.GetString();
            if (reader.TokenType == JsonTokenType.Null) return null;
        }
        return null;
    }

    internal static List<KeyValuePair<string, string>> ReadStringPairs(string json)
    {
        var list = new List<KeyValuePair<string, string>>();
        var bytes = Encoding.UTF8.GetBytes(json);
        var reader = new Utf8JsonReader(bytes);
        if (reader.Read() && reader.TokenType == JsonTokenType.StartArray)
        {
            while (reader.Read() && reader.TokenType != JsonTokenType.EndArray)
            {
                if (reader.TokenType == JsonTokenType.StartArray)
                {
                    string? k = null;
                    string? v = null;
                    var index = 0;
                    while (reader.Read() && reader.TokenType != JsonTokenType.EndArray)
                    {
                        if (reader.TokenType == JsonTokenType.String)
                        {
                            if (index == 0) k = reader.GetString();
                            else if (index == 1) v = reader.GetString();
                        }
                        else
                        {
                            reader.Skip();
                        }
                        index++;
                    }
                    if (k is not null && v is not null)
                    {
                        list.Add(new KeyValuePair<string, string>(k, v));
                    }
                }
            }
        }
        return list;
    }

    internal static Dictionary<string, string> ReadStringDictionary(ref Utf8JsonReader reader)
    {
        var dict = new Dictionary<string, string>(StringComparer.Ordinal);
        if (reader.TokenType != JsonTokenType.StartObject)
        {
            reader.Skip();
            return dict;
        }
        while (reader.Read() && reader.TokenType != JsonTokenType.EndObject)
        {
            if (reader.TokenType == JsonTokenType.PropertyName)
            {
                var key = reader.GetString()!;
                if (reader.Read())
                {
                    if (reader.TokenType == JsonTokenType.String)
                    {
                        dict[key] = reader.GetString() ?? string.Empty;
                    }
                    else
                    {
                        reader.Skip();
                    }
                }
            }
        }
        return dict;
    }

    internal static List<string> ReadStringList(ref Utf8JsonReader reader)
    {
        var list = new List<string>();
        if (reader.TokenType != JsonTokenType.StartArray)
        {
            reader.Skip();
            return list;
        }
        while (reader.Read() && reader.TokenType != JsonTokenType.EndArray)
        {
            if (reader.TokenType == JsonTokenType.String)
            {
                list.Add(reader.GetString() ?? string.Empty);
            }
            else
            {
                reader.Skip();
            }
        }
        return list;
    }

    internal static string? GetNullableString(ref Utf8JsonReader reader)
        => reader.TokenType == JsonTokenType.String ? reader.GetString() : null;

    internal static long? GetNullableInt64(ref Utf8JsonReader reader)
        => reader.TokenType == JsonTokenType.Number && reader.TryGetInt64(out var v) ? v : null;

    internal static int? GetNullableInt32(ref Utf8JsonReader reader)
        => reader.TokenType == JsonTokenType.Number && reader.TryGetInt32(out var v) ? v : null;

    internal static double? GetNullableDouble(ref Utf8JsonReader reader)
        => reader.TokenType == JsonTokenType.Number && reader.TryGetDouble(out var v) ? v : null;

    internal static bool GetBoolOrDefault(ref Utf8JsonReader reader)
        => reader.TokenType == JsonTokenType.True;
}
