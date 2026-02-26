using Microsoft.AspNetCore.Mvc;
using RouteResolution.Core.Abstractions;
using CoreRouteContext = RouteResolution.Core.Models.RouteContext;
using RouteResolution.Core.Models;

namespace RouteResolution.SampleApp.Controllers;

/// <summary>
/// Demonstrates how downstream code consumes the resolved
/// <see cref="CoreRouteContext"/> via <see cref="IRouteContextAccessor"/>.
/// </summary>
[ApiController]
[Route("inspect")]
public sealed class RouteInspectorController : ControllerBase
{
    private readonly IRouteContextAccessor _accessor;

    /// <summary>Initialises the controller.</summary>
    public RouteInspectorController(IRouteContextAccessor accessor)
        => _accessor = accessor;

    /// <summary>
    /// Returns the resolved route context for the current request path/method pair.
    /// </summary>
    [HttpGet]
    [ProducesResponseType(typeof(RouteContextDto), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status503ServiceUnavailable)]
    public IActionResult Inspect(
        [FromQuery] string path   = "/api/payments/orders",
        [FromQuery] string method = "GET")
    {
        var ctx = _accessor.RouteContext;

        if (ctx is null)
            return StatusCode(StatusCodes.Status503ServiceUnavailable,
                new { error = "RouteContext not yet populated. Is the middleware registered?" });

        return Ok(RouteContextDto.From(ctx));
    }
}

/// <summary>Response DTO — avoids serialising internal model types directly.</summary>
public sealed record RouteContextDto(
    bool            IsRouteMatched,
    string          IncomingPath,
    string          IncomingMethod,
    string?         ResolvedUpstreamPath,
    string?         ResolvedUpstreamMethod,
    DateTimeOffset  ResolvedAt,
    MatchedRouteDto? MatchedRoute)
{
    /// <summary>Maps from a <see cref="CoreRouteContext"/>.</summary>
    public static RouteContextDto From(CoreRouteContext ctx) => new(
        IsRouteMatched:        ctx.IsRouteMatched,
        IncomingPath:          ctx.IncomingPath,
        IncomingMethod:        ctx.IncomingMethod,
        ResolvedUpstreamPath:  ctx.ResolvedUpstreamPath,
        ResolvedUpstreamMethod:ctx.ResolvedUpstreamMethod,
        ResolvedAt:            ctx.ResolvedAt,
        MatchedRoute:          ctx.MatchedRoute is { } r ? MatchedRouteDto.From(r) : null);
}

/// <summary>DTO wrapper for <see cref="RouteEntry"/>.</summary>
public sealed record MatchedRouteDto(
    long   Id,
    string Subsystem,
    string DownstreamPath,
    string DownstreamMethod,
    string UpstreamPath,
    string UpstreamMethod,
    string ResponseType,
    long?  AccessId,
    int    SegmentCount,
    int    VariableCount,
    int    TimeOutSeconds,
    long   SubsystemRouteId)
{
    /// <summary>Maps from a <see cref="RouteEntry"/>.</summary>
    public static MatchedRouteDto From(RouteEntry r) => new(
        Id:               r.Id,
        Subsystem:        r.Subsystem,
        DownstreamPath:   r.DownstreamPath,
        DownstreamMethod: r.DownstreamMethod,
        UpstreamPath:     r.UpstreamPath,
        UpstreamMethod:   r.UpstreamMethod,
        ResponseType:     r.ResponseType,
        AccessId:         r.AccessId,
        SegmentCount:     r.SegmentCount,
        VariableCount:    r.VariableCount,
        TimeOutSeconds:   r.TimeOutSeconds,
        SubsystemRouteId: r.SubsystemRouteId);
}
