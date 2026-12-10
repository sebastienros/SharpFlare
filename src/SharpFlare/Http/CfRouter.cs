using SharpFlare.Internal;
using SharpFlare.Interop;

namespace SharpFlare;

/// <summary>
/// Execution context passed to middleware and matched route handlers in a <see cref="CfRouter"/> pipeline.
/// </summary>
public sealed class CfRouteContext
{
    /// <summary>
    /// Gets the incoming <see cref="CfRequest"/> being handled.
    /// </summary>
    public CfRequest Request { get; }

    /// <summary>
    /// Gets the Worker environment bindings and variables (<see cref="CfEnv"/>) for this invocation.
    /// </summary>
    public CfEnv Env { get; }

    /// <summary>
    /// Gets the Cloudflare Workers execution context (<see cref="CfExecutionContext"/>) for background tasks such as <c>waitUntil()</c>.
    /// </summary>
    public CfExecutionContext ExecutionContext { get; }

    /// <summary>
    /// Gets the URL-decoded route parameters extracted from the matched route pattern (for example, <c>:id</c>, <c>{id}</c>, or <c>*path</c>).
    /// </summary>
    public IReadOnlyDictionary<string, string> Params { get; }

    /// <summary>
    /// Initializes a new <see cref="CfRouteContext"/>.
    /// </summary>
    /// <param name="request">The incoming HTTP request.</param>
    /// <param name="env">The Worker environment bindings.</param>
    /// <param name="ctx">The Worker execution context.</param>
    /// <param name="routeParams">The matched route parameters dictionary.</param>
    public CfRouteContext(CfRequest request, CfEnv env, CfExecutionContext ctx, IReadOnlyDictionary<string, string> routeParams)
    {
        Request = request;
        Env = env;
        ExecutionContext = ctx;
        Params = routeParams;
    }

    /// <summary>
    /// Returns the value of the specified route parameter, or <see langword="null"/> if not present.
    /// </summary>
    /// <param name="name">The case-sensitive route parameter name.</param>
    /// <returns>The route parameter value if present; otherwise, <see langword="null"/>.</returns>
    public string? GetParam(string name) => Params.TryGetValue(name, out var value) ? value : null;

    /// <summary>
    /// Returns the value of the specified route parameter, throwing <see cref="SharpFlareException"/> if absent.
    /// </summary>
    /// <param name="name">The case-sensitive route parameter name.</param>
    /// <returns>The route parameter value.</returns>
    /// <exception cref="SharpFlareException">Thrown when no route parameter with <paramref name="name"/> was matched.</exception>
    public string GetRequiredParam(string name)
        => Params.TryGetValue(name, out var value)
            ? value
            : throw new SharpFlareException($"Route parameter '{name}' was not found.");

    /// <summary>
    /// Returns the first value of the specified URL query parameter, or <see langword="null"/> if absent.
    /// </summary>
    /// <param name="name">The case-sensitive query parameter name.</param>
    /// <returns>The first query parameter value if present; otherwise, <see langword="null"/>.</returns>
    public string? GetQuery(string name) => Request.GetQuery(name);

    /// <summary>
    /// Returns all values associated with the specified URL query parameter.
    /// </summary>
    /// <param name="name">The case-sensitive query parameter name.</param>
    /// <returns>A read-only list of values for <paramref name="name"/>, or an empty list if absent.</returns>
    public IReadOnlyList<string> GetQueryValues(string name) => Request.GetQueryValues(name);

    /// <summary>
    /// Returns the decoded value of the specified request cookie, or <see langword="null"/> if absent.
    /// </summary>
    /// <param name="name">The case-sensitive cookie name.</param>
    /// <returns>The cookie value if present; otherwise, <see langword="null"/>.</returns>
    public string? GetCookie(string name) => Request.GetCookie(name);

    /// <summary>
    /// Creates a structured <see cref="CfLogger"/> scoped to the specified category and minimum log level.
    /// </summary>
    /// <param name="category">The logger category name (defaults to <c>"Worker"</c>).</param>
    /// <param name="minimumLevel">The minimum <see cref="CfLogLevel"/> to emit (defaults to <see cref="CfLogLevel.Information"/>).</param>
    /// <returns>A new <see cref="CfLogger"/> instance.</returns>
    public CfLogger CreateLogger(string category = "Worker", CfLogLevel minimumLevel = CfLogLevel.Information)
        => new(category, minimumLevel);
}

/// <summary>
/// Represents an asynchronous HTTP route handler invoked by <see cref="CfRouter"/>.
/// </summary>
/// <param name="context">The current <see cref="CfRouteContext"/>.</param>
/// <returns>A task that resolves with the <see cref="CfResponse"/> to return to the client.</returns>
public delegate Task<CfResponse> CfRouteHandler(CfRouteContext context);

/// <summary>
/// Represents an asynchronous middleware component in a <see cref="CfRouter"/> request pipeline.
/// </summary>
/// <param name="context">The current <see cref="CfRouteContext"/>.</param>
/// <param name="next">The delegate invoking the next middleware or terminal route handler in the pipeline.</param>
/// <returns>A task that resolves with the <see cref="CfResponse"/> produced by the middleware or downstream pipeline.</returns>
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

    /// <summary>
    /// Appends a middleware component to the router pipeline in registration order.
    /// </summary>
    /// <param name="middleware">The <see cref="CfMiddleware"/> delegate to register.</param>
    /// <returns>This <see cref="CfRouter"/> instance for fluent chaining.</returns>
    public CfRouter Use(CfMiddleware middleware)
    {
        _middlewares.Add(middleware);
        return this;
    }

    /// <summary>
    /// Registers built-in Cross-Origin Resource Sharing (CORS) middleware handling both preflight <c>OPTIONS</c>
    /// requests and CORS response headers.
    /// </summary>
    /// <param name="options">Optional <see cref="CfCorsOptions"/> configuration; defaults are used when <see langword="null"/>.</param>
    /// <returns>This <see cref="CfRouter"/> instance for fluent chaining.</returns>
    public CfRouter UseCors(CfCorsOptions? options = null)
        => Use(CfCorsMiddleware.Create(options));

    /// <summary>
    /// Registers an asynchronous route handler for the specified HTTP method (or any method when <paramref name="method"/> is <see langword="null"/>) and path pattern.
    /// </summary>
    /// <param name="method">The HTTP method (case-insensitive, for example <c>"GET"</c>), or <see langword="null"/> to match any HTTP method.</param>
    /// <param name="pattern">The route path pattern supporting static segments, <c>:param</c> / <c>{param}</c> parameters, and <c>*wildcard</c> catch-alls.</param>
    /// <param name="handler">The asynchronous handler to invoke when the route matches.</param>
    /// <returns>This <see cref="CfRouter"/> instance for fluent chaining.</returns>
    public CfRouter On(string? method, string pattern, CfRouteHandler handler)
    {
        _routes.Add(new RouteEntry(method?.ToUpperInvariant(), CfRouteMatcher.SplitSegments(pattern), handler));
        return this;
    }

    /// <summary>
    /// Registers a synchronous route handler for the specified HTTP method (or any method when <paramref name="method"/> is <see langword="null"/>) and path pattern.
    /// </summary>
    /// <param name="method">The HTTP method (case-insensitive, for example <c>"GET"</c>), or <see langword="null"/> to match any HTTP method.</param>
    /// <param name="pattern">The route path pattern supporting static segments, <c>:param</c> / <c>{param}</c> parameters, and <c>*wildcard</c> catch-alls.</param>
    /// <param name="handler">The synchronous handler to invoke when the route matches.</param>
    /// <returns>This <see cref="CfRouter"/> instance for fluent chaining.</returns>
    public CfRouter On(string? method, string pattern, Func<CfRouteContext, CfResponse> handler)
        => On(method, pattern, ctx => Task.FromResult(handler(ctx)));

    /// <summary>
    /// Registers an asynchronous route handler for HTTP <c>GET</c> requests matching <paramref name="pattern"/>.
    /// </summary>
    /// <param name="pattern">The route path pattern.</param>
    /// <param name="handler">The asynchronous handler to invoke.</param>
    /// <returns>This <see cref="CfRouter"/> instance for fluent chaining.</returns>
    public CfRouter Get(string pattern, CfRouteHandler handler) => On("GET", pattern, handler);

    /// <summary>
    /// Registers a synchronous route handler for HTTP <c>GET</c> requests matching <paramref name="pattern"/>.
    /// </summary>
    /// <param name="pattern">The route path pattern.</param>
    /// <param name="handler">The synchronous handler to invoke.</param>
    /// <returns>This <see cref="CfRouter"/> instance for fluent chaining.</returns>
    public CfRouter Get(string pattern, Func<CfRouteContext, CfResponse> handler) => On("GET", pattern, handler);

    /// <summary>
    /// Registers an asynchronous route handler for HTTP <c>POST</c> requests matching <paramref name="pattern"/>.
    /// </summary>
    /// <param name="pattern">The route path pattern.</param>
    /// <param name="handler">The asynchronous handler to invoke.</param>
    /// <returns>This <see cref="CfRouter"/> instance for fluent chaining.</returns>
    public CfRouter Post(string pattern, CfRouteHandler handler) => On("POST", pattern, handler);

    /// <summary>
    /// Registers a synchronous route handler for HTTP <c>POST</c> requests matching <paramref name="pattern"/>.
    /// </summary>
    /// <param name="pattern">The route path pattern.</param>
    /// <param name="handler">The synchronous handler to invoke.</param>
    /// <returns>This <see cref="CfRouter"/> instance for fluent chaining.</returns>
    public CfRouter Post(string pattern, Func<CfRouteContext, CfResponse> handler) => On("POST", pattern, handler);

    /// <summary>
    /// Registers an asynchronous route handler for HTTP <c>PUT</c> requests matching <paramref name="pattern"/>.
    /// </summary>
    /// <param name="pattern">The route path pattern.</param>
    /// <param name="handler">The asynchronous handler to invoke.</param>
    /// <returns>This <see cref="CfRouter"/> instance for fluent chaining.</returns>
    public CfRouter Put(string pattern, CfRouteHandler handler) => On("PUT", pattern, handler);

    /// <summary>
    /// Registers a synchronous route handler for HTTP <c>PUT</c> requests matching <paramref name="pattern"/>.
    /// </summary>
    /// <param name="pattern">The route path pattern.</param>
    /// <param name="handler">The synchronous handler to invoke.</param>
    /// <returns>This <see cref="CfRouter"/> instance for fluent chaining.</returns>
    public CfRouter Put(string pattern, Func<CfRouteContext, CfResponse> handler) => On("PUT", pattern, handler);

    /// <summary>
    /// Registers an asynchronous route handler for HTTP <c>PATCH</c> requests matching <paramref name="pattern"/>.
    /// </summary>
    /// <param name="pattern">The route path pattern.</param>
    /// <param name="handler">The asynchronous handler to invoke.</param>
    /// <returns>This <see cref="CfRouter"/> instance for fluent chaining.</returns>
    public CfRouter Patch(string pattern, CfRouteHandler handler) => On("PATCH", pattern, handler);

    /// <summary>
    /// Registers a synchronous route handler for HTTP <c>PATCH</c> requests matching <paramref name="pattern"/>.
    /// </summary>
    /// <param name="pattern">The route path pattern.</param>
    /// <param name="handler">The synchronous handler to invoke.</param>
    /// <returns>This <see cref="CfRouter"/> instance for fluent chaining.</returns>
    public CfRouter Patch(string pattern, Func<CfRouteContext, CfResponse> handler) => On("PATCH", pattern, handler);

    /// <summary>
    /// Registers an asynchronous route handler for HTTP <c>DELETE</c> requests matching <paramref name="pattern"/>.
    /// </summary>
    /// <param name="pattern">The route path pattern.</param>
    /// <param name="handler">The asynchronous handler to invoke.</param>
    /// <returns>This <see cref="CfRouter"/> instance for fluent chaining.</returns>
    public CfRouter Delete(string pattern, CfRouteHandler handler) => On("DELETE", pattern, handler);

    /// <summary>
    /// Registers a synchronous route handler for HTTP <c>DELETE</c> requests matching <paramref name="pattern"/>.
    /// </summary>
    /// <param name="pattern">The route path pattern.</param>
    /// <param name="handler">The synchronous handler to invoke.</param>
    /// <returns>This <see cref="CfRouter"/> instance for fluent chaining.</returns>
    public CfRouter Delete(string pattern, Func<CfRouteContext, CfResponse> handler) => On("DELETE", pattern, handler);

    /// <summary>
    /// Registers an asynchronous route handler for HTTP <c>HEAD</c> requests matching <paramref name="pattern"/>.
    /// </summary>
    /// <param name="pattern">The route path pattern.</param>
    /// <param name="handler">The asynchronous handler to invoke.</param>
    /// <returns>This <see cref="CfRouter"/> instance for fluent chaining.</returns>
    public CfRouter Head(string pattern, CfRouteHandler handler) => On("HEAD", pattern, handler);

    /// <summary>
    /// Registers a synchronous route handler for HTTP <c>HEAD</c> requests matching <paramref name="pattern"/>.
    /// </summary>
    /// <param name="pattern">The route path pattern.</param>
    /// <param name="handler">The synchronous handler to invoke.</param>
    /// <returns>This <see cref="CfRouter"/> instance for fluent chaining.</returns>
    public CfRouter Head(string pattern, Func<CfRouteContext, CfResponse> handler) => On("HEAD", pattern, handler);

    /// <summary>
    /// Registers an asynchronous route handler for HTTP <c>OPTIONS</c> requests matching <paramref name="pattern"/>.
    /// </summary>
    /// <param name="pattern">The route path pattern.</param>
    /// <param name="handler">The asynchronous handler to invoke.</param>
    /// <returns>This <see cref="CfRouter"/> instance for fluent chaining.</returns>
    public CfRouter Options(string pattern, CfRouteHandler handler) => On("OPTIONS", pattern, handler);

    /// <summary>
    /// Registers a synchronous route handler for HTTP <c>OPTIONS</c> requests matching <paramref name="pattern"/>.
    /// </summary>
    /// <param name="pattern">The route path pattern.</param>
    /// <param name="handler">The synchronous handler to invoke.</param>
    /// <returns>This <see cref="CfRouter"/> instance for fluent chaining.</returns>
    public CfRouter Options(string pattern, Func<CfRouteContext, CfResponse> handler) => On("OPTIONS", pattern, handler);

    /// <summary>
    /// Registers an asynchronous route handler matching any HTTP method for <paramref name="pattern"/>.
    /// </summary>
    /// <param name="pattern">The route path pattern.</param>
    /// <param name="handler">The asynchronous handler to invoke.</param>
    /// <returns>This <see cref="CfRouter"/> instance for fluent chaining.</returns>
    public CfRouter Any(string pattern, CfRouteHandler handler) => On(null, pattern, handler);

    /// <summary>
    /// Registers a synchronous route handler matching any HTTP method for <paramref name="pattern"/>.
    /// </summary>
    /// <param name="pattern">The route path pattern.</param>
    /// <param name="handler">The synchronous handler to invoke.</param>
    /// <returns>This <see cref="CfRouter"/> instance for fluent chaining.</returns>
    public CfRouter Any(string pattern, Func<CfRouteContext, CfResponse> handler) => On(null, pattern, handler);

    /// <summary>
    /// Configures a custom handler invoked when no registered route matches the request path.
    /// </summary>
    /// <param name="handler">The fallback handler returning a <see cref="CfResponse"/> (typically <c>404 Not Found</c>).</param>
    /// <returns>This <see cref="CfRouter"/> instance for fluent chaining.</returns>
    public CfRouter NotFound(CfRouteHandler handler)
    {
        _notFoundHandler = handler;
        return this;
    }

    /// <summary>
    /// Configures a global error handler invoked when an unhandled exception escapes middleware or a matched route handler.
    /// </summary>
    /// <param name="handler">An asynchronous handler receiving the thrown <see cref="Exception"/> and <see cref="CfRouteContext"/> and returning an error <see cref="CfResponse"/>.</param>
    /// <returns>This <see cref="CfRouter"/> instance for fluent chaining.</returns>
    public CfRouter OnError(Func<Exception, CfRouteContext, Task<CfResponse>> handler)
    {
        _errorHandler = handler;
        return this;
    }

    /// <summary>
    /// Matches <paramref name="request"/> against registered routes and executes the middleware pipeline and matched handler.
    /// </summary>
    /// <param name="request">The incoming HTTP request.</param>
    /// <param name="env">The Worker environment bindings.</param>
    /// <param name="ctx">The Worker execution context.</param>
    /// <returns>A task that resolves with the resulting <see cref="CfResponse"/>.</returns>
    /// <remarks>
    /// Automatically falls back from <c>HEAD</c> to a matching <c>GET</c> route (stripping the response body while preserving status and headers),
    /// returns <c>405 Method Not Allowed</c> with an RFC 9110 <c>Allow</c> header when a path matches only other methods,
    /// and invokes the configured <see cref="NotFound"/> or <see cref="OnError"/> handler as appropriate.
    /// </remarks>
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
