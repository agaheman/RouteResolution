using RouteResolution.Core.Models;

namespace RouteResolution.Core.Matching;

/// <summary>
/// Transforms a flat <see cref="IReadOnlyList{RouteEntry}"/> into a frozen, three-tier
/// <see cref="RouteSnapshot"/>.
///
/// Design decisions:
/// <list type="bullet">
///   <item>Static — no instance state; acts as a pure function of its input.</item>
///   <item>Uses plain <c>Dictionary</c> during construction (single-threaded, semaphore-protected)
///         then wraps in read-only views before handing to the snapshot.</item>
///   <item>Buckets sorted by <c>VariableCount ASC</c> so more-specific routes win first.</item>
/// </list>
/// </summary>
public static class RouteSnapshotBuilder
{
    /// <summary>
    /// Builds a new, frozen <see cref="RouteSnapshot"/> from the supplied route list.
    /// </summary>
    /// <param name="routes">All active routes from the data source.</param>
    /// <returns>An immutable snapshot ready for atomic publication.</returns>
    public static RouteSnapshot Build(IReadOnlyList<RouteEntry> routes)
    {
        ArgumentNullException.ThrowIfNull(routes);

        var exact   = new Dictionary<string, RouteEntry>(routes.Count, StringComparer.Ordinal);
        var simple  = new Dictionary<string, List<SimpleRouteEntry>>(StringComparer.Ordinal);
        var complex = new Dictionary<string, List<RouteEntry>>(StringComparer.Ordinal);

        foreach (var route in routes)
        {
            if (route.VariableCount == 0)
                IndexExact(route, exact);
            else if (IsSimpleParameterized(route))
                IndexSimple(route, simple);
            else
                IndexComplex(route, complex);
        }

        // Freeze lists and wrap as IReadOnlyDictionary
        var frozenSimple = FreezeSimple(simple);
        var frozenComplex = FreezeComplex(complex);


        var exactDuplicates = routes
        .Where(r => r.VariableCount == 0)
        .GroupBy(r => RouteSnapshotBuilder.ExactKey(r.DownstreamMethod, r.DownstreamPath))
        .Where(g => g.Count() > 1)
        .ToList();

        Console.WriteLine($"Exact duplicate groups: {exactDuplicates.Count}, total duplicate rows: {exactDuplicates.Sum(g => g.Count() - 1)}");

        return new RouteSnapshot(exact, frozenSimple, frozenComplex);
    }

    // ── Key builders (internal for test access) ────────────────────────────────

    internal static string ExactKey(string method, string path)
        => $"{method.ToUpperInvariant()}:{path.Trim('/').ToLowerInvariant()}";

    internal static string SimpleKey(string method, int segmentCount)
        => $"{method.ToUpperInvariant()}:{segmentCount}";

    internal static string ComplexKey(string subsystem, string method, int segmentCount)
        => $"{subsystem}:{method.ToUpperInvariant()}:{segmentCount}";

    // ── Tier indexers ──────────────────────────────────────────────────────────

    private static void IndexExact(RouteEntry route, Dictionary<string, RouteEntry> exact)
    {
        var key = ExactKey(route.DownstreamMethod, route.DownstreamPath);
        // First-wins on duplicate key — guards against misconfiguration silently.
        exact.TryAdd(key, route);
    }

    private static void IndexSimple(RouteEntry route, Dictionary<string, List<SimpleRouteEntry>> simple)
    {
        var key   = SimpleKey(route.DownstreamMethod, route.SegmentCount);
        var entry = ParseSimpleEntry(route);

        if (!simple.TryGetValue(key, out var bucket))
        {
            bucket = new List<SimpleRouteEntry>();
            simple[key] = bucket;
        }

        bucket.Add(entry);
    }

    private static void IndexComplex(RouteEntry route, Dictionary<string, List<RouteEntry>> complex)
    {
        var key = ComplexKey(route.Subsystem, route.DownstreamMethod, route.SegmentCount);

        if (!complex.TryGetValue(key, out var bucket))
        {
            bucket = new List<RouteEntry>();
            complex[key] = bucket;
        }

        bucket.Add(route);
    }

    // ── Freeze helpers ─────────────────────────────────────────────────────────

    private static IReadOnlyDictionary<string, IReadOnlyList<SimpleRouteEntry>> FreezeSimple(
        Dictionary<string, List<SimpleRouteEntry>> simple)
        => simple.ToDictionary(
            kvp => kvp.Key,
            kvp => (IReadOnlyList<SimpleRouteEntry>)kvp.Value
                        .OrderBy(e => e.VariableCount)
                        .ToList()
                        .AsReadOnly(),
            StringComparer.Ordinal);

    private static IReadOnlyDictionary<string, IReadOnlyList<RouteEntry>> FreezeComplex(
        Dictionary<string, List<RouteEntry>> complex)
        => complex.ToDictionary(
            kvp => kvp.Key,
            kvp => (IReadOnlyList<RouteEntry>)kvp.Value
                        .OrderBy(r => r.VariableCount)
                        .ToList()
                        .AsReadOnly(),
            StringComparer.Ordinal);

    // ── Classification ─────────────────────────────────────────────────────────

    /// <summary>
    /// A route is "simple" when every parameter segment is a plain <c>{name}</c> or
    /// <c>{name:singleConstraint}</c> token with no optional markers (<c>?</c>),
    /// catch-alls (<c>*</c>), or compound constraints (multiple colons inside a token).
    /// </summary>
    private static bool IsSimpleParameterized(RouteEntry route)
    {
        var path = route.DownstreamPath.TrimStart('/');

        if (path.Contains('?') || path.Contains('*'))
            return false;

        foreach (var segment in path.Split('/'))
        {
            if (!segment.StartsWith('{') || !segment.EndsWith('}'))
                continue;

            var inner = segment[1..^1]; // trim braces
            if (inner.Count(c => c == ':') > 1)
                return false;
        }

        return true;
    }

    // ── Simple-entry parsing ───────────────────────────────────────────────────

    private static SimpleRouteEntry ParseSimpleEntry(RouteEntry route)
    {
        var segments       = route.DownstreamPath.TrimStart('/').Split('/');
        var staticSegments = new string?[segments.Length];
        var variables      = new List<VariableInfo>(route.VariableCount);

        for (int i = 0; i < segments.Length; i++)
        {
            var segment = segments[i];

            if (segment.StartsWith('{') && segment.EndsWith('}'))
            {
                staticSegments[i] = null; // marks this position as a variable

                var inner    = segment[1..^1]; // trim braces
                var colonIdx = inner.IndexOf(':');
                var name     = colonIdx < 0 ? inner : inner[..colonIdx];
                var typeName = colonIdx < 0 ? "string" : inner[(colonIdx + 1)..];

                variables.Add(new VariableInfo(name, i, typeName));
            }
            else
            {
                staticSegments[i] = segment.ToLowerInvariant();
            }
        }

        return new SimpleRouteEntry(route, staticSegments, variables.AsReadOnly());
    }
}
