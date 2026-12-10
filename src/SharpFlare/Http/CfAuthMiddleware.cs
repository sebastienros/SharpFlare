using System.Runtime.CompilerServices;
using System.Security.Cryptography;
using System.Text;

namespace SharpFlare;

/// <summary>
/// Built-in constant-time authentication middleware helpers for <see cref="CfRouter"/>.
/// </summary>
/// <remarks>
/// All token and key comparisons use <see cref="CryptographicOperations.FixedTimeEquals(ReadOnlySpan{byte}, ReadOnlySpan{byte})"/> to mitigate timing side-channel attacks.
/// </remarks>
public static class CfAuthMiddleware
{
    /// <summary>
    /// Creates middleware that requires an HTTP <c>Authorization: Bearer &lt;token&gt;</c> header matching <paramref name="expectedToken"/>.
    /// </summary>
    /// <param name="expectedToken">The expected bearer token value.</param>
    /// <param name="realm">The authentication realm included in <c>WWW-Authenticate</c> challenge responses (defaults to <c>"api"</c>).</param>
    /// <returns>A <see cref="CfMiddleware"/> enforcing Bearer token authentication.</returns>
    /// <exception cref="ArgumentException">Thrown when <paramref name="expectedToken"/> is <see langword="null"/> or empty.</exception>
    public static CfMiddleware BearerToken(string expectedToken, string realm = "api")
    {
        ArgumentException.ThrowIfNullOrEmpty(expectedToken);
        return BearerToken(_ => expectedToken, realm);
    }

    /// <summary>
    /// Creates middleware that requires an HTTP <c>Authorization: Bearer &lt;token&gt;</c> header matching a token resolved
    /// dynamically per request (for example, from <see cref="CfRouteContext.Env"/> secrets).
    /// </summary>
    /// <param name="expectedTokenSelector">A delegate that returns the expected bearer token for the current <see cref="CfRouteContext"/>.</param>
    /// <param name="realm">The authentication realm included in <c>WWW-Authenticate</c> challenge responses (defaults to <c>"api"</c>).</param>
    /// <returns>A <see cref="CfMiddleware"/> enforcing Bearer token authentication.</returns>
    /// <remarks>
    /// Returns <c>503 Service Unavailable</c> if <paramref name="expectedTokenSelector"/> returns <see langword="null"/> or empty,
    /// and <c>401 Unauthorized</c> with a <c>WWW-Authenticate: Bearer</c> header if the client token is missing or invalid.
    /// </remarks>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="expectedTokenSelector"/> is <see langword="null"/>.</exception>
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

    /// <summary>
    /// Creates middleware that requires a custom API key request header matching <paramref name="expectedKey"/>.
    /// </summary>
    /// <param name="headerName">The HTTP request header name containing the API key (for example, <c>"X-Api-Key"</c>).</param>
    /// <param name="expectedKey">The expected API key value.</param>
    /// <returns>A <see cref="CfMiddleware"/> enforcing API key header authentication.</returns>
    /// <exception cref="ArgumentException">Thrown when <paramref name="headerName"/> or <paramref name="expectedKey"/> is <see langword="null"/> or empty.</exception>
    public static CfMiddleware ApiKey(string headerName, string expectedKey)
    {
        ArgumentException.ThrowIfNullOrEmpty(headerName);
        ArgumentException.ThrowIfNullOrEmpty(expectedKey);
        return ApiKey(headerName, _ => expectedKey);
    }

    /// <summary>
    /// Creates middleware that requires a custom API key request header matching a key resolved dynamically per request
    /// (for example, from <see cref="CfRouteContext.Env"/> secrets).
    /// </summary>
    /// <param name="headerName">The HTTP request header name containing the API key (for example, <c>"X-Api-Key"</c>).</param>
    /// <param name="expectedKeySelector">A delegate that returns the expected API key for the current <see cref="CfRouteContext"/>.</param>
    /// <returns>A <see cref="CfMiddleware"/> enforcing API key header authentication.</returns>
    /// <remarks>
    /// Returns <c>503 Service Unavailable</c> if <paramref name="expectedKeySelector"/> returns <see langword="null"/> or empty,
    /// and <c>401 Unauthorized</c> if the request header is missing or does not match.
    /// </remarks>
    /// <exception cref="ArgumentException">Thrown when <paramref name="headerName"/> is <see langword="null"/> or empty.</exception>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="expectedKeySelector"/> is <see langword="null"/>.</exception>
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
