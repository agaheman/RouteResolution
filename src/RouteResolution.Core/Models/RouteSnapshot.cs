using Microsoft.AspNetCore.Routing;
using System.Diagnostics;

namespace RouteResolution.Core.Models;

/// <summary>
/// Immutable, frozen, three-tier route index.
/// Built once by <see cref="RouteResolution.Core.Matching.RouteSnapshotBuilder"/> and published
/// atomically via <c>Interlocked.Exchange</c> inside
/// <see cref="RouteResolution.Core.Loading.RouteListLoader"/>.
///
/// Thread-safety: all tiers are read-only after construction; readers are never affected
/// by a concurrent snapshot swap.
///
/// <code>
/// Tier 1 — Exact          Key = "METHOD:normalized/path"            O(1)
/// Tier 2 — Simple params  Key = "METHOD:segmentCount"               O(k), small k
/// Tier 3 — Complex        Key = "subsystem:METHOD:segmentCount"     O(n) TemplateMatcher
/// </code>
/// </summary>
public sealed class RouteSnapshot
{
    /// <summary>Tier 1 — exact route lookup. Key = <c>"METHOD:normalized/path"</c>.</summary>
    public IReadOnlyDictionary<string, RouteEntry> ExactRoutes { get; }

    /// <summary>Tier 2 — segment-count buckets. Key = <c>"METHOD:segmentCount"</c>. Sorted most-specific first.</summary>
    public IReadOnlyDictionary<string, IReadOnlyList<SimpleRouteEntry>> SimpleRoutes { get; }

    /// <summary>Tier 3 — complex / optional / catch-all. Key = <c>"subsystem:METHOD:segmentCount"</c>.</summary>
    public IReadOnlyDictionary<string, IReadOnlyList<RouteEntry>> ComplexRoutes { get; }

    /// <summary>UTC timestamp when this snapshot was built.</summary>
    public DateTimeOffset BuiltAt { get; } = DateTimeOffset.UtcNow;

    /// <summary>Total route count across all tiers (for diagnostics / health checks).</summary>
    public int TotalRouteCount { get; }

    /// <summary>
    /// Initialises an immutable snapshot from the three pre-built tier dictionaries.
    /// </summary>
    /// <param name="exactRoutes">Tier-1 dictionary.</param>
    /// <param name="simpleRoutes">Tier-2 dictionary.</param>
    /// <param name="complexRoutes">Tier-3 dictionary.</param>
    public RouteSnapshot(
        IReadOnlyDictionary<string, RouteEntry> exactRoutes,
        IReadOnlyDictionary<string, IReadOnlyList<SimpleRouteEntry>> simpleRoutes,
        IReadOnlyDictionary<string, IReadOnlyList<RouteEntry>> complexRoutes)
    {
        ExactRoutes   = exactRoutes   ?? throw new ArgumentNullException(nameof(exactRoutes));
        SimpleRoutes  = simpleRoutes  ?? throw new ArgumentNullException(nameof(simpleRoutes));
        ComplexRoutes = complexRoutes ?? throw new ArgumentNullException(nameof(complexRoutes));

        TotalRouteCount = exactRoutes.Count
                        + simpleRoutes.Values.Sum(l => l.Count)
                        + complexRoutes.Values.Sum(l => l.Count);
    }

    /// <summary>Sentinel returned before the first successful load completes.</summary>
    public static readonly RouteSnapshot Empty = new(
        new Dictionary<string, RouteEntry>(),
        new Dictionary<string, IReadOnlyList<SimpleRouteEntry>>(),
        new Dictionary<string, IReadOnlyList<RouteEntry>>());

    /// <summary><see langword="true"/> when no routes are present (pre-load or failed load).</summary>
    public bool IsEmpty => TotalRouteCount == 0;
}

// ── Supporting types ───────────────────────────────────────────────────────────

/// <summary>
/// Pre-parsed Tier-2 entry. Immutable — built once during snapshot construction.
/// </summary>
[DebuggerDisplay("{Route}")]
public sealed class SimpleRouteEntry
{
    /// <summary>Original route entry.</summary>
    public RouteEntry Route { get; }

    /// <summary>
    /// Parallel segment array.
    /// Non-null → lowercased static literal that must match exactly.
    /// <see langword="null"/> at index <c>i</c> → that position is a route parameter.
    /// </summary>
    public string?[] StaticSegments { get; }

    /// <summary>Ordered variable descriptors for parameter positions.</summary>
    public IReadOnlyList<VariableInfo> Variables { get; }

    /// <summary>Pre-computed variable count for bucket-ordering (fewer = more specific).</summary>
    public int VariableCount => Variables.Count;

    /// <summary>
    /// Constructs a new <see cref="SimpleRouteEntry"/>.
    /// </summary>
    /// <param name="route">The original route entry.</param>
    /// <param name="staticSegments">Parsed segment array (null at variable positions).</param>
    /// <param name="variables">Ordered variable descriptors.</param>
    public SimpleRouteEntry(
        RouteEntry route,
        string?[] staticSegments,
        IReadOnlyList<VariableInfo> variables)
    {
        Route          = route          ?? throw new ArgumentNullException(nameof(route));
        StaticSegments = staticSegments ?? throw new ArgumentNullException(nameof(staticSegments));
        Variables      = variables      ?? throw new ArgumentNullException(nameof(variables));
    }
}

/// <summary>Descriptor for a single route parameter within a path template.</summary>
/// <param name="Name">Parameter name, e.g. <c>"id"</c>.</param>
/// <param name="Position">Zero-based segment index.</param>
/// <param name="TypeName">Constraint type name, e.g. <c>"guid"</c>, <c>"int"</c>, <c>"string"</c>.</param>
public sealed record VariableInfo(string Name, int Position, string TypeName);
