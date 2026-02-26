using Microsoft.AspNetCore.Mvc;
using RouteResolution.Core.Abstractions;
using RouteResolution.Core.Models;

namespace RouteResolution.SampleApp.Controllers;

/// <summary>
/// Interactive controller for directly invoking <see cref="IRouteListMatcher"/>
/// with any path + method combination — great for testing and debugging.
/// </summary>
[ApiController]
[Route("match")]
public sealed class RouteMatcherController : ControllerBase
{
    private readonly IRouteListMatcher _matcher;

    public RouteMatcherController(IRouteListMatcher matcher) => _matcher = matcher;

    /// <summary>
    /// Directly matches the given path and method against the current route snapshot.
    /// Returns full match details or a descriptive error.
    /// </summary>
    /// <param name="path">e.g. /api/payments/orders/3fa85f64-5717-4562-b3fc-2c963f66afa6</param>
    /// <param name="method">e.g. GET, POST, PUT, DELETE</param>
    [HttpGet]
    [ProducesResponseType(typeof(MatchResultDto), StatusCodes.Status200OK)]
    public IActionResult Match(
        [FromQuery] string path   = "/api/payments/orders",
        [FromQuery] string method = "GET")
    {
        var result = _matcher.Match(path, method);

        var dto = result switch
        {
            RouteMatchResult.Found f => new MatchResultDto(
                Outcome:               "Found",
                Path:                  path,
                Method:                method,
                ResolvedUpstreamPath:  f.ResolvedUpstreamPath,
                ResolvedUpstreamMethod:f.ResolvedUpstreamMethod,
                RouteId:               f.Route.Id,
                Subsystem:             f.Route.Subsystem,
                DownstreamPath:        f.Route.DownstreamPath,
                UpstreamPath:          f.Route.UpstreamPath,
                SegmentCount:          f.Route.SegmentCount,
                VariableCount:         f.Route.VariableCount,
                MatchTier:             GetTier(f.Route),
                Error:                 null),

            RouteMatchResult.NotFound nf => new MatchResultDto(
                Outcome:               "NotFound",
                Path:                  nf.Path,
                Method:                nf.Method,
                ResolvedUpstreamPath:  null,
                ResolvedUpstreamMethod:null,
                RouteId:               null,
                Subsystem:             null,
                DownstreamPath:        null,
                UpstreamPath:          null,
                SegmentCount:          null,
                VariableCount:         null,
                MatchTier:             null,
                Error:                 "No route found for this path/method combination"),

            RouteMatchResult.NotInitialized => new MatchResultDto(
                Outcome:               "NotInitialized",
                Path:                  path,
                Method:                method,
                ResolvedUpstreamPath:  null,
                ResolvedUpstreamMethod:null,
                RouteId:               null,
                Subsystem:             null,
                DownstreamPath:        null,
                UpstreamPath:          null,
                SegmentCount:          null,
                VariableCount:         null,
                MatchTier:             null,
                Error:                 "Route table not yet loaded — retry in a moment"),

            RouteMatchResult.Error e => new MatchResultDto(
                Outcome:               "Error",
                Path:                  path,
                Method:                method,
                ResolvedUpstreamPath:  null,
                ResolvedUpstreamMethod:null,
                RouteId:               null,
                Subsystem:             null,
                DownstreamPath:        null,
                UpstreamPath:          null,
                SegmentCount:          null,
                VariableCount:         null,
                MatchTier:             null,
                Error:                 e.Message),

            _ => throw new InvalidOperationException("Unknown RouteMatchResult type")
        };

        return Ok(dto);
    }

    private static string GetTier(RouteEntry route)
    {
        if (route.VariableCount == 0) return "Tier1-Exact";
        var path = route.DownstreamPath;
        if (path.Contains('?') || path.Contains('*') ||
            path.Split('/').Any(s => s.StartsWith('{') && s.TrimStart('{').TrimEnd('}').Count(c => c == ':') > 1))
            return "Tier3-Complex";
        return "Tier2-SimpleParameterized";
    }
}

public sealed record MatchResultDto(
    string  Outcome,
    string  Path,
    string  Method,
    string? ResolvedUpstreamPath,
    string? ResolvedUpstreamMethod,
    long?   RouteId,
    string? Subsystem,
    string? DownstreamPath,
    string? UpstreamPath,
    int?    SegmentCount,
    int?    VariableCount,
    string? MatchTier,
    string? Error);
