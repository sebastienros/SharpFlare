using System.Buffers;
using System.Text;
using System.Text.Json;

namespace SharpFlare;

/// <summary>
/// Log severity levels for <see cref="CfLogger"/>.
/// </summary>
public enum CfLogLevel
{
    /// <summary>
    /// Most detailed diagnostic messages, typically enabled only during deep troubleshooting.
    /// </summary>
    Trace = 0,

    /// <summary>
    /// Debugging information useful during development and investigation.
    /// </summary>
    Debug = 1,

    /// <summary>
    /// Informational messages tracking normal Worker execution flow.
    /// </summary>
    Information = 2,

    /// <summary>
    /// Warnings highlighting abnormal or unexpected events that do not stop execution.
    /// </summary>
    Warning = 3,

    /// <summary>
    /// Errors indicating a failed operation or request that was handled or logged.
    /// </summary>
    Error = 4,

    /// <summary>
    /// Critical failures requiring immediate attention.
    /// </summary>
    Critical = 5,
}

/// <summary>
/// Zero-dependency, AOT-safe structured JSON logger for Cloudflare Workers Logs.
/// </summary>
/// <remarks>
/// Emits single-line JSON log records containing <c>timestamp</c>, <c>level</c>, <c>category</c>,
/// <c>message</c>, optional <c>properties</c>, and optional <c>exception</c> fields to standard output
/// (or standard error for <see cref="CfLogLevel.Error"/> and <see cref="CfLogLevel.Critical"/>),
/// which Cloudflare Workers Logs and Tail Workers automatically index and ingest.
/// </remarks>
public sealed class CfLogger
{
    private readonly string _category;
    private readonly Action<CfLogLevel, string> _sink;

    /// <summary>
    /// Gets the minimum <see cref="CfLogLevel"/> threshold for messages emitted by this logger.
    /// </summary>
    public CfLogLevel MinimumLevel { get; }

    /// <summary>
    /// Initializes a new instance of the <see cref="CfLogger"/> class.
    /// </summary>
    /// <param name="category">The logical category name included in each JSON log entry. Defaults to <c>"Worker"</c>.</param>
    /// <param name="minimumLevel">The minimum severity level to emit; entries below this level are discarded. Defaults to <see cref="CfLogLevel.Information"/>.</param>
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

    /// <summary>
    /// Checks whether the specified <paramref name="level"/> is enabled according to <see cref="MinimumLevel"/>.
    /// </summary>
    /// <param name="level">The severity level to check.</param>
    /// <returns><see langword="true"/> if <paramref name="level"/> is greater than or equal to <see cref="MinimumLevel"/>; otherwise, <see langword="false"/>.</returns>
    public bool IsEnabled(CfLogLevel level) => level >= MinimumLevel;

    /// <summary>
    /// Writes a structured JSON log entry if <paramref name="level"/> is enabled.
    /// </summary>
    /// <param name="level">The severity level of the log entry.</param>
    /// <param name="message">The human-readable log message.</param>
    /// <param name="exception">An optional exception whose type, message, and stack trace are serialized under the <c>exception</c> field.</param>
    /// <param name="properties">Optional structured key-value pairs serialized under the <c>properties</c> field.</param>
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

    /// <summary>
    /// Writes a structured log entry at <see cref="CfLogLevel.Trace"/> severity.
    /// </summary>
    /// <param name="message">The log message.</param>
    /// <param name="properties">Optional structured key-value properties to include with the entry.</param>
    public void Trace(string message, params (string Key, object? Value)[] properties)
        => Log(CfLogLevel.Trace, message, null, properties);

    /// <summary>
    /// Writes a structured log entry at <see cref="CfLogLevel.Debug"/> severity.
    /// </summary>
    /// <param name="message">The log message.</param>
    /// <param name="properties">Optional structured key-value properties to include with the entry.</param>
    public void Debug(string message, params (string Key, object? Value)[] properties)
        => Log(CfLogLevel.Debug, message, null, properties);

    /// <summary>
    /// Writes a structured log entry at <see cref="CfLogLevel.Information"/> severity.
    /// </summary>
    /// <param name="message">The log message.</param>
    /// <param name="properties">Optional structured key-value properties to include with the entry.</param>
    public void Info(string message, params (string Key, object? Value)[] properties)
        => Log(CfLogLevel.Information, message, null, properties);

    /// <summary>
    /// Writes a structured log entry at <see cref="CfLogLevel.Warning"/> severity.
    /// </summary>
    /// <param name="message">The log message.</param>
    /// <param name="properties">Optional structured key-value properties to include with the entry.</param>
    public void Warn(string message, params (string Key, object? Value)[] properties)
        => Log(CfLogLevel.Warning, message, null, properties);

    /// <summary>
    /// Writes a structured log entry at <see cref="CfLogLevel.Error"/> severity.
    /// </summary>
    /// <param name="message">The log message.</param>
    /// <param name="exception">An optional exception associated with the error.</param>
    /// <param name="properties">Optional structured key-value properties to include with the entry.</param>
    public void Error(string message, Exception? exception = null, params (string Key, object? Value)[] properties)
        => Log(CfLogLevel.Error, message, exception, properties);

    /// <summary>
    /// Writes a structured log entry at <see cref="CfLogLevel.Critical"/> severity.
    /// </summary>
    /// <param name="message">The log message.</param>
    /// <param name="exception">An optional exception associated with the critical failure.</param>
    /// <param name="properties">Optional structured key-value properties to include with the entry.</param>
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
