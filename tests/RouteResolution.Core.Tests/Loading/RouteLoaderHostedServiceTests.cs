using FluentAssertions;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using NSubstitute;
using RouteResolution.Core.Abstractions;
using RouteResolution.Core.Loading;
using RouteResolution.Core.Models;
using Xunit;

namespace RouteResolution.Core.Tests.Loading;

public sealed class RouteLoaderHostedServiceTests
{
    private static RouteLoaderHostedService CreateService(
        IRouteListLoader loader,
        bool throwOnFailure = true)
    {
        var options = Options.Create(new RouteResolutionOptions
        {
            ThrowOnStartupLoadFailure = throwOnFailure
        });

        return new RouteLoaderHostedService(
            loader,
            options,
            NullLogger<RouteLoaderHostedService>.Instance);
    }

    [Fact]
    public async Task StartAsync_CallsLoaderLoadAsync()
    {
        var loader = Substitute.For<IRouteListLoader>();
        loader.CurrentSnapshot.Returns(CreateSnapshotWithCount(3));

        var service = CreateService(loader);
        await service.StartAsync(CancellationToken.None);

        await loader.Received(1).LoadAsync(Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task StartAsync_WhenSnapshotEmptyAndThrowEnabled_ThrowsStartupException()
    {
        var loader = Substitute.For<IRouteListLoader>();
        loader.CurrentSnapshot.Returns(RouteSnapshot.Empty);

        var service = CreateService(loader, throwOnFailure: true);

        var act = () => service.StartAsync(CancellationToken.None);

        await act.Should().ThrowAsync<RouteLoadStartupException>();
    }

    [Fact]
    public async Task StartAsync_WhenSnapshotEmptyAndThrowDisabled_DoesNotThrow()
    {
        var loader = Substitute.For<IRouteListLoader>();
        loader.CurrentSnapshot.Returns(RouteSnapshot.Empty);

        var service = CreateService(loader, throwOnFailure: false);

        var act = () => service.StartAsync(CancellationToken.None);

        await act.Should().NotThrowAsync();
    }

    [Fact]
    public async Task StartAsync_WhenLoaderThrowsAndThrowEnabled_WrapsInStartupException()
    {
        var loader = Substitute.For<IRouteListLoader>();
        loader.LoadAsync(Arg.Any<CancellationToken>())
              .Returns(Task.FromException(new InvalidOperationException("DB unavailable")));
        loader.CurrentSnapshot.Returns(RouteSnapshot.Empty);

        var service = CreateService(loader, throwOnFailure: true);

        var act = () => service.StartAsync(CancellationToken.None);

        var assertion = await act.Should().ThrowAsync<RouteLoadStartupException>();
        assertion.WithInnerException<InvalidOperationException>();
    }

    [Fact]
    public async Task StopAsync_AlwaysCompletesSuccessfully()
    {
        var loader  = Substitute.For<IRouteListLoader>();
        loader.CurrentSnapshot.Returns(CreateSnapshotWithCount(1));

        var service = CreateService(loader);
        var act     = () => service.StopAsync(CancellationToken.None);

        await act.Should().NotThrowAsync();
    }

    [Fact]
    public void Constructor_NullLoader_Throws()
    {
        var act = () => new RouteLoaderHostedService(
            null!,
            Options.Create(new RouteResolutionOptions()),
            NullLogger<RouteLoaderHostedService>.Instance);

        act.Should().Throw<ArgumentNullException>().WithParameterName("loader");
    }

    // ── Helpers ────────────────────────────────────────────────────────────────

    private static RouteSnapshot CreateSnapshotWithCount(int _)
    {
        // Return a non-empty snapshot by building with a real route
        var routes = new[]
        {
            new RouteEntry
            {
                Id = 1, Subsystem = "Test",
                DownstreamPath = "api/test", DownstreamMethod = "GET",
                UpstreamPath = "svc/test",   UpstreamMethod = "GET",
                ResponseType = "application/json",
                SegmentCount = 2, VariableCount = 0
            }
        };

        return RouteResolution.Core.Matching.RouteSnapshotBuilder.Build(routes);
    }
}
