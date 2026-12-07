using System.Runtime.InteropServices.JavaScript;
using System.Text.Json;
using SharpFlare.Internal;
using SharpFlare.Interop;

namespace SharpFlare.Bindings;

/// <summary>
/// Wraps a Cloudflare Hyperdrive binding exposing pooled database connection details.
/// </summary>
public sealed class CfHyperdrive
{
    private readonly HyperdriveInfoDto _info;

    public JSObject Handle { get; }

    internal CfHyperdrive(JSObject handle)
    {
        Handle = handle ?? throw new ArgumentNullException(nameof(handle));
        var json = CfInterop.HyperdriveGetInfoJson(handle);
        _info = JsonSerializer.Deserialize(json, SharpFlareJsonContext.Default.HyperdriveInfoDto)
            ?? new HyperdriveInfoDto();
    }

    public string ConnectionString => _info.ConnectionString;
    public string Host => _info.Host;
    public int Port => _info.Port;
    public string User => _info.User;
    public string Password => _info.Password;
    public string Database => _info.Database;
}
