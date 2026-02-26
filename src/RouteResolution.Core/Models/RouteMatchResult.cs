namespace RouteResolution.Core.Models;

/// <summary>
/// Discriminated union returned by <see cref="RouteResolution.Core.Abstractions.IRouteListMatcher.Match"/>.
///
/// Design rationale: a closed hierarchy of sealed records prevents exceptions on the hot path
/// and forces callers to handle every outcome via pattern matching.
/// </summary>
public abstract record RouteMatchResult
{
    // Closed hierarchy — only the nested types below are valid subtypes.
    private RouteMatchResult() { }

    // ── Success ────────────────────────────────────────────────────────────────

    /// <summary>
    /// A matching route was found.
    /// <see cref="Route"/> — the resolved entry.
    /// <see cref="ResolvedUpstreamPath"/> — upstream path with tokens replaced.
    /// <see cref="ResolvedUpstreamMethod"/> — HTTP method forwarded upstream.
    /// </summary>
    public sealed record Found(
        RouteEntry Route,
        string ResolvedUpstreamPath,
        string ResolvedUpstreamMethod) : RouteMatchResult;

    // ── Failure ────────────────────────────────────────────────────────────────

    /// <summary>No route matched. Callers should return HTTP 404.</summary>
    public sealed record NotFound(string Path, string Method) : RouteMatchResult;

    /// <summary>
    /// Route table not yet loaded (startup race / first request too early).
    /// Callers should return HTTP 503.
    /// </summary>
    public sealed record NotInitialized : RouteMatchResult;

    /// <summary>
    /// Unexpected exception inside the matcher.
    /// Callers should return HTTP 502 / 500 and log.
    /// </summary>
    public sealed record Error(string Message, Exception? Exception = null) : RouteMatchResult;

    // ── Helpers ────────────────────────────────────────────────────────────────

    /// <summary>True when this result is a <see cref="Found"/>.</summary>
    public bool IsFound => this is Found;

    /// <summary>Destructures a <see cref="Found"/> result; returns false for all other cases.</summary>
    public bool TryGetFound(
        out RouteEntry route,
        out string resolvedUpstreamPath,
        out string resolvedUpstreamMethod)
    {
        if (this is Found f)
        {
            route                  = f.Route;
            resolvedUpstreamPath   = f.ResolvedUpstreamPath;
            resolvedUpstreamMethod = f.ResolvedUpstreamMethod;
            return true;
        }

        route                  = null!;
        resolvedUpstreamPath   = null!;
        resolvedUpstreamMethod = null!;
        return false;
    }
}
