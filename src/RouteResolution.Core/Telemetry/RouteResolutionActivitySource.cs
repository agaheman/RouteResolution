using System.Diagnostics;
using System.Diagnostics.Metrics;

namespace RouteResolution.Core.Telemetry;

/// <summary>
/// Central OpenTelemetry instrumentation entry-points for the RouteResolution library.
///
/// <para>
/// <b>ActivitySource</b> — used for distributed tracing spans.
/// All activities created by this library use the source name <c>RouteResolution</c>.
/// </para>
/// <para>
/// <b>Meter</b> — used for application metrics (counters, histograms).
/// Meter name: <c>RouteResolution</c>.
/// </para>
/// </summary>
public static class RouteResolutionActivitySource
{
    /// <summary>Library name used for the ActivitySource and Meter.</summary>
    public const string Name    = "RouteResolution";

    /// <summary>Library version sourced from the assembly.</summary>
    public static readonly string Version =
        typeof(RouteResolutionActivitySource).Assembly.GetName().Version?.ToString() ?? "1.0.0";

    /// <summary>
    /// The shared <see cref="ActivitySource"/> for all route-resolution tracing spans.
    /// Consumer must call <c>AddSource(RouteResolutionActivitySource.Name)</c> when configuring OTEL.
    /// </summary>
    public static readonly ActivitySource Source = new(Name, Version);

    /// <summary>
    /// Shared <see cref="Meter"/> for route-resolution metrics.
    /// Consumer must call <c>AddMeter(RouteResolutionActivitySource.Name)</c> when configuring OTEL.
    /// </summary>
    public static readonly Meter Meter = new(Name, Version);

    // ── Instruments ────────────────────────────────────────────────────────────

    /// <summary>
    /// Counter incremented once per route-match attempt.
    /// Tags: <c>match.outcome</c> (found | not_found | not_initialized | error),
    ///       <c>match.tier</c> (exact | simple | complex | none).
    /// </summary>
    public static readonly Counter<long> MatchCounter =
        Meter.CreateCounter<long>(
            name:        "route_resolution.match.total",
            unit:        "{requests}",
            description: "Total number of route match attempts.");

    /// <summary>
    /// Histogram recording match duration in milliseconds.
    /// Tags: <c>match.outcome</c>.
    /// </summary>
    public static readonly Histogram<double> MatchDuration =
        Meter.CreateHistogram<double>(
            name:        "route_resolution.match.duration_ms",
            unit:        "ms",
            description: "Duration of a single route-match call in milliseconds.");

    /// <summary>
    /// Gauge-like UpDownCounter tracking the total number of routes in the current snapshot.
    /// Updated once per snapshot swap.
    /// </summary>
    public static readonly UpDownCounter<int> SnapshotRouteCount =
        Meter.CreateUpDownCounter<int>(
            name:        "route_resolution.snapshot.route_count",
            unit:        "{routes}",
            description: "Number of routes currently in the active snapshot.");
}
