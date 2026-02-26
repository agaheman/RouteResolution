using FluentAssertions;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using NSubstitute;
using NSubstitute.ExceptionExtensions;
using RouteResolution.Core.Abstractions;
using RouteResolution.Core.Loading;
using RouteResolution.Core.Models;
using RouteResolution.Core.Tests.Builders;
using Xunit;

namespace RouteResolution.Core.Tests.Loading;

public sealed class RouteListLoaderTests : IDisposable
{
    private readonly IRouteRepository _repository;
    private readonly IMemoryCache _cache;
    private readonly RouteListLoader _loader;

    private static readonly IReadOnlyList<RouteEntry> SomeRoutes =
        RouteEntryBuilder.BuildMany(
            RouteEntryBuilder.New().WithId(1).AsExact("api/orders", "GET"),
            RouteEntryBuilder.New().WithId(2).AsExact("api/products", "GET"));

    public RouteListLoaderTests()
    {
        _repository = Substitute.For<IRouteRepository>();
        _cache      = new MemoryCache(new MemoryCacheOptions());
        _loader     = CreateLoader();
    }

    public void Dispose() => _cache.Dispose();

    private RouteListLoader CreateLoader(
        RouteResolutionOptions? options = null)
    {
        var opts = Options.Create(options ?? new RouteResolutionOptions
        {
            CacheAbsoluteExpiry      = TimeSpan.FromMinutes(5),
            ReloadLockTimeout        = TimeSpan.FromSeconds(5),
            ThrowOnStartupLoadFailure = true
        });

        return new RouteListLoader(
            _repository,
            _cache,
            opts,
            NullLogger<RouteListLoader>.Instance);
    }

    // ── Initial state ──────────────────────────────────────────────────────────

    [Fact]
    public void CurrentSnapshot_BeforeLoad_IsEmpty()
    {
        _loader.CurrentSnapshot.IsEmpty.Should().BeTrue();
    }

    // ── LoadAsync ──────────────────────────────────────────────────────────────

    [Fact]
    public async Task LoadAsync_FetchesFromRepository_BuildsSnapshot()
    {
        _repository.GetAllActiveRoutesAsync(default).ReturnsForAnyArgs(SomeRoutes);

        await _loader.LoadAsync();

        _loader.CurrentSnapshot.IsEmpty.Should().BeFalse();
        _loader.CurrentSnapshot.TotalRouteCount.Should().Be(SomeRoutes.Count);
    }

    [Fact]
    public async Task LoadAsync_CalledTwice_OnlyFetchesRepositoryOnce()
    {
        _repository.GetAllActiveRoutesAsync(default).ReturnsForAnyArgs(SomeRoutes);

        await _loader.LoadAsync();
        await _loader.LoadAsync(); // second call — snapshot not empty, should skip

        await _repository.Received(1).GetAllActiveRoutesAsync(Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task LoadAsync_RepositoryReturnsEmpty_SnapshotRemainsEmpty()
    {
        _repository.GetAllActiveRoutesAsync(default)
            .ReturnsForAnyArgs(Array.Empty<RouteEntry>());

        await _loader.LoadAsync();

        _loader.CurrentSnapshot.IsEmpty.Should().BeTrue();
    }

    // ── ReloadAsync ────────────────────────────────────────────────────────────

    [Fact]
    public async Task ReloadAsync_BypassesCacheAndRefetchesFromRepository()
    {
        _repository.GetAllActiveRoutesAsync(default).ReturnsForAnyArgs(SomeRoutes);

        await _loader.LoadAsync();   // populates cache
        await _loader.ReloadAsync(); // should bypass cache and hit repo again

        await _repository.Received(2).GetAllActiveRoutesAsync(Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task ReloadAsync_BuildsNewSnapshot_OldOneNotUsed()
    {
        var initialRoutes = RouteEntryBuilder.BuildMany(
            RouteEntryBuilder.New().WithId(1).AsExact("api/v1/orders", "GET"));

        var updatedRoutes = RouteEntryBuilder.BuildMany(
            RouteEntryBuilder.New().WithId(1).AsExact("api/v1/orders", "GET"),
            RouteEntryBuilder.New().WithId(2).AsExact("api/v2/orders", "GET"));

        _repository.GetAllActiveRoutesAsync(default)
            .ReturnsForAnyArgs(initialRoutes, updatedRoutes);

        await _loader.LoadAsync();
        _loader.CurrentSnapshot.TotalRouteCount.Should().Be(1);

        await _loader.ReloadAsync();
        _loader.CurrentSnapshot.TotalRouteCount.Should().Be(2);
    }

    // ── Cache behaviour ────────────────────────────────────────────────────────

    [Fact]
    public async Task LoadAsync_SecondCall_ServesFromCacheWithoutHittingRepository()
    {
        _repository.GetAllActiveRoutesAsync(default).ReturnsForAnyArgs(SomeRoutes);

        await _loader.LoadAsync();

        // Simulate a fresh loader instance sharing the same cache
        var loader2 = CreateLoader();
        _repository.ClearReceivedCalls();

        await loader2.LoadAsync();

        await _repository.DidNotReceiveWithAnyArgs().GetAllActiveRoutesAsync(default);
    }

    // ── DB failure + stale cache fallback ─────────────────────────────────────

    [Fact]
    public async Task ReloadAsync_WhenRepositoryThrows_RetainsExistingSnapshot()
    {
        _repository.GetAllActiveRoutesAsync(default).ReturnsForAnyArgs(SomeRoutes);
        await _loader.LoadAsync();

        var snapshotBeforeReload = _loader.CurrentSnapshot;

        _repository.GetAllActiveRoutesAsync(default)
            .ThrowsForAnyArgs(new InvalidOperationException("DB down"));

        await _loader.ReloadAsync(); // should NOT crash; should retain snapshot

        _loader.CurrentSnapshot.Should().BeSameAs(snapshotBeforeReload,
            "on DB failure the previous snapshot must be retained");
    }

    // ── Constructor guards ─────────────────────────────────────────────────────

    [Fact]
    public void Constructor_NullRepository_Throws()
    {
        var act = () => new RouteListLoader(
            null!, _cache, Options.Create(new RouteResolutionOptions()),
            NullLogger<RouteListLoader>.Instance);

        act.Should().Throw<ArgumentNullException>().WithParameterName("repository");
    }

    [Fact]
    public void Constructor_NullCache_Throws()
    {
        var act = () => new RouteListLoader(
            _repository, null!, Options.Create(new RouteResolutionOptions()),
            NullLogger<RouteListLoader>.Instance);

        act.Should().Throw<ArgumentNullException>().WithParameterName("cache");
    }
}
