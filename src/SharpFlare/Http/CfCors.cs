using System.Globalization;

namespace SharpFlare;

/// <summary>
/// Configuration for CORS middleware via <see cref="CfRouter.UseCors"/>.
/// </summary>
public sealed class CfCorsOptions
{
    public string AllowOrigin { get; set; } = "*";
    public string[]? AllowedOrigins { get; set; }
    public string[] AllowMethods { get; set; } = ["GET", "HEAD", "POST", "PUT", "PATCH", "DELETE", "OPTIONS"];
    public string[] AllowHeaders { get; set; } = ["Content-Type", "Authorization", "X-Api-Key", "X-Requested-With"];
    public string[]? ExposeHeaders { get; set; }
    public bool AllowCredentials { get; set; }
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
