using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using RouteResolution.Core.Abstractions;
using RouteResolution.Persistence.PostgreSql.Repositories;

namespace RouteResolution.Persistence.PostgreSql;

/// <summary>
/// Extension methods for registering the PostgreSQL <see cref="IRouteRepository"/> implementation.
///
/// <example>
/// <code>
/// // Program.cs — after calling AddRouteResolution(...)
/// builder.Services.AddRouteResolutionPostgreSql(builder.Configuration);
/// </code>
/// </example>
/// </summary>
public static class PostgreSqlServiceExtensions
{
    /// <summary>
    /// Registers <see cref="PostgreSqlRouteRepository"/> as the singleton
    /// <see cref="IRouteRepository"/> implementation and binds
    /// <see cref="PostgreSqlOptions"/> from configuration.
    /// </summary>
    /// <param name="services">The service collection.</param>
    /// <param name="configuration">Application configuration.</param>
    /// <param name="configureOptions">Optional override delegate.</param>
    /// <returns>The original <paramref name="services"/> for chaining.</returns>
    public static IServiceCollection AddRouteResolutionPostgreSql(
        this IServiceCollection services,
        IConfiguration configuration,
        Action<PostgreSqlOptions>? configureOptions = null)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(configuration);

        var optBuilder = services
            .AddOptions<PostgreSqlOptions>()
            .Bind(configuration.GetSection(PostgreSqlOptions.SectionName))
            .ValidateDataAnnotations()
            .ValidateOnStart();

        if (configureOptions is not null)
            optBuilder.Configure(configureOptions);

        services.AddSingleton<IRouteRepository, PostgreSqlRouteRepository>();

        return services;
    }
}
