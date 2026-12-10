using System.Globalization;
using System.Text;

namespace SharpFlare;

/// <summary>
/// Specifies the <c>SameSite</c> attribute values for HTTP <c>Set-Cookie</c> headers (RFC 6265bis).
/// </summary>
public enum CfSameSiteMode
{
    /// <summary>
    /// Omits the <c>SameSite</c> attribute from the <c>Set-Cookie</c> header, deferring to the browser's default policy.
    /// </summary>
    Unspecified = 0,

    /// <summary>
    /// Emits <c>SameSite=Lax</c>, sending the cookie with same-site requests and top-level cross-site navigations.
    /// </summary>
    Lax = 1,

    /// <summary>
    /// Emits <c>SameSite=Strict</c>, sending the cookie exclusively with same-site requests.
    /// </summary>
    Strict = 2,

    /// <summary>
    /// Emits <c>SameSite=None</c>, allowing the cookie on cross-site requests. Automatically implies the <c>Secure</c> attribute.
    /// </summary>
    None = 3,
}

/// <summary>
/// Configuration options when setting HTTP cookies via <see cref="CfResponse.WithCookie"/>.
/// </summary>
public sealed class CfCookieOptions
{
    /// <summary>
    /// Gets or sets the cookie <c>Path</c> attribute. Defaults to <c>"/"</c>.
    /// </summary>
    public string? Path { get; set; } = "/";

    /// <summary>
    /// Gets or sets the optional cookie <c>Domain</c> attribute specifying allowed hosts.
    /// </summary>
    public string? Domain { get; set; }

    /// <summary>
    /// Gets or sets the optional absolute expiration date/time (<c>Expires</c> attribute, formatted in RFC 1123 UTC).
    /// </summary>
    public DateTimeOffset? Expires { get; set; }

    /// <summary>
    /// Gets or sets the optional relative lifetime (<c>Max-Age</c> attribute, rounded to whole seconds).
    /// </summary>
    public TimeSpan? MaxAge { get; set; }

    /// <summary>
    /// Gets or sets a value indicating whether to emit the <c>HttpOnly</c> attribute, preventing client-side JavaScript access.
    /// Defaults to <see langword="true"/>.
    /// </summary>
    public bool HttpOnly { get; set; } = true;

    /// <summary>
    /// Gets or sets a value indicating whether to emit the <c>Secure</c> attribute, restricting transmission to HTTPS.
    /// Defaults to <see langword="true"/> (and is always emitted when <see cref="SameSite"/> is <see cref="CfSameSiteMode.None"/>).
    /// </summary>
    public bool Secure { get; set; } = true;

    /// <summary>
    /// Gets or sets the <c>SameSite</c> policy for the cookie. Defaults to <see cref="CfSameSiteMode.Lax"/>.
    /// </summary>
    public CfSameSiteMode SameSite { get; set; } = CfSameSiteMode.Lax;
}

internal static class CfCookieHelper
{
    internal static IReadOnlyDictionary<string, string> ParseRequestCookies(string? cookieHeader)
    {
        var dict = new Dictionary<string, string>(StringComparer.Ordinal);
        if (string.IsNullOrWhiteSpace(cookieHeader))
        {
            return dict;
        }

        var parts = cookieHeader.Split(';');
        foreach (var part in parts)
        {
            var eq = part.IndexOf('=');
            if (eq <= 0) continue;

            var key = part.AsSpan(0, eq).Trim().ToString();
            if (key.Length == 0) continue;

            var rawVal = part.AsSpan(eq + 1).Trim();
            if (rawVal.Length >= 2 && rawVal[0] == '"' && rawVal[^1] == '"')
            {
                rawVal = rawVal[1..^1];
            }

            var val = SafeUnescape(rawVal.ToString());
            if (!dict.ContainsKey(key))
            {
                dict[key] = val;
            }
        }

        return dict;
    }

    internal static string FormatSetCookie(string name, string value, CfCookieOptions? options)
    {
        if (string.IsNullOrWhiteSpace(name))
        {
            throw new ArgumentException("Cookie name cannot be empty.", nameof(name));
        }

        options ??= new CfCookieOptions();
        var sb = new StringBuilder();
        sb.Append(Uri.EscapeDataString(name)).Append('=').Append(Uri.EscapeDataString(value));

        if (!string.IsNullOrEmpty(options.Path))
        {
            sb.Append("; Path=").Append(options.Path);
        }
        if (!string.IsNullOrEmpty(options.Domain))
        {
            sb.Append("; Domain=").Append(options.Domain);
        }
        if (options.Expires.HasValue)
        {
            sb.Append("; Expires=").Append(options.Expires.Value.ToUniversalTime().ToString("R", CultureInfo.InvariantCulture));
        }
        if (options.MaxAge.HasValue)
        {
            var seconds = (long)Math.Round(options.MaxAge.Value.TotalSeconds);
            sb.Append("; Max-Age=").Append(seconds.ToString(CultureInfo.InvariantCulture));
        }
        if (options.HttpOnly)
        {
            sb.Append("; HttpOnly");
        }
        if (options.Secure || options.SameSite == CfSameSiteMode.None)
        {
            sb.Append("; Secure");
        }
        switch (options.SameSite)
        {
            case CfSameSiteMode.Lax:
                sb.Append("; SameSite=Lax");
                break;
            case CfSameSiteMode.Strict:
                sb.Append("; SameSite=Strict");
                break;
            case CfSameSiteMode.None:
                sb.Append("; SameSite=None");
                break;
        }

        return sb.ToString();
    }

    private static string SafeUnescape(string value)
    {
        if (!value.Contains('%')) return value;
        try
        {
            return Uri.UnescapeDataString(value);
        }
        catch
        {
            return value;
        }
    }
}
