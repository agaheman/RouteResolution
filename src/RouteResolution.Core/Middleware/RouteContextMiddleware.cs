using System.Diagnostics;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Logging;
using RouteResolution.Core.Abstractions;
using CoreRouteContext = RouteResolution.Core.Models.RouteContext;
using CoreRouteMatchResult = RouteResolution.Core.Models.RouteMatchResult;

namespace RouteResolution.Core.Middleware;

/// <summary>
/// Resolves the current request's route and populates <see cref="IRouteContextAccessor.RouteContext"/>
/// before the next middleware in the pipeline runs.
///
/// Responsibilities (single responsibility):
/// <list type="number">
///   <item>Extract path + method from <see cref="HttpContext"/>.</item>
///   <item>Delegate matching to <see cref="IRouteListMatcher"/> — zero business logic here.</item>
///   <item>Map the <see cref="CoreRouteMatchResult"/> to a <see cref="CoreRouteContext"/> and write it
///         to the scoped <see cref="IRouteContextAccessor"/>.</item>
///   <item>Always call <c>next</c> — this middleware never short-circuits the pipeline.</item>
/// </list>
///
/// Recommended pipeline position:
/// <code>
/// app.UseRouting()
/// app.UseRouteContext()      ← this middleware
/// app.UseAuthentication()
/// app.UseAuthorization()
/// app.MapControllers()
/// </code>
/// </summary>
public sealed class RouteContextMiddleware
{
    private readonly RequestDelegate _next;
    private readonly IRouteListMatcher _matcher;
    private readonly ILogger<RouteContextMiddleware> _logger;

    /// <summary>
    /// Initialises the middleware.
    /// </summary>
    /// <param name="next">The next middleware delegate.</param>
    /// <param name="matcher">Route matcher singleton.</param>
    /// <param name="logger">Structured logger.</param>
    public RouteContextMiddleware(
        RequestDelegate next,
        IRouteListMatcher matcher,
        ILogger<RouteContextMiddleware> logger)
    {
        _next    = next    ?? throw new ArgumentNullException(nameof(next));
        _matcher = matcher ?? throw new ArgumentNullException(nameof(matcher));
        _logger  = logger  ?? throw new ArgumentNullException(nameof(logger));
    }

    /// <summary>Invokes the middleware.</summary>
    /// <param name="httpContext">The current HTTP context (from the pipeline).</param>
    /// <param name="accessor">Scoped — injected fresh per request.</param>
    public async Task InvokeAsync(HttpContext httpContext, IRouteContextAccessor accessor)
    {
        var path   = httpContext.Request.Path.Value ?? "/";
        var method = httpContext.Request.Method;

        if (IsStaticFileRequest(httpContext) || IsSwaggerRequest(path) || IsFaviconRequest(path))
        {
            accessor.RouteContext = new CoreRouteContext
            {
                IncomingPath = path,
                IncomingMethod = method.ToUpperInvariant()
            };

            await _next(httpContext);
            return;
        }

        accessor.RouteContext = ResolveContext(path, method);

        // Propagate the matched route id onto the current Activity so it appears in traces.
        if (accessor.RouteContext.IsRouteMatched && Activity.Current is { } activity)
        {
            activity.SetTag("route_resolution.route_id",  accessor.RouteContext.MatchedRoute!.Id);
            activity.SetTag("route_resolution.subsystem", accessor.RouteContext.MatchedRoute!.Subsystem);
            activity.SetTag("route_resolution.upstream",  accessor.RouteContext.ResolvedUpstreamPath);
        }

        await _next(httpContext);
    }

    private CoreRouteContext ResolveContext(string path, string method)
    {
        var matchResult = _matcher.Match(path, method);
        var upperMethod = method.ToUpperInvariant();

        return matchResult switch
        {
            CoreRouteMatchResult.Found f => new CoreRouteContext
            {
                MatchedRoute           = f.Route,
                ResolvedUpstreamPath   = f.ResolvedUpstreamPath,
                ResolvedUpstreamMethod = f.ResolvedUpstreamMethod,
                IncomingPath           = path,
                IncomingMethod         = upperMethod
            },

            CoreRouteMatchResult.NotFound => new CoreRouteContext
            {
                IncomingPath   = path,
                IncomingMethod = upperMethod
            },

            CoreRouteMatchResult.NotInitialized =>
                LogAndBuildEmpty(path, upperMethod,
                    "Route context middleware: matcher not initialized yet. Path={Path} Method={Method}",
                    path, upperMethod),

            CoreRouteMatchResult.Error e =>
                LogAndBuildEmpty(path, upperMethod,
                    "Route context middleware: matching error. Path={Path} Method={Method} Error={ErrorMessage}",
                    path, upperMethod, e.Message),

            _ => new CoreRouteContext { IncomingPath = path, IncomingMethod = upperMethod }
        };
    }

    private CoreRouteContext LogAndBuildEmpty(string path, string method, string message, params object[] args)
    {
        _logger.LogWarning(message, args);
        return new CoreRouteContext { IncomingPath = path, IncomingMethod = method };
    }
    private bool IsStaticFileRequest(HttpContext context)
    {
        // Check if the request has a static file extension
        var path = context.Request.Path.Value;
        if (string.IsNullOrEmpty(path))
            return false;

        // Common static file extensions
        var extensions = new[] { ".css", ".js", ".png", ".jpg", ".jpeg", ".gif",
                             ".ico", ".svg", ".woff", ".woff2", ".ttf", ".eot",
                             ".json", ".xml", ".txt" };

        return extensions.Any(ext => path.EndsWith(ext, StringComparison.OrdinalIgnoreCase));
    }

    private bool IsSwaggerRequest(string path)
    {
        return path.StartsWith("/swagger", StringComparison.OrdinalIgnoreCase) ||
               path.Contains("/api-docs", StringComparison.OrdinalIgnoreCase);
    }

    private bool IsFaviconRequest(string path)
    {
        return path.Equals("/favicon.ico", StringComparison.OrdinalIgnoreCase);
    }
}
