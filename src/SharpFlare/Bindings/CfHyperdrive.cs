using System.Runtime.InteropServices.JavaScript;
using System.Text;
using System.Text.Json;
using SharpFlare.Internal;
using SharpFlare.Interop;

namespace SharpFlare.Bindings;

/// <summary>
/// Wraps a Cloudflare Hyperdrive binding exposing pooled PostgreSQL/MySQL connection properties.
/// <para>
/// Because <c>System.Net.Sockets</c> is unavailable in Cloudflare Workers, use
/// <see cref="ConnectSocketAsync"/> (backed by <c>cloudflare:sockets</c>) to open a TCP/TLS socket
/// directly to Hyperdrive's local tunnel (<see cref="Host"/>:<see cref="Port"/>), or expose a JS SQL
/// driver via <see cref="CfEnv.GetRawBinding"/> / custom host imports.
/// </para>
/// </summary>
public sealed class CfHyperdrive : IDisposable
{
    private bool _disposed;

    internal HostHandle NativeHandle { get; }

#if NETWASM
    public JSObject Handle => NativeHandle;
#else
    public JSObject Handle => throw new PlatformNotSupportedException("JSObject Handle is only available inside the Cloudflare Workers WebAssembly runtime.");
#endif

    public string ConnectionString { get; }
    public string Host { get; }
    public int Port { get; }
    public string User { get; }
    public string Password { get; }
    public string Database { get; }

    internal CfHyperdrive(HostHandle handle)
    {
        NativeHandle = handle ?? throw new ArgumentNullException(nameof(handle));
        var json = CfInterop.HyperdriveGetInfoJson(handle);
        var bytes = Encoding.UTF8.GetBytes(json);
        var reader = new Utf8JsonReader(bytes);
        string conn = string.Empty, host = string.Empty, user = string.Empty, pass = string.Empty, db = string.Empty;
        int port = 0;

        if (reader.Read() && reader.TokenType == JsonTokenType.StartObject)
        {
            while (reader.Read() && reader.TokenType != JsonTokenType.EndObject)
            {
                if (reader.TokenType != JsonTokenType.PropertyName) continue;
                if (reader.ValueTextEquals("connectionString"u8)) { reader.Read(); conn = SharpFlareJson.GetNullableString(ref reader) ?? string.Empty; }
                else if (reader.ValueTextEquals("host"u8)) { reader.Read(); host = SharpFlareJson.GetNullableString(ref reader) ?? string.Empty; }
                else if (reader.ValueTextEquals("port"u8)) { reader.Read(); port = SharpFlareJson.GetNullableInt32(ref reader) ?? 0; }
                else if (reader.ValueTextEquals("user"u8)) { reader.Read(); user = SharpFlareJson.GetNullableString(ref reader) ?? string.Empty; }
                else if (reader.ValueTextEquals("password"u8)) { reader.Read(); pass = SharpFlareJson.GetNullableString(ref reader) ?? string.Empty; }
                else if (reader.ValueTextEquals("database"u8)) { reader.Read(); db = SharpFlareJson.GetNullableString(ref reader) ?? string.Empty; }
                else { reader.Read(); reader.Skip(); }
            }
        }

        ConnectionString = conn;
        Host = host;
        Port = port;
        User = user;
        Password = pass;
        Database = db;
    }

    /// <summary>
    /// Opens a <see cref="CfSocket"/> connected to Hyperdrive's local accelerated endpoint (<see cref="Host"/>:<see cref="Port"/>).
    /// </summary>
    public Task<CfSocket> ConnectSocketAsync(CfSocketOptions? options = null)
        => CfSocket.ConnectAsync(Host, Port, options);

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        NativeHandle.Dispose();
    }
}
