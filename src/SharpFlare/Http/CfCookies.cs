using System.Globalization;
using System.Text;

namespace SharpFlare;

/// <summary>
/// SameSite attribute values for HTTP <c>Set-Cookie</c> headers.
/// </summary>
public enum CfSameSiteMode
{
    Unspecified = 0,
    Lax = 1,
    Strict = 2,
    None = 3,
}

/// <summary>
/// Configuration options when setting cookies via <see cref="CfResponse.WithCookie"/>.
/// </summary>
public sealed class CfCookieOptions
{
    public string? Path { get; set; } = "/";
    public string? Domain { get; set; }
    public DateTimeOffset? Expires { get; set; }
    public TimeSpan? MaxAge { get; set; }
    public bool HttpOnly { get; set; } = true;
    public bool Secure { get; set; } = true;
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
