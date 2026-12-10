using SharpFlare.Internal;
using SharpFlare.Interop;

namespace SharpFlare;

/// <summary>
/// Context passed to a matched <see cref="CfRouter"/> handler.
/// </summary>
public sealed class CfRouteContext
{
    public CfRequest Request { get; }
    public CfEnv Env { get; }
    public CfExecutionContext ExecutionContext { get; }
    public IReadOnlyDictionary<string, string> Params { get; }

    public CfRouteContext(CfRequest request, CfEnv env, CfExecutionContext ctx, IReadOnlyDictionary<string, string> routeParams)
    {
        Request = request;
        Env = env;
        ExecutionContext = ctx;
        Params = routeParams;
    }

    public string? GetParam(string name) => Params.TryGetValue(name, out var value) ? value : null;

    public string GetRequiredParam(string name)
        => Params.TryGetValue(name, out var value)
            ? value
            : throw new SharpFlareException($"Route parameter '{name}' was not found.");

    public string? GetQuery(string name) => Request.GetQuery(name);

    public IReadOnlyList<string> GetQueryValues(string name) => Request.GetQueryValues(name);

    public string? GetCookie(string name) => Request.GetCookie(name);

    public CfLogger CreateLogger(string category = "Worker", CfLogLevel minimumLevel = CfLogLevel.Information)
        => new(category, minimumLevel);
}

public delegate Task<CfResponse> CfRouteHandler(CfRouteContext context);
public delegate Task<CfResponse> CfMiddleware(CfRouteContext context, CfRouteHandler next);

/// <summary>
/// Lightweight, AOT-friendly HTTP router for Cloudflare Workers.
/// Supports static paths, <c>:param</c> / <c>{param}</c> route parameters, <c>*wildcard</c> catch-alls,
/// automatic <c>HEAD</c>-to-<c>GET</c> fallback, RFC 9110 <c>Allow</c> headers on <c>405</c>,
/// CORS/auth middleware pipelines, and custom not-found / error handlers.
/// </summary>
public sealed class CfRouter
{
    private sealed record RouteEntry(string? Method, string[] Segments, CfRouteHandler Handler);

    private readonly List<RouteEntry> _routes = [];
    private readonly List<CfMiddleware> _middlewares = [];
    private CfRouteHandler _notFoundHandler = ctx => Task.FromResult(CfResponse.NotFound($"Route not found: {ctx.Request.Method} {ctx.Request.Path}"));
    private Func<Exception, CfRouteContext, Task<CfResponse>>? _errorHandler;

    public CfRouter Use(CfMiddleware middleware)
    {
        _middlewares.Add(middleware);
        return this;
    }

    public CfRouter UseCors(CfCorsOptions? options = null)
        => Use(CfCorsMiddleware.Create(options));

    public CfRouter On(string? method, string pattern, CfRouteHandler handler)
    {
        _routes.Add(new RouteEntry(method?.ToUpperInvariant(), CfRouteMatcher.SplitSegments(pattern), handler));
        return this;
    }

    public CfRouter On(string? method, string pattern, Func<CfRouteContext, CfResponse> handler)
        => On(method, pattern, ctx => Task.FromResult(handler(ctx)));

    public CfRouter Get(string pattern, CfRouteHandler handler) => On("GET", pattern, handler);
    public CfRouter Get(string pattern, Func<CfRouteContext, CfResponse> handler) => On("GET", pattern, handler);

    public CfRouter Post(string pattern, CfRouteHandler handler) => On("POST", pattern, handler);
    public CfRouter Post(string pattern, Func<CfRouteContext, CfResponse> handler) => On("POST", pattern, handler);

    public CfRouter Put(string pattern, CfRouteHandler handler) => On("PUT", pattern, handler);
    public CfRouter Put(string pattern, Func<CfRouteContext, CfResponse> handler) => On("PUT", pattern, handler);

    public CfRouter Patch(string pattern, CfRouteHandler handler) => On("PATCH", pattern, handler);
    public CfRouter Patch(string pattern, Func<CfRouteContext, CfResponse> handler) => On("PATCH", pattern, handler);

    public CfRouter Delete(string pattern, CfRouteHandler handler) => On("DELETE", pattern, handler);
    public CfRouter Delete(string pattern, Func<CfRouteContext, CfResponse> handler) => On("DELETE", pattern, handler);

    public CfRouter Head(string pattern, CfRouteHandler handler) => On("HEAD", pattern, handler);
    public CfRouter Head(string pattern, Func<CfRouteContext, CfResponse> handler) => On("HEAD", pattern, handler);

    public CfRouter Options(string pattern, CfRouteHandler handler) => On("OPTIONS", pattern, handler);
    public CfRouter Options(string pattern, Func<CfRouteContext, CfResponse> handler) => On("OPTIONS", pattern, handler);

    public CfRouter Any(string pattern, CfRouteHandler handler) => On(null, pattern, handler);
    public CfRouter Any(string pattern, Func<CfRouteContext, CfResponse> handler) => On(null, pattern, handler);

    public CfRouter NotFound(CfRouteHandler handler)
    {
        _notFoundHandler = handler;
        return this;
    }

    public CfRouter OnError(Func<Exception, CfRouteContext, Task<CfResponse>> handler)
    {
        _errorHandler = handler;
        return this;
    }

    public async Task<CfResponse> RunAsync(CfRequest request, CfEnv env, CfExecutionContext ctx)
    {
        var method = request.Method.ToUpperInvariant();
        var pathSegments = CfRouteMatcher.SplitSegments(request.Path);

        CfRouteHandler? matchedHandler = null;
        Dictionary<string, string>? matchedParams = null;

        CfRouteHandler? headFallbackHandler = null;
        Dictionary<string, string>? headFallbackParams = null;
        SortedSet<string>? allowedMethods = null;

        foreach (var route in _routes)
        {
            if (!CfRouteMatcher.TryMatch(route.Segments, pathSegments, CfInterop.DecodeUriComponent, out var parameters))
            {
                continue;
            }

            if (route.Method is null || string.Equals(route.Method, method, StringComparison.Ordinal))
            {
                matchedHandler = route.Handler;
                matchedParams = parameters;
                break;
            }

            if (headFallbackHandler is null && method == "HEAD" && string.Equals(route.Method, "GET", StringComparison.Ordinal))
            {
                headFallbackHandler = route.Handler;
                headFallbackParams = parameters;
            }

            allowedMethods ??= new SortedSet<string>(StringComparer.Ordinal);
            allowedMethods.Add(route.Method);
            if (string.Equals(route.Method, "GET", StringComparison.Ordinal))
            {
                allowedMethods.Add("HEAD");
            }
        }

        var isHeadFallback = false;
        if (matchedHandler is null && headFallbackHandler is not null)
        {
            matchedHandler = headFallbackHandler;
            matchedParams = headFallbackParams;
            isHeadFallback = true;
        }

        var routeCtx = new CfRouteContext(
            request,
            env,
            ctx,
            matchedParams ?? (IReadOnlyDictionary<string, string>)EmptyParams);

        CfRouteHandler terminal;
        if (matchedHandler is not null)
        {
            if (isHeadFallback)
            {
                var getHandler = matchedHandler;
                terminal = async c =>
                {
                    using var getResponse = await getHandler(c).ConfigureAwait(false);
                    return CfResponse.Empty(getResponse.Status, getResponse.Headers);
                };
            }
            else
            {
                terminal = matchedHandler;
            }
        }
        else if (allowedMethods is { Count: > 0 })
        {
            var allowHeader = string.Join(", ", allowedMethods);
            terminal = c => Task.FromResult(
                CfResponse.MethodNotAllowed($"Method {c.Request.Method} not allowed for {c.Request.Path}")
                    .WithHeader("Allow", allowHeader));
        }
        else
        {
            terminal = _notFoundHandler;
        }

        var pipeline = terminal;
        for (var i = _middlewares.Count - 1; i >= 0; i--)
        {
            var mw = _middlewares[i];
            var next = pipeline;
            pipeline = c => mw(c, next);
        }

        try
        {
            return await pipeline(routeCtx);
        }
        catch (Exception ex) when (_errorHandler is not null)
        {
            return await _errorHandler(ex, routeCtx);
        }
    }

    private static readonly Dictionary<string, string> EmptyParams = new(StringComparer.Ordinal);
}
