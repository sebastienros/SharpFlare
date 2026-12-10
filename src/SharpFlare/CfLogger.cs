using System.Buffers;
using System.Text;
using System.Text.Json;

namespace SharpFlare;

/// <summary>
/// Log severity levels for <see cref="CfLogger"/>.
/// </summary>
public enum CfLogLevel
{
    Trace = 0,
    Debug = 1,
    Information = 2,
    Warning = 3,
    Error = 4,
    Critical = 5,
}

/// <summary>
/// Zero-dependency, AOT-safe structured JSON logger for Cloudflare Workers Logs.
/// Writes single-line JSON records to stdout (or stderr for <see cref="CfLogLevel.Error"/> and <see cref="CfLogLevel.Critical"/>).
/// </summary>
public sealed class CfLogger
{
    private readonly string _category;
    private readonly Action<CfLogLevel, string> _sink;

    public CfLogLevel MinimumLevel { get; }

    public CfLogger(string category = "Worker", CfLogLevel minimumLevel = CfLogLevel.Information)
        : this(category, minimumLevel, DefaultWriteLine)
    {
    }

    internal CfLogger(string category, CfLogLevel minimumLevel, Action<CfLogLevel, string> sink)
    {
        _category = string.IsNullOrEmpty(category) ? "Worker" : category;
        MinimumLevel = minimumLevel;
        _sink = sink ?? throw new ArgumentNullException(nameof(sink));
    }

    public bool IsEnabled(CfLogLevel level) => level >= MinimumLevel;

    public void Log(
        CfLogLevel level,
        string message,
        Exception? exception = null,
        params (string Key, object? Value)[] properties)
    {
        if (!IsEnabled(level)) return;

        var buffer = new ArrayBufferWriter<byte>(256);
        using (var writer = new Utf8JsonWriter(buffer))
        {
            writer.WriteStartObject();
            writer.WriteString("timestamp"u8, DateTimeOffset.UtcNow.ToString("O"));
            writer.WriteString("level"u8, FormatLevel(level));
            writer.WriteString("category"u8, _category);
            writer.WriteString("message"u8, message);

            if (properties.Length > 0)
            {
                writer.WriteStartObject("properties"u8);
                foreach (var (key, value) in properties)
                {
                    writer.WritePropertyName(key);
                    WriteValue(writer, value);
                }
                writer.WriteEndObject();
            }

            if (exception is not null)
            {
                writer.WriteStartObject("exception"u8);
                writer.WriteString("type"u8, exception.GetType().FullName ?? exception.GetType().Name);
                writer.WriteString("message"u8, exception.Message);
                if (exception.StackTrace is not null)
                {
                    writer.WriteString("stackTrace"u8, exception.StackTrace);
                }
                writer.WriteEndObject();
            }

            writer.WriteEndObject();
        }

        _sink(level, Encoding.UTF8.GetString(buffer.WrittenSpan));
    }

    public void Trace(string message, params (string Key, object? Value)[] properties)
        => Log(CfLogLevel.Trace, message, null, properties);

    public void Debug(string message, params (string Key, object? Value)[] properties)
        => Log(CfLogLevel.Debug, message, null, properties);

    public void Info(string message, params (string Key, object? Value)[] properties)
        => Log(CfLogLevel.Information, message, null, properties);

    public void Warn(string message, params (string Key, object? Value)[] properties)
        => Log(CfLogLevel.Warning, message, null, properties);

    public void Error(string message, Exception? exception = null, params (string Key, object? Value)[] properties)
        => Log(CfLogLevel.Error, message, exception, properties);

    public void Critical(string message, Exception? exception = null, params (string Key, object? Value)[] properties)
        => Log(CfLogLevel.Critical, message, exception, properties);

    private static string FormatLevel(CfLogLevel level) => level switch
    {
        CfLogLevel.Trace => "trace",
        CfLogLevel.Debug => "debug",
        CfLogLevel.Information => "info",
        CfLogLevel.Warning => "warn",
        CfLogLevel.Error => "error",
        CfLogLevel.Critical => "critical",
        _ => "info",
    };

    private static void WriteValue(Utf8JsonWriter writer, object? value)
    {
        switch (value)
        {
            case null: writer.WriteNullValue(); break;
            case string s: writer.WriteStringValue(s); break;
            case bool b: writer.WriteBooleanValue(b); break;
            case int i: writer.WriteNumberValue(i); break;
            case long l: writer.WriteNumberValue(l); break;
            case float f: writer.WriteNumberValue(f); break;
            case double d: writer.WriteNumberValue(d); break;
            case decimal m: writer.WriteNumberValue(m); break;
            case DateTimeOffset dto: writer.WriteStringValue(dto.ToString("O")); break;
            case DateTime dt: writer.WriteStringValue(dt.ToString("O")); break;
            case Guid g: writer.WriteStringValue(g.ToString("D")); break;
            default: writer.WriteStringValue(value.ToString()); break;
        }
    }

    private static void DefaultWriteLine(CfLogLevel level, string line)
    {
        if (level >= CfLogLevel.Error)
        {
            Console.Error.WriteLine(line);
        }
        else
        {
            Console.WriteLine(line);
        }
    }
}
