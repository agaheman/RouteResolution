using System.Diagnostics;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using OpenTelemetry.Trace;
using RouteResolution.Core.Abstractions;
using RouteResolution.Core.Matching;
using RouteResolution.Core.Models;
using RouteResolution.Core.Telemetry;

namespace RouteResolution.Core.Loading;

/// <summary>
/// Singleton that manages the complete route snapshot lifecycle.
///
/// Responsibilities (SRP):
/// <list type="number">
///   <item>Fetch route entries from <see cref="IRouteRepository"/> (or <see cref="IMemoryCache"/>).</item>
///   <item>Cache the raw list so transient DB failures do not affect live traffic.</item>
///   <item>Build an immutable <see cref="RouteSnapshot"/> via <see cref="RouteSnapshotBuilder"/>.</item>
///   <item>Publish the snapshot atomically so readers are never blocked.</item>
/// </list>
///
/// Thread-safety:
/// <code>
/// Writers (Load/Reload):                      Readers (Match — hot path):
/// 1. Acquire SemaphoreSlim(1,1)               1. volatile-read _snapshot ref  ← ZERO LOCK
/// 2. Fetch from DB / cache                    2. Tier dispatch
/// 3. Build NEW RouteSnapshot (immutable)      3. Return RouteMatchResult
/// 4. Interlocked.Exchange(_snapshot, new)     ← single atomic pointer write
/// 5. Release semaphore
/// </code>
/// </summary>
public sealed class RouteListLoader : IRouteListLoader
{
    private const string CacheKey = "RouteResolution:AllRoutes";

    private readonly IRouteRepository _repository;
    private readonly IMemoryCache _cache;
    private readonly RouteResolutionOptions _options;
    private readonly ILogger<RouteListLoader> _logger;

    // volatile: write is immediately visible across all CPU cores without a full lock on the read side.
    private volatile RouteSnapshot _snapshot = RouteSnapshot.Empty;

    // Protects the write path — one writer at a time.
    private readonly SemaphoreSlim _writeLock = new(1, 1);

    /// <summary>
    /// Initialises the loader with required dependencies.
    /// </summary>
    /// <param name="repository">Data source for route entries.</param>
    /// <param name="cache">In-memory cache for raw route lists.</param>
    /// <param name="options">Bound library options.</param>
    /// <param name="logger">Structured logger.</param>
    public RouteListLoader(
        IRouteRepository repository,
        IMemoryCache cache,
        IOptions<RouteResolutionOptions> options,
        ILogger<RouteListLoader> logger)
    {
        _repository = repository ?? throw new ArgumentNullException(nameof(repository));
        _cache      = cache      ?? throw new ArgumentNullException(nameof(cache));
        _options    = options?.Value ?? throw new ArgumentNullException(nameof(options));
        _logger     = logger     ?? throw new ArgumentNullException(nameof(logger));
    }

    /// <inheritdoc/>
    public RouteSnapshot CurrentSnapshot => _snapshot;

    /// <inheritdoc/>
    public async Task LoadAsync(CancellationToken ct = default)
    {
        if (!_snapshot.IsEmpty)
        {
            _logger.LogDebug("Routes already loaded — initial load skipped");
            return;
        }

        await BuildAndSwapAsync(forceBypassCache: false, ct);
    }

    /// <inheritdoc/>
    public async Task ReloadAsync(CancellationToken ct = default)
    {
        _logger.LogInformation("Hot-reload requested — forcing repository re-fetch");
        await BuildAndSwapAsync(forceBypassCache: true, ct);
    }

    // ── Core logic ─────────────────────────────────────────────────────────────

    private async Task BuildAndSwapAsync(bool forceBypassCache, CancellationToken ct)
    {
        using var activity = RouteResolutionActivitySource.Source.StartActivity(
            "RouteListLoader.BuildAndSwap",
            ActivityKind.Internal);

        activity?.SetTag("route_resolution.force_bypass_cache", forceBypassCache);

        if (!await _writeLock.WaitAsync(_options.ReloadLockTimeout, ct))
        {
            _logger.LogWarning(
                "Timeout waiting for route-loader write lock after {Timeout}. " +
                "Another reload is still in progress — reload skipped",
                _options.ReloadLockTimeout);
            activity?.SetStatus(ActivityStatusCode.Error, "Write lock timeout");
            return;
        }

        var sw = Stopwatch.StartNew();
        try
        {
            var routes = await FetchRoutesAsync(forceBypassCache, ct);

            if (routes.Count == 0)
            {
                _logger.LogWarning(
                    "Repository returned zero routes — snapshot NOT swapped. " +
                    "Existing snapshot with {ExistingRouteCount} routes retained",
                    _snapshot.TotalRouteCount);
                activity?.SetStatus(ActivityStatusCode.Error, "Empty route list");
                return;
            }

            var newSnapshot = RouteSnapshotBuilder.Build(routes);

            _logger.LogInformation(
            "Snapshot built — Exact={Exact}, SimpleBuckets={SimpleBuckets}, SimpleRoutes={SimpleRoutes}, ComplexBuckets={ComplexBuckets}, ComplexRoutes={ComplexRoutes}, Total={Total}",
            newSnapshot.ExactRoutes.Count,
            newSnapshot.SimpleRoutes.Count,                        // bucket keys
            newSnapshot.SimpleRoutes.Values.Sum(l => l.Count),     // actual routes
            newSnapshot.ComplexRoutes.Count,
            newSnapshot.ComplexRoutes.Values.Sum(l => l.Count),
            newSnapshot.TotalRouteCount);

            // Atomic swap — in-flight readers finish against the old snapshot unaffected.
            Interlocked.Exchange(ref _snapshot, newSnapshot);

            sw.Stop();
            _logger.LogInformation(
                "Route snapshot swapped. " +
                "Total={RouteCount} Exact={ExactCount} Simple={SimpleCount} Complex={ComplexCount} " +
                "BuiltAt={SnapshotBuiltAt:u} ElapsedMs={ElapsedMs}",
                newSnapshot.TotalRouteCount,
                newSnapshot.ExactRoutes.Count,
                newSnapshot.SimpleRoutes.Values.Sum(l => l.Count),
                newSnapshot.ComplexRoutes.Values.Sum(l => l.Count),
                newSnapshot.BuiltAt,
                sw.ElapsedMilliseconds);

            activity?.SetTag("route_resolution.total_routes",   newSnapshot.TotalRouteCount);
            activity?.SetTag("route_resolution.exact_routes",   newSnapshot.ExactRoutes.Count);
            activity?.SetTag("route_resolution.elapsed_ms",     sw.ElapsedMilliseconds);
        }
        catch (Exception ex)
        {
            sw.Stop();
            _logger.LogError(ex,
                "Failed to build route snapshot after {ElapsedMs}ms — " +
                "existing snapshot retained (TotalRoutes={ExistingRouteCount})",
                sw.ElapsedMilliseconds, _snapshot.TotalRouteCount);
            activity?.SetStatus(ActivityStatusCode.Error, ex.Message);
            activity?.AddException(ex);
            // Do NOT swap — keep serving traffic with the previous snapshot.
        }
        finally
        {
            _writeLock.Release();
        }
    }

    private async Task<IReadOnlyList<RouteEntry>> FetchRoutesAsync(bool forceBypassCache, CancellationToken ct)
    {
        if (forceBypassCache)
            _cache.Remove(CacheKey);

        if (_cache.TryGetValue(CacheKey, out IReadOnlyList<RouteEntry>? cached) && cached is { Count: > 0 })
        {
            _logger.LogDebug(
                "Routes served from IMemoryCache. CachedRouteCount={CachedRouteCount}",
                cached.Count);
            return cached;
        }

        _logger.LogInformation("Cache miss — fetching routes from IRouteRepository");

        try
        {
            using var fetchActivity = RouteResolutionActivitySource.Source.StartActivity(
                "RouteListLoader.FetchFromRepository", ActivityKind.Internal);

            var fresh = await _repository.GetAllActiveRoutesAsync(ct);

            var cacheOptions = new MemoryCacheEntryOptions()
                .SetAbsoluteExpiration(_options.CacheAbsoluteExpiry)
                .SetPriority(CacheItemPriority.High);

            _cache.Set(CacheKey, fresh, cacheOptions);

            _logger.LogInformation(
                "Routes fetched and cached. FreshRouteCount={FreshRouteCount} CacheExpiry={CacheExpiry}",
                fresh.Count, _options.CacheAbsoluteExpiry);

            fetchActivity?.SetTag("route_resolution.fetched_count", fresh.Count);

            return fresh;
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "IRouteRepository.GetAllActiveRoutesAsync failed");

            // Stale-cache fallback: stale data is safer than zero routes.
            if (_cache.TryGetValue(CacheKey, out IReadOnlyList<RouteEntry>? stale) && stale is { Count: > 0 })
            {
                _logger.LogWarning(
                    "Using stale cache as fallback after repository failure. StaleFallbackRouteCount={StaleFallbackCount}",
                    stale.Count);
                return stale;
            }

            return Array.Empty<RouteEntry>();
        }
    }
}
