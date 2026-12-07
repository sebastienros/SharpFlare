using System.Runtime.InteropServices.JavaScript;
using System.Text;
using System.Text.Json;
using SharpFlare.Internal;
using SharpFlare.Interop;

namespace SharpFlare.Bindings;

/// <summary>
/// Wraps a Cloudflare Hyperdrive binding exposing pooled database connection details.
/// </summary>
public sealed class CfHyperdrive
{
    public JSObject Handle { get; }
    public string ConnectionString { get; }
    public string Host { get; }
    public int Port { get; }
    public string User { get; }
    public string Password { get; }
    public string Database { get; }

    internal CfHyperdrive(JSObject handle)
    {
        Handle = handle ?? throw new ArgumentNullException(nameof(handle));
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
}
