using System.Diagnostics;

namespace RouteResolution.Persistence.PostgreSql;

/// <summary>
/// OpenTelemetry <see cref="ActivitySource"/> for the PostgreSQL persistence layer.
/// </summary>
public static class RouteRepositoryActivitySource
{
    /// <summary>Activity source name for the persistence layer.</summary>
    public const string Name = "RouteResolution.Persistence.PostgreSql";

    /// <summary>Shared activity source instance.</summary>
    public static readonly ActivitySource Source = new(
        Name,
        typeof(RouteRepositoryActivitySource).Assembly.GetName().Version?.ToString() ?? "1.0.0");
}
