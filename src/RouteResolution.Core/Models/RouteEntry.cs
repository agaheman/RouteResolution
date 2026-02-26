using System.Diagnostics;

namespace RouteResolution.Core.Models;

/// <summary>
/// Immutable record representing a single route configuration entry.
/// Loaded from the data store by <see cref="RouteResolution.Core.Loading.RouteListLoader"/>
/// and returned as the match payload by <see cref="RouteResolution.Core.Matching.RouteListMatcher"/>.
/// </summary>
[DebuggerDisplay("{Id}_{DownstreamMethod}_{DownstreamPath}_{SegmentCount}_{VariableCount}")]
public sealed record RouteEntry
{
    // ── Identity ───────────────────────────────────────────────────────────────

    /// <summary>Primary key from the database.</summary>
    public long Id { get; init; }

    /// <summary>Logical subsystem name (e.g. "Payments", "Identity", "Catalog").</summary>
    public string Subsystem { get; init; } = null!;

    // ── Downstream (gateway-facing template) ──────────────────────────────────

    /// <summary>Path template the gateway listens on, e.g. "api/orders/{id:guid}".</summary>
    public string DownstreamPath { get; init; } = null!;

    /// <summary>HTTP method the gateway listens on. Always stored UPPER-CASE.</summary>
    public string DownstreamMethod { get; init; } = null!;

    // ── Upstream (target service) ─────────────────────────────────────────────

    /// <summary>
    /// Path forwarded to the upstream service. May contain the same {param} tokens
    /// as <see cref="DownstreamPath"/>; tokens are replaced with matched values at runtime.
    /// </summary>
    public string UpstreamPath { get; init; } = null!;

    /// <summary>HTTP method forwarded upstream. Always stored UPPER-CASE.</summary>
    public string UpstreamMethod { get; init; } = null!;

    // ── Response ──────────────────────────────────────────────────────────────

    /// <summary>Expected response content-type / shape (e.g. "application/json").</summary>
    public string ResponseType { get; init; } = null!;

    // ── Access Control ────────────────────────────────────────────────────────

    /// <summary>FK to an access-policy record. Null → inherit global default.</summary>
    public long? AccessId { get; init; }

    // ── Transformation Pipeline ───────────────────────────────────────────────

    /// <summary>
    /// Optional transformation pipeline configuration. Null → <see cref="TransformationDetail.Empty"/>.
    /// </summary>
    public TransformationDetail? TransformationDetail { get; init; }

    // ── Matching Metadata (pre-computed at load time) ─────────────────────────

    /// <summary>Segment count pre-computed from <see cref="DownstreamPath"/>.</summary>
    public int SegmentCount { get; init; }

    /// <summary>Route-parameter count pre-computed from <see cref="DownstreamPath"/>. 0 = exact route.</summary>
    public int VariableCount { get; init; }

    // ── Execution ─────────────────────────────────────────────────────────────

    /// <summary>Per-route upstream timeout in seconds. 0 → global default.</summary>
    public int TimeOutSeconds { get; init; }

    /// <summary>FK to the originating subsystem-route record (for auditing / change tracking).</summary>
    public long SubsystemRouteId { get; init; }
    public string UpstreamBaseAddress { get; set; } = null!;
}
