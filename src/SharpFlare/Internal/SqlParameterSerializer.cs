using System.Buffers;
using System.Globalization;
using System.Text;
using System.Text.Json;

namespace SharpFlare.Internal;

internal static class SqlParameterSerializer
{
    internal const long MaxJsSafeInteger = 9_007_199_254_740_991L;
    internal const long MinJsSafeInteger = -9_007_199_254_740_991L;
    internal const ulong MaxJsSafeUnsignedInteger = 9_007_199_254_740_991UL;

    internal static string SerializeParameters(ReadOnlySpan<object?> values)
    {
        var buffer = new ArrayBufferWriter<byte>(128);
        using (var writer = new Utf8JsonWriter(buffer))
        {
            writer.WriteStartArray();
            foreach (var v in values)
            {
                WriteParameter(writer, v);
            }
            writer.WriteEndArray();
        }
        return Encoding.UTF8.GetString(buffer.WrittenSpan);
    }

    private static void WriteParameter(Utf8JsonWriter writer, object? v)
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
            case sbyte sb:
                writer.WriteNumberValue(sb);
                break;
            case byte by:
                writer.WriteNumberValue(by);
                break;
            case short sh:
                writer.WriteNumberValue(sh);
                break;
            case ushort us:
                writer.WriteNumberValue(us);
                break;
            case int i:
                writer.WriteNumberValue(i);
                break;
            case uint ui:
                writer.WriteNumberValue(ui);
                break;
            case long l:
                if (l is >= MinJsSafeInteger and <= MaxJsSafeInteger)
                {
                    writer.WriteNumberValue(l);
                }
                else
                {
                    writer.WriteStringValue(l.ToString(CultureInfo.InvariantCulture));
                }
                break;
            case ulong ul:
                if (ul <= MaxJsSafeUnsignedInteger)
                {
                    writer.WriteNumberValue(ul);
                }
                else
                {
                    writer.WriteStringValue(ul.ToString(CultureInfo.InvariantCulture));
                }
                break;
            case float f:
                if (float.IsNaN(f) || float.IsInfinity(f))
                {
                    throw new ArgumentOutOfRangeException(nameof(v), "SQL float parameters cannot be NaN or Infinity.");
                }
                writer.WriteNumberValue(f);
                break;
            case double d:
                if (double.IsNaN(d) || double.IsInfinity(d))
                {
                    throw new ArgumentOutOfRangeException(nameof(v), "SQL double parameters cannot be NaN or Infinity.");
                }
                writer.WriteNumberValue(d);
                break;
            case decimal m:
                writer.WriteStringValue(m.ToString(CultureInfo.InvariantCulture));
                break;
            case byte[] bytes:
                writer.WriteStartObject();
                writer.WriteString("__sharpflare_bytes", Convert.ToBase64String(bytes));
                writer.WriteEndObject();
                break;
            case ReadOnlyMemory<byte> mem:
                writer.WriteStartObject();
                writer.WriteString("__sharpflare_bytes", Convert.ToBase64String(mem.Span));
                writer.WriteEndObject();
                break;
            case Guid g:
                writer.WriteStringValue(g.ToString("D"));
                break;
            case DateTime dt:
                writer.WriteStringValue(dt.ToString("O", CultureInfo.InvariantCulture));
                break;
            case DateTimeOffset dto:
                writer.WriteStringValue(dto.ToString("O", CultureInfo.InvariantCulture));
                break;
            case Uri uri:
                writer.WriteStringValue(uri.OriginalString);
                break;
            default:
                throw new ArgumentException(
                    $"Unsupported SQL bind parameter type '{v.GetType().FullName}'. " +
                    "Supported types: null, string, bool, integral types, float, double, decimal, byte[], ReadOnlyMemory<byte>, Guid, DateTime, DateTimeOffset, and Uri.",
                    nameof(v));
        }
    }
}
