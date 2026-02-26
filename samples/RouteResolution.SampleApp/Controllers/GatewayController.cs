using Microsoft.AspNetCore.Mvc;
using RouteResolution.Core.Abstractions;
using RouteResolution.Core.Models;

namespace RouteResolution.SampleApp.Controllers;

/// <summary>
/// Simulates an API gateway endpoint that forwards requests to upstream services
/// based on the resolved <see cref="RouteContext"/>.
///
/// This is the primary demonstration of how the library is used end-to-end:
/// the middleware resolves the route; this controller reads the result from
/// <see cref="IRouteContextAccessor"/> and acts on it.
///
/// Catches all /gateway/** paths and simulates forwarding logic.
/// </summary>
[ApiController]
[Route("gateway")]
public sealed class GatewayController : ControllerBase
{
    private readonly IRouteContextAccessor _accessor;
    private readonly ILogger<GatewayController> _logger;

    public GatewayController(IRouteContextAccessor accessor, ILogger<GatewayController> logger)
    {
        _accessor = accessor;
        _logger   = logger;
    }

    /// <summary>
    /// Simulated gateway: resolves the route from context and returns what
    /// WOULD be forwarded to the upstream service (without actually making an HTTP call).
    /// </summary>
    [HttpGet("{**path}")]
    [HttpPost("{**path}")]
    [HttpPut("{**path}")]
    [HttpDelete("{**path}")]
    [ProducesResponseType(typeof(GatewayForwardDto), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(GatewayErrorDto), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(GatewayErrorDto), StatusCodes.Status503ServiceUnavailable)]
    public IActionResult Forward()
    {
        var ctx = _accessor.RouteContext;

        // Middleware guarantees ctx is never null — but guard defensively
        if (ctx is null)
        {
            return StatusCode(StatusCodes.Status503ServiceUnavailable,
                new GatewayErrorDto("Route context unavailable", "CONTEXT_NULL"));
        }

        if (!ctx.IsRouteMatched)
        {
            _logger.LogWarning("No route matched: {Method} {Path}", ctx.IncomingMethod, ctx.IncomingPath);
            return NotFound(new GatewayErrorDto(
                $"No upstream route found for {ctx.IncomingMethod} {ctx.IncomingPath}",
                "ROUTE_NOT_FOUND"));
        }

        var route = ctx.MatchedRoute!;

        _logger.LogInformation(
            "Gateway forwarding {Method} {Path} → {UpstreamMethod} {UpstreamPath} (RouteId={RouteId})",
            ctx.IncomingMethod, ctx.IncomingPath,
            ctx.ResolvedUpstreamMethod, ctx.ResolvedUpstreamPath,
            route.Id);

        // In a real gateway: use IHttpClientFactory to call ctx.ResolvedUpstreamPath
        return Ok(new GatewayForwardDto(
            IncomingMethod:        ctx.IncomingMethod,
            IncomingPath:          ctx.IncomingPath,
            ResolvedUpstreamMethod:ctx.ResolvedUpstreamMethod!,
            ResolvedUpstreamPath:  ctx.ResolvedUpstreamPath!,
            RouteId:               route.Id,
            Subsystem:             route.Subsystem,
            ResponseType:          route.ResponseType,
            TimeOutSeconds:        route.TimeOutSeconds,
            HasTransformation:     route.TransformationDetail is not null,
            ResolvedAt:            ctx.ResolvedAt,
            Note:                  "Simulated — no actual HTTP call made in sample app"));
    }
}

public sealed record GatewayForwardDto(
    string         IncomingMethod,
    string         IncomingPath,
    string         ResolvedUpstreamMethod,
    string         ResolvedUpstreamPath,
    long           RouteId,
    string         Subsystem,
    string         ResponseType,
    int            TimeOutSeconds,
    bool           HasTransformation,
    DateTimeOffset ResolvedAt,
    string         Note);

public sealed record GatewayErrorDto(string Message, string Code);
