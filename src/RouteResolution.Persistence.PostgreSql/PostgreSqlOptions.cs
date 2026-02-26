using System.ComponentModel.DataAnnotations;

namespace RouteResolution.Persistence.PostgreSql;

/// <summary>
/// Configuration options for the PostgreSQL route repository.
/// Bind from <c>appsettings.json</c> under the section <c>"RouteResolution:PostgreSql"</c>.
/// </summary>
public sealed class PostgreSqlOptions
{
    /// <summary>Configuration section name.</summary>
    public const string SectionName = "RouteResolution:PostgreSql";

    /// <summary>
    /// Full Npgsql connection string.
    /// Example: <c>Host=localhost;Database=gateway;Username=app;Password=secret;</c>
    /// </summary>
    [Required(AllowEmptyStrings = false, ErrorMessage = "RouteResolution:PostgreSql:ConnectionString is required.")]
    public string ConnectionString { get; set; } = string.Empty;

    /// <summary>
    /// Database schema containing the route_configurations table.
    /// Defaults to <c>public</c>.
    /// </summary>
    public string SchemaName { get; set; } = "public";

    /// <summary>
    /// Table name for route configurations.
    /// Defaults to <c>route_configurations</c>.
    /// </summary>
    public string TableName { get; set; } = "route_configurations";

    /// <summary>
    /// Command timeout in seconds for the route query.
    /// Default: 30 seconds.
    /// </summary>
    [Range(5, 300)]
    public int CommandTimeoutSeconds { get; set; } = 30;
}
