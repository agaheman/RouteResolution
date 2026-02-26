namespace RouteResolution.Core.Models;

/// <summary>
/// Per-request resolved routing context. Analogous to <c>HttpContext</c> but scoped to
/// the route-resolution concern only.
///
/// Set once per request by <see cref="RouteResolution.Core.Middleware.RouteContextMiddleware"/>.
/// Consumed via <see cref="RouteResolution.Core.Abstractions.IRouteContextAccessor"/>.
/// </summary>
public sealed class RouteContext
{
    /// <summary>
    /// The matched route entry. <see langword="null"/> when no route matched (404 scenario).
    /// </summary>
    public RouteEntry? MatchedRoute { get; init; }

    /// <summary>
    /// The upstream path with route parameter tokens fully substituted.
    /// e.g. "/payments/orders/abc-123" resolved from template "/payments/orders/{id:guid}".
    /// <see langword="null"/> when no route matched.
    /// </summary>
    public string? ResolvedUpstreamPath { get; init; }

    /// <summary>HTTP method forwarded upstream. <see langword="null"/> when no route matched.</summary>
    public string? ResolvedUpstreamMethod { get; init; }

    /// <summary>Raw downstream path from the incoming HTTP request.</summary>
    public string IncomingPath { get; init; } = null!;

    /// <summary>HTTP method from the incoming HTTP request (UPPER-CASE).</summary>
    public string IncomingMethod { get; init; } = null!;

    /// <summary>UTC timestamp at which this context was resolved.</summary>
    public DateTimeOffset ResolvedAt { get; init; } = DateTimeOffset.UtcNow;

    /// <summary><see langword="true"/> when a route was successfully matched.</summary>
    public bool IsRouteMatched => MatchedRoute is not null;
}
