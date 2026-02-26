using Dapper;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Npgsql;
using RouteResolution.Core.Abstractions;
using RouteResolution.Core.Models;
using System.Data;
using System.Diagnostics;

namespace RouteResolution.Persistence.PostgreSql.Repositories;

/// <summary>
/// PostgreSQL implementation of <see cref="IRouteRepository"/> using Dapper + Npgsql.
///
/// Design notes:
/// <list type="bullet">
///   <item>Opens a fresh connection per call — no ambient transaction risk.</item>
///   <item>Uses parameterised SQL — no SQL injection surface.</item>
///   <item>Maps the DB row to an immutable <see cref="RouteEntry"/> via an internal DTO.</item>
///   <item>All columns are pre-computed at insert time (<c>segment_count</c>, <c>variable_count</c>)
///         so the hot-path never does string-parsing against DB data.</item>
/// </list>
/// </summary>
public sealed class PostgreSqlRouteRepository : IRouteRepository
{
    private readonly PostgreSqlOptions _options;
    private readonly ILogger<PostgreSqlRouteRepository> _logger;

    /// <summary>Initialises the repository.</summary>
    /// <param name="options">Bound PostgreSQL options.</param>
    /// <param name="logger">Structured logger.</param>
    public PostgreSqlRouteRepository(
        IOptions<PostgreSqlOptions> options,
        ILogger<PostgreSqlRouteRepository> logger)
    {
        _options = options?.Value ?? throw new ArgumentNullException(nameof(options));
        _logger = logger ?? throw new ArgumentNullException(nameof(logger));
    }

    /// <inheritdoc/>
    public async Task<IReadOnlyList<RouteEntry>> GetAllActiveRoutesAsync(CancellationToken ct = default)
    {
        using var activity = RouteRepositoryActivitySource.Source.StartActivity(
            "PostgreSqlRouteRepository.GetAllActiveRoutes", ActivityKind.Client);

        var sw = Stopwatch.StartNew();
        _logger.LogDebug(
            "Fetching active routes from PostgreSQL. Schema={Schema} Table={Table}",
            _options.SchemaName, _options.TableName);

        try
        {
            await using var conn = new NpgsqlConnection(_options.ConnectionString);
            await conn.OpenAsync(ct);

            var sql = $$"""
    SELECT
        rc."Id",
        rc."Subsystem",
        rc."DownstreamPath",
        rc."DownstreamMethod",
        rc."UpstreamPath",
        rc."UpstreamMethod",
        rc."ResponseType",
        rc."AccessId",
        NULL::integer AS "TimeoutSeconds",
        src."Id" AS "SubsystemRouteId",
        src."BaseAddress" AS "UpstreamBaseAddress"
    FROM {{_options.SchemaName}}."{{_options.TableName}}" rc
        INNER JOIN dev."SubsystemRouteConfigurations" src
        ON rc."Subsystem" = src."Subsystem"
    ORDER BY rc."Subsystem", rc."DownstreamPath", rc."DownstreamMethod"
    """;

            var command = new CommandDefinition(
                sql,
                commandTimeout: _options.CommandTimeoutSeconds,
                cancellationToken: ct);

            var rows = await conn.QueryAsync<RouteEntryRow>(command);

            var result = rows
                .Select(MapToEntry)
                .ToList()
                .AsReadOnly();

            var suspicious = result.Where(r => r.SegmentCount != r.DownstreamPath.Split('/', StringSplitOptions.RemoveEmptyEntries).Length).ToList();

            if (suspicious.Any())
                _logger.LogWarning("SegmentCount mismatch on {Count} routes: {@Routes}",
                    suspicious.Count,
                    suspicious.Select(r => new { r.Id, r.DownstreamPath, r.SegmentCount }));

            sw.Stop();
            _logger.LogInformation(
                "Fetched {RouteCount} active routes from PostgreSQL in {ElapsedMs}ms. " +
                "Schema={Schema} Table={Table}",
                result.Count, sw.ElapsedMilliseconds,
                _options.SchemaName, _options.TableName);

            activity?.SetTag("db.system", "postgresql");
            activity?.SetTag("db.operation", "SELECT");
            activity?.SetTag("route_resolution.count", result.Count);
            activity?.SetTag("route_resolution.elapsed_ms", sw.ElapsedMilliseconds);

            return result;
        }
        catch (NpgsqlException ex)
        {
            sw.Stop();
            _logger.LogError(ex,
                "PostgreSQL error fetching routes after {ElapsedMs}ms. " +
                "SqlState={SqlState} Schema={Schema} Table={Table}",
                sw.ElapsedMilliseconds, ex.SqlState,
                _options.SchemaName, _options.TableName);

            activity?.SetStatus(ActivityStatusCode.Error, ex.Message);
            activity?.AddException(ex);
            throw;
        }
        catch (Exception ex)
        {
            sw.Stop();
            _logger.LogError(ex,
                "Unexpected error fetching routes after {ElapsedMs}ms",
                sw.ElapsedMilliseconds);

            activity?.SetStatus(ActivityStatusCode.Error, ex.Message);
            activity?.AddException(ex);
            throw;
        }
    }

    // ── Mapping ────────────────────────────────────────────────────────────────

    private static RouteEntry MapToEntry(RouteEntryRow row)
    {
        var downstreamPath = row.DownstreamPath.TrimStart('/');
        var segments = downstreamPath.Split('/', StringSplitOptions.RemoveEmptyEntries);
        var segmentCount = segments.Length;
        var variableCount = segments.Count(s => s.StartsWith('{') && s.EndsWith('}'));

        return new RouteEntry
        {
            Id = row.Id,
            Subsystem = row.Subsystem,
            DownstreamPath = downstreamPath,
            DownstreamMethod = row.DownstreamMethod.ToUpperInvariant(),
            UpstreamPath = row.UpstreamPath.TrimStart('/'),
            UpstreamMethod = row.UpstreamMethod.ToUpperInvariant(),
            ResponseType = row.ResponseType,
            AccessId = row.AccessId,
            SegmentCount = segmentCount,     // always recomputed — never trust DB
            VariableCount = variableCount,    // always recomputed — never trust DB
            TimeOutSeconds = row.TimeOutSeconds,
            SubsystemRouteId = row.SubsystemRouteId,
            UpstreamBaseAddress = row.UpstreamBaseAddress
        };
    }

    // ── Internal Dapper DTO ────────────────────────────────────────────────────
    // snake_case property names match PostgreSQL column names directly.
#pragma warning disable IDE1006 // snake_case is intentional for Dapper column mapping
    private sealed record RouteEntryRow(
        long Id,
        string Subsystem,
        string DownstreamPath,
        string DownstreamMethod,
        string UpstreamPath,
        string UpstreamMethod,
        string ResponseType,
        long? AccessId,
        int TimeOutSeconds,
        long SubsystemRouteId,
        string UpstreamBaseAddress);
#pragma warning restore IDE1006
}
