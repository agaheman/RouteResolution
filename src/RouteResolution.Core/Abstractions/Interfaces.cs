using RouteResolution.Core.Models;

namespace RouteResolution.Core.Abstractions;

// ═══════════════════════════════════════════════════════════════════════════════
//  IRouteRepository
//  Infrastructure concern — implemented in RouteResolution.Infrastructure.
//  Core depends only on this interface; it knows nothing about EF/Dapper/SQL.
// ═══════════════════════════════════════════════════════════════════════════════

/// <summary>
/// Data-access abstraction for fetching route configurations.
/// </summary>
public interface IRouteRepository
{
    /// <summary>
    /// Returns all active route entries from the data source.
    /// Implementation must be idempotent and safe to call multiple times.
    /// </summary>
    Task<IReadOnlyList<RouteEntry>> GetAllActiveRoutesAsync(CancellationToken ct = default);
}


// ═══════════════════════════════════════════════════════════════════════════════
//  IRouteListLoader
//  Singleton. Owns the snapshot lifecycle: load → cache → build → atomic swap.
// ═══════════════════════════════════════════════════════════════════════════════

/// <summary>
/// Manages the route snapshot lifecycle:
/// <list type="bullet">
///   <item>Loads routes from <see cref="IRouteRepository"/> on startup.</item>
///   <item>Caches the raw list in <c>IMemoryCache</c>.</item>
///   <item>Builds an immutable <see cref="RouteSnapshot"/> and exposes it lock-free.</item>
///   <item>Supports hot-reload: re-fetch → rebuild → atomic pointer swap.</item>
/// </list>
/// Thread-safety: <see cref="CurrentSnapshot"/> is a volatile read of an immutable object.
/// Writers serialise via <c>SemaphoreSlim(1,1)</c>; readers never block.
/// </summary>
public interface IRouteListLoader
{
    /// <summary>
    /// The currently active snapshot.
    /// Returns <see cref="RouteSnapshot.Empty"/> before the first load completes.
    /// </summary>
    RouteSnapshot CurrentSnapshot { get; }

    /// <summary>
    /// Loads routes (from cache if available, otherwise from the DB), builds the snapshot,
    /// and swaps it atomically. Idempotent — safe to call if already loaded.
    /// Intended for the <c>IHostedService.StartAsync</c> call path.
    /// </summary>
    Task LoadAsync(CancellationToken ct = default);

    /// <summary>
    /// Forces a re-fetch from the DB (bypasses cache), rebuilds the snapshot,
    /// and swaps it atomically. Does NOT block concurrent HTTP reads.
    /// Safe to call at runtime from a management endpoint or background job.
    /// </summary>
    Task ReloadAsync(CancellationToken ct = default);
}


// ═══════════════════════════════════════════════════════════════════════════════
//  IRouteListMatcher
//  Stateless. Reads the current snapshot and dispatches across three tiers.
// ═══════════════════════════════════════════════════════════════════════════════

/// <summary>
/// Resolves an incoming HTTP request (path + method) to zero or one <see cref="RouteEntry"/>.
///
/// Matching tiers (fastest first):
/// <list type="number">
///   <item>Exact       — O(1) dictionary lookup</item>
///   <item>Simple params — O(k) segment-count bucket scan</item>
///   <item>Complex     — O(n) <c>TemplateMatcher</c> fallback</item>
/// </list>
///
/// Contract: never throws. Returns a typed <see cref="RouteMatchResult"/>.
/// </summary>
public interface IRouteListMatcher
{
    /// <summary>
    /// Attempts to find the single best-matching route for the given request.
    /// </summary>
    /// <param name="path">Raw request path, e.g. "/api/orders/abc-123".</param>
    /// <param name="method">HTTP method (any casing; normalised internally).</param>
    RouteMatchResult Match(string path, string method);
}


// ═══════════════════════════════════════════════════════════════════════════════
//  IRouteContextAccessor
//  Scoped per-request. Backed by AsyncLocal — mirrors IHttpContextAccessor pattern.
// ═══════════════════════════════════════════════════════════════════════════════

/// <summary>
/// Provides ambient, per-request access to the resolved <see cref="RouteContext"/>.
/// Set by <see cref="RouteResolution.Core.Middleware.RouteContextMiddleware"/>;
/// consumed by downstream middleware, filters, and application services.
///
/// Registered as <b>Scoped</b> — one instance per HTTP request lifetime.
/// </summary>
public interface IRouteContextAccessor
{
    /// <summary>
    /// The resolved route context for the current request.
    /// <see langword="null"/> before middleware has run or when resolution was skipped.
    /// </summary>
    RouteContext? RouteContext { get; set; }
}
