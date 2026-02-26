using RouteResolution.Core.Models;

namespace RouteResolution.Core.Tests.Builders;

/// <summary>
/// Fluent test-data builder for <see cref="RouteEntry"/>.
/// Follows the Object Mother + Builder pattern so tests read like specifications.
/// </summary>
public sealed class RouteEntryBuilder
{
    private long   _id              = 1;
    private string _subsystem       = "Payments";
    private string _downstreamPath  = "api/payments/orders";
    private string _downstreamMethod = "GET";
    private string _upstreamPath    = "api/payments/orders";
    private string _upstreamMethod  = "GET";
    private string _responseType    = "application/json";
    private long?  _accessId        = null;
    private int    _timeOutSeconds  = 0;
    private long   _subsystemRouteId = 1;
    private TransformationDetail? _transformationDetail;

    public static RouteEntryBuilder New() => new();

    public RouteEntryBuilder WithId(long id)                          { _id = id; return this; }
    public RouteEntryBuilder WithSubsystem(string subsystem)          { _subsystem = subsystem; return this; }
    public RouteEntryBuilder WithDownstreamPath(string path)          { _downstreamPath = path; return this; }
    public RouteEntryBuilder WithDownstreamMethod(string method)      { _downstreamMethod = method.ToUpperInvariant(); return this; }
    public RouteEntryBuilder WithUpstreamPath(string path)            { _upstreamPath = path; return this; }
    public RouteEntryBuilder WithUpstreamMethod(string method)        { _upstreamMethod = method.ToUpperInvariant(); return this; }
    public RouteEntryBuilder WithResponseType(string type)            { _responseType = type; return this; }
    public RouteEntryBuilder WithAccessId(long? accessId)             { _accessId = accessId; return this; }
    public RouteEntryBuilder WithTimeOutSeconds(int seconds)          { _timeOutSeconds = seconds; return this; }
    public RouteEntryBuilder WithSubsystemRouteId(long id)            { _subsystemRouteId = id; return this; }
    public RouteEntryBuilder WithTransformation(TransformationDetail d) { _transformationDetail = d; return this; }

    /// <summary>Convenience: sets both downstream and upstream to the same path + method.</summary>
    public RouteEntryBuilder AsExact(string path, string method = "GET")
    {
        _downstreamPath   = path.TrimStart('/');
        _downstreamMethod = method.ToUpperInvariant();
        _upstreamPath     = path.TrimStart('/');
        _upstreamMethod   = method.ToUpperInvariant();
        return this;
    }

    /// <summary>Convenience: sets up a parameterized downstream path.</summary>
    public RouteEntryBuilder AsParameterized(
        string downstreamPath,
        string upstreamPath,
        string method = "GET")
    {
        _downstreamPath   = downstreamPath.TrimStart('/');
        _downstreamMethod = method.ToUpperInvariant();
        _upstreamPath     = upstreamPath.TrimStart('/');
        _upstreamMethod   = method.ToUpperInvariant();
        return this;
    }

    public RouteEntry Build()
    {
        var normalizedPath = _downstreamPath.TrimStart('/');
        var segments       = normalizedPath.Split('/', StringSplitOptions.RemoveEmptyEntries);
        var variableCount  = segments.Count(s => s.StartsWith('{') && s.EndsWith('}'));

        return new RouteEntry
        {
            Id                    = _id,
            Subsystem             = _subsystem,
            DownstreamPath        = normalizedPath,
            DownstreamMethod      = _downstreamMethod,
            UpstreamPath          = _upstreamPath.TrimStart('/'),
            UpstreamMethod        = _upstreamMethod,
            ResponseType          = _responseType,
            AccessId              = _accessId,
            SegmentCount          = segments.Length,
            VariableCount         = variableCount,
            TimeOutSeconds        = _timeOutSeconds,
            SubsystemRouteId      = _subsystemRouteId,
            TransformationDetail  = _transformationDetail
        };
    }

    /// <summary>Build a list of entries for bulk-snapshot tests.</summary>
    public static IReadOnlyList<RouteEntry> BuildMany(params RouteEntryBuilder[] builders)
        => builders.Select(b => b.Build()).ToList().AsReadOnly();
}
