using RouteResolution.Core.Abstractions;
using CoreRouteContext = RouteResolution.Core.Models.RouteContext;
using CoreRouteMatchResult = RouteResolution.Core.Models.RouteMatchResult;

namespace RouteResolution.SampleApp.Extensions;

/// <summary>
/// Middleware that rewrites gateway demo requests so the route resolver
/// sees the correct virtual path rather than the full /gateway/** path.
///
/// When a request arrives at /gateway/api/payments/orders/... the
/// <see cref="IRouteContextAccessor"/> is populated using the stripped
/// path /api/payments/orders/... so that route matching works correctly.
/// </summary>
public sealed class GatewayPathRewriteMiddleware
{
    private readonly RequestDelegate _next;
    private readonly IRouteListMatcher _matcher;

    /// <summary>Initialises the middleware.</summary>
    public GatewayPathRewriteMiddleware(RequestDelegate next, IRouteListMatcher matcher)
    {
        _next    = next    ?? throw new ArgumentNullException(nameof(next));
        _matcher = matcher ?? throw new ArgumentNullException(nameof(matcher));
    }

    /// <summary>Invokes the middleware.</summary>
    public async Task InvokeAsync(HttpContext ctx, IRouteContextAccessor accessor)
    {
        var originalPath = ctx.Request.Path.Value ?? "/";

        // Only rewrite /gateway/** paths
        if (originalPath.StartsWith("/gateway/", StringComparison.OrdinalIgnoreCase))
        {
            var virtualPath = originalPath["/gateway".Length..]; // strip prefix
            var method      = ctx.Request.Method;

            var matchResult = _matcher.Match(virtualPath, method);

            accessor.RouteContext = matchResult switch
            {
                CoreRouteMatchResult.Found f => new CoreRouteContext
                {
                    MatchedRoute           = f.Route,
                    ResolvedUpstreamPath   = f.ResolvedUpstreamPath,
                    ResolvedUpstreamMethod = f.ResolvedUpstreamMethod,
                    IncomingPath           = virtualPath,
                    IncomingMethod         = method.ToUpperInvariant()
                },
                _ => new CoreRouteContext
                {
                    IncomingPath   = virtualPath,
                    IncomingMethod = method.ToUpperInvariant()
                }
            };
        }

        await _next(ctx);
    }
}

/// <summary>
/// Extension methods for registering <see cref="GatewayPathRewriteMiddleware"/>.
/// </summary>
public static class GatewayPathRewriteExtensions
{
    /// <summary>Adds the gateway path-rewrite middleware to the pipeline.</summary>
    public static IApplicationBuilder UseGatewayPathRewrite(this IApplicationBuilder app)
        => app.UseMiddleware<GatewayPathRewriteMiddleware>();
}
