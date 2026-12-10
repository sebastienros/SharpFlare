using System.Runtime.CompilerServices;
using System.Security.Cryptography;
using System.Text;

namespace SharpFlare;

/// <summary>
/// Built-in constant-time authentication middleware helpers for <see cref="CfRouter"/>.
/// </summary>
public static class CfAuthMiddleware
{
    public static CfMiddleware BearerToken(string expectedToken, string realm = "api")
    {
        ArgumentException.ThrowIfNullOrEmpty(expectedToken);
        return BearerToken(_ => expectedToken, realm);
    }

    public static CfMiddleware BearerToken(Func<CfRouteContext, string?> expectedTokenSelector, string realm = "api")
    {
        ArgumentNullException.ThrowIfNull(expectedTokenSelector);
        return async (ctx, next) =>
        {
            var expected = expectedTokenSelector(ctx);
            if (string.IsNullOrEmpty(expected))
            {
                return CfResponse.Error("Authentication secret is not configured.", 503);
            }

            var auth = ctx.Request.Headers.Get("Authorization");
            if (auth is null || !auth.StartsWith("Bearer ", StringComparison.OrdinalIgnoreCase))
            {
                return CfResponse.Unauthorized("Missing or invalid Bearer token.")
                    .WithHeader("WWW-Authenticate", $"Bearer realm=\"{realm}\"");
            }

            var provided = auth.Substring("Bearer ".Length).Trim();
            if (!FixedTimeEquals(provided, expected))
            {
                return CfResponse.Unauthorized("Invalid Bearer token.")
                    .WithHeader("WWW-Authenticate", $"Bearer realm=\"{realm}\", error=\"invalid_token\"");
            }

            return await next(ctx).ConfigureAwait(false);
        };
    }

    public static CfMiddleware ApiKey(string headerName, string expectedKey)
    {
        ArgumentException.ThrowIfNullOrEmpty(headerName);
        ArgumentException.ThrowIfNullOrEmpty(expectedKey);
        return ApiKey(headerName, _ => expectedKey);
    }

    public static CfMiddleware ApiKey(string headerName, Func<CfRouteContext, string?> expectedKeySelector)
    {
        ArgumentException.ThrowIfNullOrEmpty(headerName);
        ArgumentNullException.ThrowIfNull(expectedKeySelector);
        return async (ctx, next) =>
        {
            var expected = expectedKeySelector(ctx);
            if (string.IsNullOrEmpty(expected))
            {
                return CfResponse.Error("API key secret is not configured.", 503);
            }

            var provided = ctx.Request.Headers.Get(headerName);
            if (!FixedTimeEquals(provided, expected))
            {
                return CfResponse.Unauthorized($"Invalid or missing {headerName} header.");
            }

            return await next(ctx).ConfigureAwait(false);
        };
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    internal static bool FixedTimeEquals(string? actual, string? expected)
    {
        if (actual is null || expected is null)
        {
            return false;
        }

        var actualBytes = Encoding.UTF8.GetBytes(actual);
        var expectedBytes = Encoding.UTF8.GetBytes(expected);
        if (actualBytes.Length != expectedBytes.Length)
        {
            _ = CryptographicOperations.FixedTimeEquals(actualBytes, actualBytes);
            return false;
        }

        return CryptographicOperations.FixedTimeEquals(actualBytes, expectedBytes);
    }
}
