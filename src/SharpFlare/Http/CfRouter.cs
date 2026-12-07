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
}

public delegate Task<CfResponse> CfRouteHandler(CfRouteContext context);
public delegate Task<CfResponse> CfMiddleware(CfRouteContext context, CfRouteHandler next);

/// <summary>
/// Lightweight, AOT-friendly HTTP router for Cloudflare Workers.
/// Supports static paths, <c>:param</c> / <c>{param}</c> route parameters, <c>*wildcard</c> catch-alls,
/// middleware pipelines, and custom not-found / error handlers.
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

    public CfRouter On(string? method, string pattern, CfRouteHandler handler)
    {
        _routes.Add(new RouteEntry(method?.ToUpperInvariant(), SplitSegments(pattern), handler));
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
    public CfRouter Options(string pattern, CfRouteHandler handler) => On("OPTIONS", pattern, handler);
    public CfRouter Any(string pattern, CfRouteHandler handler) => On(null, pattern, handler);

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
        var pathSegments = SplitSegments(request.Path);

        CfRouteHandler? matchedHandler = null;
        Dictionary<string, string>? matchedParams = null;
        var pathMatchedOtherMethod = false;

        foreach (var route in _routes)
        {
            if (TryMatch(route.Segments, pathSegments, out var parameters))
            {
                if (route.Method is null || string.Equals(route.Method, method, StringComparison.Ordinal))
                {
                    matchedHandler = route.Handler;
                    matchedParams = parameters;
                    break;
                }
                pathMatchedOtherMethod = true;
            }
        }

        var routeCtx = new CfRouteContext(
            request,
            env,
            ctx,
            matchedParams ?? (IReadOnlyDictionary<string, string>)EmptyParams);

        CfRouteHandler terminal = matchedHandler ?? (pathMatchedOtherMethod
            ? c => Task.FromResult(CfResponse.MethodNotAllowed($"Method {c.Request.Method} not allowed for {c.Request.Path}"))
            : _notFoundHandler);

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

    private static string[] SplitSegments(string path)
    {
        var trimmed = path.Trim('/');
        if (trimmed.Length == 0) return [];
        return trimmed.Split('/', StringSplitOptions.RemoveEmptyEntries);
    }

    private static bool TryMatch(string[] patternSegments, string[] pathSegments, out Dictionary<string, string> parameters)
    {
        parameters = new Dictionary<string, string>(StringComparer.Ordinal);

        for (var i = 0; i < patternSegments.Length; i++)
        {
            var seg = patternSegments[i];
            if (seg.StartsWith('*'))
            {
                var paramName = seg.Length > 1 ? seg[1..] : "wildcard";
                var remainder = i < pathSegments.Length
                    ? string.Join('/', DecodeSegments(pathSegments, i))
                    : string.Empty;
                parameters[paramName] = remainder;
                return true;
            }

            if (i >= pathSegments.Length) return false;

            if (seg.StartsWith(':') && seg.Length > 1)
            {
                parameters[seg[1..]] = DecodeSegment(pathSegments[i]);
            }
            else if (seg.StartsWith('{') && seg.EndsWith('}') && seg.Length > 2)
            {
                parameters[seg[1..^1]] = DecodeSegment(pathSegments[i]);
            }
            else if (!string.Equals(seg, pathSegments[i], StringComparison.Ordinal))
            {
                return false;
            }
        }

        return patternSegments.Length == pathSegments.Length;
    }

    private static string DecodeSegment(string segment)
        => segment.Contains('%') ? CfInterop.DecodeUriComponent(segment) : segment;

    private static string[] DecodeSegments(string[] segments, int startIndex)
    {
        var count = segments.Length - startIndex;
        var decoded = new string[count];
        for (var j = 0; j < count; j++)
        {
            decoded[j] = DecodeSegment(segments[startIndex + j]);
        }
        return decoded;
    }
}
