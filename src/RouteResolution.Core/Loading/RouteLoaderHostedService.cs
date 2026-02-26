using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using RouteResolution.Core.Abstractions;

namespace RouteResolution.Core.Loading;

/// <summary>
/// <see cref="IHostedService"/> that triggers the initial route load during application startup,
/// before Kestrel begins accepting HTTP requests.
///
/// Design:
/// <list type="bullet">
///   <item><see cref="IHostedService.StartAsync"/> is awaited before the host signals "ready" → no race condition.</item>
///   <item>A startup failure cleanly aborts the host when <see cref="RouteResolutionOptions.ThrowOnStartupLoadFailure"/> is true.</item>
///   <item><see cref="IHostedService.StopAsync"/> is intentionally a no-op — the loader holds no OS resources.</item>
/// </list>
/// </summary>
public sealed class RouteLoaderHostedService : IHostedService
{
    private readonly IRouteListLoader _loader;
    private readonly RouteResolutionOptions _options;
    private readonly ILogger<RouteLoaderHostedService> _logger;

    /// <summary>
    /// Initialises the hosted service with its required dependencies.
    /// </summary>
    /// <param name="loader">The route list loader singleton.</param>
    /// <param name="options">Bound library options.</param>
    /// <param name="logger">Logger.</param>
    public RouteLoaderHostedService(
        IRouteListLoader loader,
        IOptions<RouteResolutionOptions> options,
        ILogger<RouteLoaderHostedService> logger)
    {
        _loader  = loader   ?? throw new ArgumentNullException(nameof(loader));
        _options = options?.Value ?? throw new ArgumentNullException(nameof(options));
        _logger  = logger   ?? throw new ArgumentNullException(nameof(logger));
    }

    /// <inheritdoc/>
    public async Task StartAsync(CancellationToken cancellationToken)
    {
        _logger.LogInformation("RouteLoaderHostedService starting initial route load");

        try
        {
            await _loader.LoadAsync(cancellationToken);

            var count = _loader.CurrentSnapshot.TotalRouteCount;

            if (count == 0 && _options.ThrowOnStartupLoadFailure)
            {
                throw new RouteLoadStartupException(
                    "Route snapshot is empty after startup load. " +
                    "Check IRouteRepository and database connectivity.");
            }

            _logger.LogInformation(
                "RouteLoaderHostedService startup load complete. {RouteCount} routes ready",
                count);
        }
        catch (RouteLoadStartupException)
        {
            throw;
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "RouteLoaderHostedService initial route load failed");

            if (_options.ThrowOnStartupLoadFailure)
                throw new RouteLoadStartupException("Initial route load failed. See inner exception.", ex);

            _logger.LogWarning(
                "ThrowOnStartupLoadFailure=false — application starting with empty route snapshot. " +
                "Call IRouteListLoader.ReloadAsync when the database becomes available");
        }
    }

    /// <inheritdoc/>
    public Task StopAsync(CancellationToken cancellationToken)
    {
        _logger.LogDebug("RouteLoaderHostedService stopped");
        return Task.CompletedTask;
    }
}

/// <summary>
/// Thrown during startup when route loading fails and
/// <see cref="RouteResolutionOptions.ThrowOnStartupLoadFailure"/> is <see langword="true"/>.
/// </summary>
public sealed class RouteLoadStartupException : Exception
{
    /// <summary>Initialises a new instance with the specified message.</summary>
    /// <param name="message">The exception message.</param>
    public RouteLoadStartupException(string message) : base(message) { }

    /// <summary>Initialises a new instance with the specified message and inner exception.</summary>
    /// <param name="message">The exception message.</param>
    /// <param name="inner">The inner exception.</param>
    public RouteLoadStartupException(string message, Exception inner) : base(message, inner) { }
}
