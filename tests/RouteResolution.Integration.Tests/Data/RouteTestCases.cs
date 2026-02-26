using RouteResolution.Core.Models;

namespace RouteResolution.Integration.Tests.Data;

/// <summary>
/// Master catalogue of route test cases covering all matching scenarios.
///
/// Organised into sections:
/// <list type="bullet">
///   <item>Tier-1 Exact routes</item>
///   <item>Tier-2 Simple parameterised — GUID, int, long, decimal, bool, string, nested</item>
///   <item>Tier-3 Complex — optional params, catch-alls</item>
///   <item>Edge cases — root, trailing slash, unicode, very long paths, repeated segments</item>
///   <item>Same path, different HTTP methods (method-based routing)</item>
///   <item>Query-string paths (query strings are stripped before matching)</item>
/// </list>
/// </summary>
public static class RouteTestCases
{
    // ═══════════════════════════════════════════════════════════════════════════
    //  CATALOGUE OF ALL ROUTES
    //  Registered in the test snapshot.
    // ═══════════════════════════════════════════════════════════════════════════

    public static IReadOnlyList<RouteEntry> AllRoutes { get; } = BuildRoutes();

    private static IReadOnlyList<RouteEntry> BuildRoutes()
    {
        long id = 1;

        var routes = new List<RouteEntry>
        {
            // ── Tier 1: Exact ──────────────────────────────────────────────────

            // Basic exact — various subsystems
            E(id++, "Payments", "api/payments/orders",          "GET",    "internal/payments/orders"),
            E(id++, "Payments", "api/payments/orders",          "POST",   "internal/payments/orders"),
            E(id++, "Payments", "api/payments/orders",          "DELETE", "internal/payments/orders/delete"),
            E(id++, "Payments", "api/payments/health",          "GET",    "internal/payments/health"),
            E(id++, "Payments", "api/payments/orders/stats",    "GET",    "internal/payments/orders/statistics"),
            E(id++, "Catalog",  "api/catalog/products",         "GET",    "internal/catalog/products"),
            E(id++, "Catalog",  "api/catalog/products",         "POST",   "internal/catalog/products"),
            E(id++, "Catalog",  "api/catalog/categories",       "GET",    "internal/catalog/categories"),
            E(id++, "Identity", "api/identity/login",           "POST",   "internal/identity/auth/login"),
            E(id++, "Identity", "api/identity/logout",          "POST",   "internal/identity/auth/logout"),
            E(id++, "Identity", "api/identity/refresh",         "POST",   "internal/identity/auth/refresh"),
            E(id++, "Identity", "api/identity/health",          "GET",    "internal/identity/health"),

            // Root-level health
            E(id++, "Gateway",  "health",                       "GET",    "internal/gateway/health"),
            E(id++, "Gateway",  "health",                       "HEAD",   "internal/gateway/health"),

            // Deep path — many segments
            E(id++, "Reporting","api/reporting/v2/revenue/monthly/summary","GET","internal/reporting/revenue/monthly"),

            // PUT on exact path
            E(id++, "Catalog",  "api/catalog/settings",         "PUT",    "internal/catalog/settings"),
            E(id++, "Catalog",  "api/catalog/settings",         "GET",    "internal/catalog/settings"),
            E(id++, "Catalog",  "api/catalog/settings",         "PATCH",  "internal/catalog/settings/patch"),

            // ── Tier 2: Simple parameterised ──────────────────────────────────

            // GUID params
            P(id++, "Payments", "api/payments/orders/{orderId:guid}",
                                "internal/payments/orders/{orderId}", "GET"),
            P(id++, "Payments", "api/payments/orders/{orderId:guid}",
                                "internal/payments/orders/{orderId}", "PUT"),
            P(id++, "Payments", "api/payments/orders/{orderId:guid}",
                                "internal/payments/orders/{orderId}", "DELETE"),
            P(id++, "Payments", "api/payments/orders/{orderId:guid}/cancel",
                                "internal/payments/orders/{orderId}/cancel", "POST"),

            // int params
            P(id++, "Catalog",  "api/catalog/products/{productId:int}",
                                "internal/catalog/products/{productId}", "GET"),
            P(id++, "Catalog",  "api/catalog/products/{productId:int}",
                                "internal/catalog/products/{productId}", "PUT"),
            P(id++, "Catalog",  "api/catalog/products/{productId:int}",
                                "internal/catalog/products/{productId}", "DELETE"),

            // long param
            P(id++, "Catalog",  "api/catalog/skus/{skuId:long}",
                                "internal/catalog/skus/{skuId}", "GET"),

            // decimal param
            P(id++, "Payments", "api/payments/rates/{rate:decimal}",
                                "internal/payments/exchange/{rate}", "GET"),

            // double param
            P(id++, "Analytics","api/analytics/score/{score:double}",
                                "internal/analytics/score/{score}", "GET"),

            // bool param
            P(id++, "Feature",  "api/features/toggle/{enabled:bool}",
                                "internal/features/set/{enabled}", "POST"),

            // string (untyped) param
            P(id++, "Catalog",  "api/catalog/categories/{slug}",
                                "internal/catalog/categories/by-slug/{slug}", "GET"),

            // Identity GUID + nested
            P(id++, "Identity", "api/identity/users/{userId:guid}",
                                "internal/identity/users/{userId}", "GET"),
            P(id++, "Identity", "api/identity/users/{userId:guid}",
                                "internal/identity/users/{userId}", "PUT"),
            P(id++, "Identity", "api/identity/users/{userId:guid}/roles",
                                "internal/identity/users/{userId}/assigned-roles", "GET"),
            P(id++, "Identity", "api/identity/users/{userId:guid}/roles",
                                "internal/identity/users/{userId}/assigned-roles", "POST"),
            P(id++, "Identity", "api/identity/users/{userId:guid}/roles/{roleId:guid}",
                                "internal/identity/users/{userId}/roles/{roleId}", "DELETE"),

            // Two params — order + item
            P(id++, "Payments", "api/payments/orders/{orderId:guid}/items",
                                "internal/payments/orders/{orderId}/line-items", "GET"),
            P(id++, "Payments", "api/payments/orders/{orderId:guid}/items/{itemId:int}",
                                "internal/payments/orders/{orderId}/line-items/{itemId}", "GET"),
            P(id++, "Payments", "api/payments/orders/{orderId:guid}/items/{itemId:int}",
                                "internal/payments/orders/{orderId}/line-items/{itemId}", "PUT"),

            // Mixed static + guid + int nested deep
            P(id++, "Catalog",  "api/catalog/brands/{brandId:int}/products/{productId:int}",
                                "internal/catalog/brands/{brandId}/products/{productId}", "GET"),

            // Version prefix
            P(id++, "Payments", "api/v2/payments/orders/{orderId:guid}",
                                "internal/v2/payments/orders/{orderId}", "GET"),

            // ── Tier 3: Complex (optional / catch-all) ─────────────────────────

            // Optional segment
            C(id++, "Catalog",  "api/catalog/search/{query?}",
                                "internal/catalog/search/{query}", "GET"),

            // Catch-all for legacy forwarding
            C(id++, "Payments", "api/payments/legacy/{**path}",
                                "internal/payments/legacy/{path}", "GET"),
        };

        return routes.AsReadOnly();
    }

    // ── Private helpers ────────────────────────────────────────────────────────

    private static RouteEntry E(long id, string sub, string ds, string method, string us)
    {
        var segs = ds.TrimStart('/').Split('/');
        return new RouteEntry
        {
            Id               = id,
            Subsystem        = sub,
            DownstreamPath   = ds.TrimStart('/'),
            DownstreamMethod = method.ToUpperInvariant(),
            UpstreamPath     = us.TrimStart('/'),
            UpstreamMethod   = method.ToUpperInvariant(),
            ResponseType     = "application/json",
            SegmentCount     = segs.Length,
            VariableCount    = 0,
            TimeOutSeconds   = 30,
            SubsystemRouteId = id * 100,
        };
    }

    private static RouteEntry P(long id, string sub, string ds, string us, string method)
    {
        var segs = ds.TrimStart('/').Split('/');
        var vars = segs.Count(s => s.StartsWith('{') && s.EndsWith('}'));
        return new RouteEntry
        {
            Id               = id,
            Subsystem        = sub,
            DownstreamPath   = ds.TrimStart('/'),
            DownstreamMethod = method.ToUpperInvariant(),
            UpstreamPath     = us.TrimStart('/'),
            UpstreamMethod   = method.ToUpperInvariant(),
            ResponseType     = "application/json",
            SegmentCount     = segs.Length,
            VariableCount    = vars,
            TimeOutSeconds   = 30,
            SubsystemRouteId = id * 100,
        };
    }

    private static RouteEntry C(long id, string sub, string ds, string us, string method)
        => P(id, sub, ds, us, method); // Complex uses same shape; categorisation happens in builder
}
