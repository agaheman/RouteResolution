using RouteResolution.Core.Abstractions;
using RouteResolution.Core.Models;

namespace RouteResolution.SampleApp.Infrastructure;

/// <summary>
/// In-memory implementation of <see cref="IRouteRepository"/> for the sample app.
/// In a real application this would be a Dapper or EF Core implementation hitting a database.
///
/// Seeded with a realistic set of routes across multiple subsystems so you can
/// exercise all three matching tiers (exact, simple-parameterized, complex).
/// </summary>
public sealed class InMemoryRouteRepository : IRouteRepository
{
    private static readonly IReadOnlyList<RouteEntry> _routes = BuildRoutes();

    public Task<IReadOnlyList<RouteEntry>> GetAllActiveRoutesAsync(CancellationToken ct = default)
    {
        // Simulate a tiny async latency as a real DB would have
        return Task.FromResult(_routes);
    }

    private static IReadOnlyList<RouteEntry> BuildRoutes()
    {
        var routes = new List<RouteEntry>
        {
            // ── Tier 1: Exact routes ─────────────────────────────────────────────

            // Orders subsystem
            Exact(1,  "Payments", "api/payments/orders",        "internal/payments/orders",        "GET"),
            Exact(2,  "Payments", "api/payments/orders",        "internal/payments/orders",        "POST"),
            Exact(3,  "Payments", "api/payments/orders/stats",  "internal/payments/orders/stats",  "GET"),
            Exact(4,  "Payments", "api/payments/health",        "internal/payments/health",        "GET"),

            // Catalog subsystem
            Exact(5,  "Catalog",  "api/catalog/products",       "internal/catalog/products",       "GET"),
            Exact(6,  "Catalog",  "api/catalog/products",       "internal/catalog/products",       "POST"),
            Exact(7,  "Catalog",  "api/catalog/categories",     "internal/catalog/categories",     "GET"),

            // Identity subsystem
            Exact(8,  "Identity", "api/identity/login",         "internal/identity/auth/login",    "POST"),
            Exact(9,  "Identity", "api/identity/logout",        "internal/identity/auth/logout",   "POST"),
            Exact(10, "Identity", "api/identity/health",        "internal/identity/health",        "GET"),

            // ── Tier 2: Simple parameterized routes ──────────────────────────────

            // Payments — single GUID parameter
            SimpleParam(20, "Payments",
                downstreamPath: "api/payments/orders/{orderId:guid}",
                upstreamPath:   "internal/payments/orders/{orderId}",
                method: "GET"),

            SimpleParam(21, "Payments",
                downstreamPath: "api/payments/orders/{orderId:guid}",
                upstreamPath:   "internal/payments/orders/{orderId}",
                method: "PUT"),

            SimpleParam(22, "Payments",
                downstreamPath: "api/payments/orders/{orderId:guid}",
                upstreamPath:   "internal/payments/orders/{orderId}",
                method: "DELETE"),

            // Payments — nested: order → line items
            SimpleParam(23, "Payments",
                downstreamPath: "api/payments/orders/{orderId:guid}/items",
                upstreamPath:   "internal/payments/orders/{orderId}/line-items",
                method: "GET"),

            SimpleParam(24, "Payments",
                downstreamPath: "api/payments/orders/{orderId:guid}/items/{itemId:int}",
                upstreamPath:   "internal/payments/orders/{orderId}/line-items/{itemId}",
                method: "GET"),

            // Catalog — integer product ID
            SimpleParam(30, "Catalog",
                downstreamPath: "api/catalog/products/{productId:int}",
                upstreamPath:   "internal/catalog/products/{productId}",
                method: "GET"),

            SimpleParam(31, "Catalog",
                downstreamPath: "api/catalog/products/{productId:int}",
                upstreamPath:   "internal/catalog/products/{productId}",
                method: "PUT"),

            SimpleParam(32, "Catalog",
                downstreamPath: "api/catalog/products/{productId:int}",
                upstreamPath:   "internal/catalog/products/{productId}",
                method: "DELETE"),

            // Catalog — category with string slug
            SimpleParam(33, "Catalog",
                downstreamPath: "api/catalog/categories/{slug}",
                upstreamPath:   "internal/catalog/categories/{slug}",
                method: "GET"),

            // Identity — user by GUID
            SimpleParam(40, "Identity",
                downstreamPath: "api/identity/users/{userId:guid}",
                upstreamPath:   "internal/identity/users/{userId}",
                method: "GET"),

            SimpleParam(41, "Identity",
                downstreamPath: "api/identity/users/{userId:guid}/roles",
                upstreamPath:   "internal/identity/users/{userId}/assigned-roles",
                method: "GET"),

            // ── Tier 3: Complex routes (optional params / catch-all) ─────────────

            // Catch-all for legacy API forwarding
            Complex(50, "Payments",
                downstreamPath: "api/payments/legacy/{**path}",
                upstreamPath:   "internal/payments/legacy/{path}",
                method: "GET"),

            Complex(51, "Catalog",
                downstreamPath: "api/catalog/search/{query?}",
                upstreamPath:   "internal/catalog/search/{query}",
                method: "GET"),
        };

        return routes.AsReadOnly();
    }

    // ── Builder helpers ────────────────────────────────────────────────────────

    private static RouteEntry Exact(
        long id, string subsystem,
        string downstreamPath, string upstreamPath,
        string method, int timeoutSeconds = 30)
    {
        var segments = downstreamPath.TrimStart('/').Split('/');
        return new RouteEntry
        {
            Id               = id,
            Subsystem        = subsystem,
            DownstreamPath   = downstreamPath.TrimStart('/'),
            DownstreamMethod = method.ToUpperInvariant(),
            UpstreamPath     = upstreamPath.TrimStart('/'),
            UpstreamMethod   = method.ToUpperInvariant(),
            ResponseType     = "application/json",
            SegmentCount     = segments.Length,
            VariableCount    = 0,
            TimeOutSeconds   = timeoutSeconds,
            SubsystemRouteId = id * 100,
        };
    }

    private static RouteEntry SimpleParam(
        long id, string subsystem,
        string downstreamPath, string upstreamPath,
        string method, int timeoutSeconds = 30)
    {
        var segments      = downstreamPath.TrimStart('/').Split('/');
        var variableCount = segments.Count(s => s.StartsWith('{') && s.EndsWith('}'));
        return new RouteEntry
        {
            Id               = id,
            Subsystem        = subsystem,
            DownstreamPath   = downstreamPath.TrimStart('/'),
            DownstreamMethod = method.ToUpperInvariant(),
            UpstreamPath     = upstreamPath.TrimStart('/'),
            UpstreamMethod   = method.ToUpperInvariant(),
            ResponseType     = "application/json",
            SegmentCount     = segments.Length,
            VariableCount    = variableCount,
            TimeOutSeconds   = timeoutSeconds,
            SubsystemRouteId = id * 100,
        };
    }

    private static RouteEntry Complex(
        long id, string subsystem,
        string downstreamPath, string upstreamPath,
        string method, int timeoutSeconds = 30)
    {
        var segments      = downstreamPath.TrimStart('/').Split('/');
        var variableCount = segments.Count(s => s.StartsWith('{') && s.EndsWith('}'));
        return new RouteEntry
        {
            Id               = id,
            Subsystem        = subsystem,
            DownstreamPath   = downstreamPath.TrimStart('/'),
            DownstreamMethod = method.ToUpperInvariant(),
            UpstreamPath     = upstreamPath.TrimStart('/'),
            UpstreamMethod   = method.ToUpperInvariant(),
            ResponseType     = "application/json",
            SegmentCount     = segments.Length,
            VariableCount    = variableCount,
            TimeOutSeconds   = timeoutSeconds,
            SubsystemRouteId = id * 100,
        };
    }
}
