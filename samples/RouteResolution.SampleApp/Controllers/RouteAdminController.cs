using Microsoft.AspNetCore.Mvc;
using RouteResolution.Core.Abstractions;
using RouteResolution.Core.Models;

namespace RouteResolution.SampleApp.Controllers;

/// <summary>
/// Management controller for the route snapshot.
/// Demonstrates hot-reload and snapshot diagnostics.
///
/// In production, protect these endpoints with an [Authorize(Policy = "InternalOnly")] attribute.
/// </summary>
[ApiController]
[Route("admin/routes")]
public sealed class RouteAdminController : ControllerBase
{
    private readonly IRouteListLoader _loader;

    public RouteAdminController(IRouteListLoader loader) => _loader = loader;

    /// <summary>Returns current snapshot statistics.</summary>
    [HttpGet("stats")]
    [ProducesResponseType(typeof(SnapshotStatsDto), StatusCodes.Status200OK)]
    public IActionResult GetStats()
    {
        var snap = _loader.CurrentSnapshot;

        return Ok(new SnapshotStatsDto(
            IsEmpty:        snap.IsEmpty,
            TotalRoutes:    snap.TotalRouteCount,
            ExactRoutes:    snap.ExactRoutes.Count,
            SimpleRoutes:   snap.SimpleRoutes.Values.Sum(l => l.Count),
            ComplexRoutes:  snap.ComplexRoutes.Values.Sum(l => l.Count),
            BuiltAt:        snap.BuiltAt));
    }

    /// <summary>
    /// Lists all routes currently in the snapshot — useful for debugging.
    /// </summary>
    [HttpGet]
    [ProducesResponseType(typeof(IEnumerable<MatchedRouteDto>), StatusCodes.Status200OK)]
    public IActionResult ListAll()
    {
        var snap   = _loader.CurrentSnapshot;
        var result = new List<MatchedRouteDto>();

        foreach (var r in snap.ExactRoutes.Values)
            result.Add(MatchedRouteDto.From(r));

        foreach (var bucket in snap.SimpleRoutes.Values)
            foreach (var entry in bucket)
                result.Add(MatchedRouteDto.From(entry.Route));

        foreach (var bucket in snap.ComplexRoutes.Values)
            foreach (var r in bucket)
                result.Add(MatchedRouteDto.From(r));

        return Ok(result.OrderBy(r => r.Id));
    }

    /// <summary>
    /// Triggers a hot reload — re-fetches all routes from the repository and swaps
    /// the snapshot atomically without blocking in-flight requests.
    /// </summary>
    [HttpPost("reload")]
    [ProducesResponseType(typeof(SnapshotStatsDto), StatusCodes.Status200OK)]
    public async Task<IActionResult> Reload(CancellationToken ct)
    {
        await _loader.ReloadAsync(ct);

        var snap = _loader.CurrentSnapshot;
        return Ok(new SnapshotStatsDto(
            IsEmpty:       snap.IsEmpty,
            TotalRoutes:   snap.TotalRouteCount,
            ExactRoutes:   snap.ExactRoutes.Count,
            SimpleRoutes:  snap.SimpleRoutes.Values.Sum(l => l.Count),
            ComplexRoutes: snap.ComplexRoutes.Values.Sum(l => l.Count),
            BuiltAt:       snap.BuiltAt));
    }
}

public sealed record SnapshotStatsDto(
    bool           IsEmpty,
    int            TotalRoutes,
    int            ExactRoutes,
    int            SimpleRoutes,
    int            ComplexRoutes,
    DateTimeOffset BuiltAt);
