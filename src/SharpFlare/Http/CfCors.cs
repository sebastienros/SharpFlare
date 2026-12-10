using System.Globalization;

namespace SharpFlare;

/// <summary>
/// Configuration options for Cross-Origin Resource Sharing (CORS) middleware registered via <see cref="CfRouter.UseCors"/>.
/// </summary>
/// <remarks>
/// Handles both <c>OPTIONS</c> CORS preflight requests (responding with <c>204 No Content</c>) and standard responses,
/// automatically appending <c>Vary: Origin</c> when the allowed origin varies per request.
/// </remarks>
public sealed class CfCorsOptions
{
    /// <summary>
    /// Gets or sets the value for the <c>Access-Control-Allow-Origin</c> header when <see cref="AllowedOrigins"/> is not specified.
    /// Defaults to <c>"*"</c>.
    /// </summary>
    /// <remarks>
    /// When set to <c>"*"</c> alongside <see cref="AllowCredentials"/> set to <see langword="true"/>, the middleware echoes
    /// the incoming request's <c>Origin</c> header and adds <c>Vary: Origin</c>.
    /// </remarks>
    public string AllowOrigin { get; set; } = "*";

    /// <summary>
    /// Gets or sets an explicit case-insensitive allowlist of permitted origins.
    /// </summary>
    /// <remarks>
    /// When non-empty, this property takes precedence over <see cref="AllowOrigin"/>: matching request origins are echoed
    /// in <c>Access-Control-Allow-Origin</c> with <c>Vary: Origin</c>, while unmatched origins receive no CORS allow-origin header.
    /// </remarks>
    public string[]? AllowedOrigins { get; set; }

    /// <summary>
    /// Gets or sets the HTTP methods emitted in the <c>Access-Control-Allow-Methods</c> header for preflight responses.
    /// Defaults to <c>GET</c>, <c>HEAD</c>, <c>POST</c>, <c>PUT</c>, <c>PATCH</c>, <c>DELETE</c>, and <c>OPTIONS</c>.
    /// </summary>
    public string[] AllowMethods { get; set; } = ["GET", "HEAD", "POST", "PUT", "PATCH", "DELETE", "OPTIONS"];

    /// <summary>
    /// Gets or sets the request headers emitted in the <c>Access-Control-Allow-Headers</c> header for preflight responses.
    /// Defaults to <c>Content-Type</c>, <c>Authorization</c>, <c>X-Api-Key</c>, and <c>X-Requested-With</c>.
    /// </summary>
    /// <remarks>
    /// If set to an empty array, the middleware falls back to echoing the incoming <c>Access-Control-Request-Headers</c> value.
    /// </remarks>
    public string[] AllowHeaders { get; set; } = ["Content-Type", "Authorization", "X-Api-Key", "X-Requested-With"];

    /// <summary>
    /// Gets or sets optional response header names exposed to browser scripts via <c>Access-Control-Expose-Headers</c>.
    /// </summary>
    public string[]? ExposeHeaders { get; set; }

    /// <summary>
    /// Gets or sets a value indicating whether to emit <c>Access-Control-Allow-Credentials: true</c> so browsers may send
    /// cookies, authorization headers, or TLS client certificates on cross-origin requests. Defaults to <see langword="false"/>.
    /// </summary>
    public bool AllowCredentials { get; set; }

    /// <summary>
    /// Gets or sets the preflight cache duration in seconds emitted in <c>Access-Control-Max-Age</c>.
    /// Defaults to <c>86400</c> (24 hours). Values less than or equal to <c>0</c> omit the header.
    /// </summary>
    public int MaxAgeSeconds { get; set; } = 86400;
}

internal static class CfCorsMiddleware
{
    internal static CfMiddleware Create(CfCorsOptions? options)
    {
        var opts = options ?? new CfCorsOptions();
        var methodsValue = string.Join(", ", opts.AllowMethods);
        var defaultHeadersValue = string.Join(", ", opts.AllowHeaders);
        var exposeHeadersValue = opts.ExposeHeaders is { Length: > 0 } ? string.Join(", ", opts.ExposeHeaders) : null;
        var maxAgeValue = opts.MaxAgeSeconds > 0 ? opts.MaxAgeSeconds.ToString(CultureInfo.InvariantCulture) : null;

        return async (ctx, next) =>
        {
            var requestOrigin = ctx.Request.Headers.Get("Origin");
            var resolvedOrigin = ResolveOrigin(opts, requestOrigin);

            // Handle CORS preflight
            if (string.Equals(ctx.Request.Method, "OPTIONS", StringComparison.OrdinalIgnoreCase)
                && !string.IsNullOrEmpty(requestOrigin)
                && ctx.Request.Headers.Has("Access-Control-Request-Method"))
            {
                var preflight = CfResponse.Empty(204);
                ApplyOriginHeaders(preflight, resolvedOrigin, opts.AllowCredentials, varies: opts.AllowedOrigins is { Length: > 0 } || (opts.AllowCredentials && opts.AllowOrigin == "*"));
                if (!string.IsNullOrEmpty(methodsValue))
                {
                    preflight.Headers.Set("Access-Control-Allow-Methods", methodsValue);
                }

                var reqHeaders = ctx.Request.Headers.Get("Access-Control-Request-Headers");
                var allowHeaders = !string.IsNullOrEmpty(defaultHeadersValue) ? defaultHeadersValue : reqHeaders;
                if (!string.IsNullOrEmpty(allowHeaders))
                {
                    preflight.Headers.Set("Access-Control-Allow-Headers", allowHeaders);
                }
                if (maxAgeValue is not null)
                {
                    preflight.Headers.Set("Access-Control-Max-Age", maxAgeValue);
                }
                return preflight;
            }

            var response = await next(ctx).ConfigureAwait(false);
            ApplyOriginHeaders(response, resolvedOrigin, opts.AllowCredentials, varies: opts.AllowedOrigins is { Length: > 0 } || (opts.AllowCredentials && opts.AllowOrigin == "*"));
            if (exposeHeadersValue is not null && !response.Headers.Has("Access-Control-Expose-Headers"))
            {
                response.Headers.Set("Access-Control-Expose-Headers", exposeHeadersValue);
            }
            return response;
        };
    }

    private static string? ResolveOrigin(CfCorsOptions opts, string? requestOrigin)
    {
        if (opts.AllowedOrigins is { Length: > 0 })
        {
            if (string.IsNullOrEmpty(requestOrigin)) return null;
            foreach (var allowed in opts.AllowedOrigins)
            {
                if (string.Equals(allowed, requestOrigin, StringComparison.OrdinalIgnoreCase))
                {
                    return requestOrigin;
                }
            }
            return null;
        }

        if (opts.AllowCredentials && opts.AllowOrigin == "*" && !string.IsNullOrEmpty(requestOrigin))
        {
            return requestOrigin;
        }

        return opts.AllowOrigin;
    }

    private static void ApplyOriginHeaders(CfResponse response, string? resolvedOrigin, bool allowCredentials, bool varies)
    {
        if (string.IsNullOrEmpty(resolvedOrigin)) return;
        response.Headers.Set("Access-Control-Allow-Origin", resolvedOrigin);
        if (allowCredentials)
        {
            response.Headers.Set("Access-Control-Allow-Credentials", "true");
        }
        if (varies)
        {
            var existingVary = response.Headers.Get("Vary");
            if (string.IsNullOrEmpty(existingVary))
            {
                response.Headers.Set("Vary", "Origin");
            }
            else if (!existingVary.Contains("Origin", StringComparison.OrdinalIgnoreCase))
            {
                response.Headers.Set("Vary", $"{existingVary}, Origin");
            }
        }
    }
}
