using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using NSubstitute;
using RouteResolution.Core.Abstractions;
using RouteResolution.Core.Models;
using RouteResolution.DependencyInjection;

namespace RouteResolution.Integration.Tests.Fixtures;

/// <summary>
/// Builds a real in-memory ASP.NET Core test host with the RouteResolution middleware
/// wired up and a fake <see cref="IRouteRepository"/> seeded with given routes.
///
/// Note: <see cref="RouteEntry"/> objects are built inline — no dependency on
/// RouteResolution.Core.Tests (different assembly) to avoid CS0234.
/// </summary>
public sealed class RouteResolutionTestFixture : IAsyncDisposable
{
    private readonly IHost _host;
    private readonly List<RouteContext?> _capturedContexts = new();

    private RouteResolutionTestFixture(IHost host) => _host = host;

    /// <summary>
    /// Creates and starts a new test fixture seeded with the supplied routes.
    /// </summary>
    public static async Task<RouteResolutionTestFixture> CreateAsync(
        IReadOnlyList<RouteEntry> routes,
        bool throwOnStartupFailure = false)
    {
        var repository = Substitute.For<IRouteRepository>();
        repository.GetAllActiveRoutesAsync(default).ReturnsForAnyArgs(routes);

        var capturedContexts = new List<RouteContext?>();

        var host = await new HostBuilder()
            .ConfigureWebHost(web =>
            {
                web.UseTestServer();
                web.ConfigureServices(services =>
                {
                    services.AddRouteResolution(
                        new ConfigurationBuilder().Build(),
                        opts =>
                        {
                            opts.ThrowOnStartupLoadFailure = throwOnStartupFailure;
                            opts.CacheAbsoluteExpiry       = TimeSpan.FromMinutes(5);
                        });

                    services.AddSingleton<IRouteRepository>(repository);
                });

                web.Configure(app =>
                {
                    app.UseRouteContext();

                    app.Run(async ctx =>
                    {
                        var accessor = ctx.RequestServices.GetRequiredService<IRouteContextAccessor>();
                        capturedContexts.Add(accessor.RouteContext);
                        ctx.Response.StatusCode = StatusCodes.Status200OK;
                        await ctx.Response.WriteAsync("ok");
                    });
                });
            })
            .StartAsync();

        var result = new RouteResolutionTestFixture(host);
        result._capturedContexts.AddRange(capturedContexts);
        return result;
    }

    /// <summary>Sends a GET request and returns the <see cref="RouteContext"/> captured by the terminal middleware.</summary>
    public async Task<RouteContext?> GetAsync(string path)
    {
        _capturedContexts.Clear();
        var client = _host.GetTestServer().CreateClient();
        client.BaseAddress = new Uri("http://localhost");
        await client.GetAsync(path);
        return _capturedContexts.LastOrDefault();
    }

    /// <summary>Sends a request with the given method and returns the captured context.</summary>
    public async Task<RouteContext?> SendAsync(string method, string path)
    {
        _capturedContexts.Clear();
        var client = _host.GetTestServer().CreateClient();
        client.BaseAddress = new Uri("http://localhost");
        await client.SendAsync(new HttpRequestMessage(new HttpMethod(method), path));
        return _capturedContexts.LastOrDefault();
    }

    /// <summary>Exposes the host's service provider for in-test hot-reload calls.</summary>
    public IServiceProvider Services => _host.Services;

    /// <summary>Returns the raw <see cref="TestServer"/>.</summary>
    public TestServer GetTestServer() => _host.GetTestServer();

    /// <inheritdoc/>
    public async ValueTask DisposeAsync()
    {
        await _host.StopAsync();
        _host.Dispose();
    }
}
