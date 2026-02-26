using System.Diagnostics;
using Microsoft.Extensions.Logging;
using OpenTelemetry.Trace;
using RouteResolution.Core.Abstractions;
using RouteResolution.Core.Models;
using RouteResolution.Core.Telemetry;

namespace RouteResolution.Core.Matching;

/// <summary>
/// Production implementation of <see cref="IRouteListMatcher"/>.
///
/// Orchestrates the three-tier matching strategy (fastest first):
/// <list type="number">
///   <item>Tier 1 — Exact:            O(1)    dictionary lookup.</item>
///   <item>Tier 2 — Simple params:    O(k)    segment-count bucket scan.</item>
///   <item>Tier 3 — Complex:          O(n)    <c>TemplateMatcher</c> fallback.</item>
/// </list>
///
/// Hot-path characteristics: synchronous, lock-free, no exceptions thrown.
/// Registered as <b>Singleton</b>.
/// </summary>
public sealed class RouteListMatcher : IRouteListMatcher
{
    private readonly IRouteListLoader _loader;
    private readonly ILogger<RouteListMatcher> _logger;

    /// <summary>
    /// Initialises the matcher with its loader dependency.
    /// </summary>
    /// <param name="loader">Provides the current immutable snapshot.</param>
    /// <param name="logger">Structured logger.</param>
    public RouteListMatcher(IRouteListLoader loader, ILogger<RouteListMatcher> logger)
    {
        _loader = loader ?? throw new ArgumentNullException(nameof(loader));
        _logger = logger ?? throw new ArgumentNullException(nameof(logger));
    }

    /// <inheritdoc/>
    public RouteMatchResult Match(string path, string method)
    {
        var snapshot = _loader.CurrentSnapshot; // volatile read — zero lock

        if (snapshot.IsEmpty)
        {
            _logger.LogCritical(
                "RouteListMatcher.Match called before routes were loaded. Path={Path} Method={Method}",
                path, method);

            RouteResolutionActivitySource.MatchCounter.Add(1,
                new KeyValuePair<string, object?>("match.outcome", "not_initialized"),
                new KeyValuePair<string, object?>("match.tier",    "none"));

            return new RouteMatchResult.NotInitialized();
        }

        using var activity = RouteResolutionActivitySource.Source.StartActivity(
            "RouteListMatcher.Match", ActivityKind.Internal);

        activity?.SetTag("http.method", method);
        activity?.SetTag("url.path",    path);

        var sw = Stopwatch.StartNew();
        RouteMatchResult result;
        string tier = "none";

        try
        {
            (result, tier) = DispatchMatch(snapshot, path, method);
        }
        catch (Exception ex)
        {
            sw.Stop();
            _logger.LogError(ex,
                "Unhandled error in RouteListMatcher. Method={Method} Path={Path}",
                method, path);

            result = new RouteMatchResult.Error("Unexpected error during route matching", ex);
            tier   = "none";

            activity?.SetStatus(ActivityStatusCode.Error, ex.Message);
            activity?.AddException(ex);
        }

        sw.Stop();

        var outcome = result switch
        {
            RouteMatchResult.Found         => "found",
            RouteMatchResult.NotFound      => "not_found",
            RouteMatchResult.NotInitialized => "not_initialized",
            RouteMatchResult.Error         => "error",
            _                              => "unknown"
        };

        RouteResolutionActivitySource.MatchCounter.Add(1,
            new KeyValuePair<string, object?>("match.outcome", outcome),
            new KeyValuePair<string, object?>("match.tier",    tier));

        RouteResolutionActivitySource.MatchDuration.Record(sw.Elapsed.TotalMilliseconds,
            new KeyValuePair<string, object?>("match.outcome", outcome));

        activity?.SetTag("route_resolution.outcome",   outcome);
        activity?.SetTag("route_resolution.tier",      tier);
        activity?.SetTag("route_resolution.elapsed_ms", sw.Elapsed.TotalMilliseconds);

        return result;
    }

    // ── Private matching logic ─────────────────────────────────────────────────

    private (RouteMatchResult Result, string Tier) DispatchMatch(
        RouteSnapshot snapshot, string path, string method)
    {
        var normalizedMethod = method.ToUpperInvariant();
        var normalizedPath   = path.Trim('/').ToLowerInvariant();

        // Tier 1 — Exact
        var exact = ExactRouteTier.TryMatch(snapshot, normalizedMethod, normalizedPath);
        if (exact is not null)
        {
            _logger.LogDebug(
                "Tier-1 exact match. Method={Method} Path={Path} RouteId={RouteId}",
                method, path, exact.Id);
            return (BuildFound(exact, routeValues: null), "exact");
        }

        // Tier 2 — Simple Parameterized
        var simple = SimpleParameterizedTier.TryMatch(snapshot, normalizedMethod, normalizedPath);
        if (simple is not null)
        {
            _logger.LogDebug(
                "Tier-2 simple-param match. Method={Method} Path={Path} RouteId={RouteId}",
                method, path, simple.Value.Route.Id);
            return (BuildFound(simple.Value.Route, simple.Value.Values), "simple");
        }

        // Tier 3 — Complex
        var complex = ComplexRouteTier.TryMatch(snapshot, normalizedMethod, normalizedPath);
        if (complex is not null)
        {
            _logger.LogDebug(
                "Tier-3 complex match. Method={Method} Path={Path} RouteId={RouteId}",
                method, path, complex.Value.Route.Id);

            var aspNetValues = complex.Value.Values
                .ToDictionary(kvp => kvp.Key, kvp => kvp.Value, StringComparer.OrdinalIgnoreCase);
            return (BuildFound(complex.Value.Route, aspNetValues), "complex");
        }

        _logger.LogWarning(
            "No route matched. Method={Method} Path={Path}",
            method, path);

        return (new RouteMatchResult.NotFound(path, method), "none");
    }

    // ── Result construction ────────────────────────────────────────────────────

    private static RouteMatchResult.Found BuildFound(
        RouteEntry route,
        Dictionary<string, object?>? routeValues)
    {
        var (resolvedPath, resolvedMethod) = ResolveUpstream(route, routeValues);
        return new RouteMatchResult.Found(route, resolvedPath, resolvedMethod);
    }

    /// <summary>
    /// Substitutes route-parameter tokens in <see cref="RouteEntry.UpstreamPath"/>
    /// with the actual values extracted during matching.
    /// </summary>
    private static (string Path, string Method) ResolveUpstream(
        RouteEntry route,
        Dictionary<string, object?>? values)
    {
        var upstreamPath = route.UpstreamPath ?? route.DownstreamPath;

        if (route.VariableCount > 0 && values is { Count: > 0 })
        {
            foreach (var (key, val) in values)
            {
                upstreamPath = upstreamPath.Replace(
                    $"{{{key}}}",
                    val?.ToString() ?? string.Empty,
                    StringComparison.OrdinalIgnoreCase);
            }
        }

        var upstreamMethod = (route.UpstreamMethod ?? route.DownstreamMethod).ToUpperInvariant();
        return ("/" + upstreamPath.Trim('/'), upstreamMethod);
    }
}
