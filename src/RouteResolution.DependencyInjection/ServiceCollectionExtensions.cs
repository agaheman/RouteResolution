using Microsoft.AspNetCore.Builder;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using OpenTelemetry.Metrics;
using OpenTelemetry.Resources;
using OpenTelemetry.Trace;
using RouteResolution.Core;
using RouteResolution.Core.Abstractions;
using RouteResolution.Core.Context;
using RouteResolution.Core.Loading;
using RouteResolution.Core.Matching;
using RouteResolution.Core.Middleware;
using RouteResolution.Core.Telemetry;

namespace RouteResolution.DependencyInjection;

/// <summary>
/// Extension methods for registering RouteResolution services with the DI container.
///
/// <example>
/// <code>
/// // Program.cs
/// builder.Services.AddRouteResolution(builder.Configuration, options =>
/// {
///     options.ThrowOnStartupLoadFailure = true;
///     options.CacheAbsoluteExpiry = TimeSpan.FromHours(12);
/// });
///
/// // Register your IRouteRepository implementation:
/// builder.Services.AddScoped&lt;IRouteRepository, PostgreSqlRouteRepository&gt;();
///
/// var app = builder.Build();
/// app.UseRouting();
/// app.UseRouteContext();
/// app.UseAuthentication();
/// app.MapControllers();
/// </code>
/// </example>
/// </summary>
public static class RouteResolutionServiceExtensions
{
    /// <summary>
    /// Registers all RouteResolution core services.
    /// The caller <b>must</b> separately register <see cref="IRouteRepository"/>.
    /// </summary>
    /// <param name="services">The service collection.</param>
    /// <param name="configuration">Application configuration (for options binding).</param>
    /// <param name="configureOptions">Optional delegate to override options in code.</param>
    /// <returns>The original <paramref name="services"/> for chaining.</returns>
    public static IServiceCollection AddRouteResolution(
        this IServiceCollection services,
        IConfiguration configuration,
        Action<RouteResolutionOptions>? configureOptions = null)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(configuration);

        // ── Options ───────────────────────────────────────────────────────────
        var optionsBuilder = services
            .AddOptions<RouteResolutionOptions>()
            .Bind(configuration.GetSection(RouteResolutionOptions.SectionName))
            .ValidateDataAnnotations()
            .ValidateOnStart();

        if (configureOptions is not null)
            optionsBuilder.Configure(configureOptions);

        // ── Infrastructure ────────────────────────────────────────────────────
        services.AddMemoryCache(); // idempotent

        // ── Core services ─────────────────────────────────────────────────────
        services.AddSingleton<IRouteListLoader, RouteListLoader>();
        services.AddSingleton<IRouteListMatcher, RouteListMatcher>();
        services.AddScoped<IRouteContextAccessor, RouteContextAccessor>();

        // ── Hosted service ────────────────────────────────────────────────────
        services.AddHostedService<RouteLoaderHostedService>();

        return services;
    }

    /// <summary>
    /// Adds OpenTelemetry tracing and metrics instrumentation for the RouteResolution library.
    /// Call this in addition to your application's own OTEL setup.
    /// </summary>
    /// <param name="services">The service collection.</param>
    /// <param name="serviceName">OTEL resource service name (defaults to <c>"RouteResolution"</c>).</param>
    /// <param name="configureTracing">Optional delegate to further configure <see cref="TracerProviderBuilder"/>.</param>
    /// <param name="configureMetrics">Optional delegate to further configure <see cref="MeterProviderBuilder"/>.</param>
    /// <returns>The original <paramref name="services"/> for chaining.</returns>
    public static IServiceCollection AddRouteResolutionOpenTelemetry(
        this IServiceCollection services,
        string serviceName = "RouteResolution",
        Action<TracerProviderBuilder>? configureTracing = null,
        Action<MeterProviderBuilder>? configureMetrics  = null)
    {
        ArgumentNullException.ThrowIfNull(services);

        services.AddOpenTelemetry()
            .ConfigureResource(r => r.AddService(serviceName))
            .WithTracing(tracing =>
            {
                tracing
                    .AddSource(RouteResolutionActivitySource.Name)
                    .AddAspNetCoreInstrumentation(o =>
                    {
                        o.RecordException = true;
                    })
                    .AddHttpClientInstrumentation();

                configureTracing?.Invoke(tracing);
            })
            .WithMetrics(metrics =>
            {
                metrics
                    .AddMeter(RouteResolutionActivitySource.Name)
                    .AddAspNetCoreInstrumentation()
                    .AddHttpClientInstrumentation();

                configureMetrics?.Invoke(metrics);
            });

        return services;
    }
}

/// <summary>
/// Extension methods for <see cref="IApplicationBuilder"/> to wire up RouteResolution middleware.
/// </summary>
public static class RouteResolutionAppExtensions
{
    /// <summary>
    /// Adds <see cref="RouteContextMiddleware"/> to the request pipeline.
    /// Place <b>after</b> <c>app.UseRouting()</c> and <b>before</b> <c>app.UseAuthentication()</c>.
    /// </summary>
    /// <param name="app">The application builder.</param>
    /// <returns>The original <paramref name="app"/> for chaining.</returns>
    public static IApplicationBuilder UseRouteContext(this IApplicationBuilder app)
    {
        ArgumentNullException.ThrowIfNull(app);
        return app.UseMiddleware<RouteContextMiddleware>();
    }
}
