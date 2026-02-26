using RouteResolution.Core.Abstractions;
using RouteResolution.Core.Telemetry;
using RouteResolution.DependencyInjection;
using RouteResolution.Persistence.PostgreSql;
using RouteResolution.Persistence.PostgreSql.Repositories;
using RouteResolution.SampleApp.Extensions;
using RouteResolution.SampleApp.Infrastructure;
using Serilog;
using Serilog.Events;
using OpenTelemetry.Exporter;
using OpenTelemetry.Resources;
using OpenTelemetry.Trace;
using OpenTelemetry.Metrics;

// ── Serilog bootstrap ─────────────────────────────────────────────────────────
Log.Logger = new LoggerConfiguration()
    .MinimumLevel.Information()
    .MinimumLevel.Override("Microsoft", LogEventLevel.Warning)
    .MinimumLevel.Override("RouteResolution", LogEventLevel.Debug)
    .Enrich.FromLogContext()
    .Enrich.WithEnvironmentName()
    .Enrich.WithThreadId()
    .WriteTo.Console(new Serilog.Formatting.Compact.CompactJsonFormatter())
    .CreateBootstrapLogger();

try
{
    Log.Information("Starting RouteResolution SampleApp");

    var builder = WebApplication.CreateBuilder(args);

    // ── Serilog full configuration ────────────────────────────────────────────
    builder.Host.UseSerilog((ctx, services, cfg) =>
        cfg.ReadFrom.Configuration(ctx.Configuration)
           .ReadFrom.Services(services)
           .Enrich.FromLogContext()
           .Enrich.WithEnvironmentName()
           .Enrich.WithThreadId()
           .WriteTo.Console(new Serilog.Formatting.Compact.CompactJsonFormatter()));

    // ── OpenTelemetry ─────────────────────────────────────────────────────────
    builder.Services
        .AddOpenTelemetry()
        .ConfigureResource(r => r
            .AddService(
                serviceName:    "RouteResolution.SampleApp",
                serviceVersion: "1.0.0"))
        .WithTracing(tracing => tracing
            .AddSource(RouteResolutionActivitySource.Name)
            .AddSource(RouteRepositoryActivitySource.Name)
            .AddAspNetCoreInstrumentation(o => o.RecordException = true)
            .AddHttpClientInstrumentation()
            .AddConsoleExporter())
        .WithMetrics(metrics => metrics
            .AddMeter(RouteResolutionActivitySource.Name)
            .AddAspNetCoreInstrumentation()
            .AddConsoleExporter());

    // ── MVC + Swagger ─────────────────────────────────────────────────────────
    builder.Services.AddControllers();
    builder.Services.AddEndpointsApiExplorer();
    builder.Services.AddSwaggerGen(c =>
    {
        c.SwaggerDoc("v1", new()
        {
            Title       = "RouteResolution Sample App",
            Version     = "v1",
            Description = """
                Demonstrates the RouteResolution class library (.NET 9).

                Key endpoints:
                  GET  /match?path=...&method=...     — directly invoke the matcher
                  GET  /inspect?path=...&method=...   — read the populated RouteContext
                  GET  /admin/routes                  — list all routes in the snapshot
                  GET  /admin/routes/stats            — snapshot diagnostics
                  POST /admin/routes/reload           — hot-reload routes
                  *    /gateway/{path}                — simulated gateway forwarding

                Try these paths with /match or /gateway:
                  /api/payments/orders                                           (Tier 1 - exact)
                  /api/payments/orders/3fa85f64-5717-4562-b3fc-2c963f66afa6     (Tier 2 - GUID)
                  /api/payments/orders/3fa85f64-5717-4562-b3fc-2c963f66afa6/items/1  (Tier 2 nested)
                  /api/catalog/products/42                                       (Tier 2 - int)
                  /api/catalog/categories/electronics                            (Tier 2 - string)
                  /api/identity/users/3fa85f64-5717-4562-b3fc-2c963f66afa6/roles (Tier 2 nested)
                """
        });
    });

    // ── RouteResolution ───────────────────────────────────────────────────────
    builder.Services.AddRouteResolution(builder.Configuration, options =>
    {
        options.ThrowOnStartupLoadFailure = false;
        options.CacheAbsoluteExpiry       = TimeSpan.FromMinutes(5);
    });

    // ── Repository: use PostgreSQL when configured, fall back to in-memory ────
    var pgConnStr = builder.Configuration["RouteResolution:PostgreSql:ConnectionString"];

    if (!string.IsNullOrWhiteSpace(pgConnStr))
    {
        Log.Information("Using PostgreSQL route repository");
        builder.Services.Configure<PostgreSqlOptions>(
            builder.Configuration.GetSection(PostgreSqlOptions.SectionName));
        builder.Services.AddSingleton<IRouteRepository, PostgreSqlRouteRepository>();
    }
    else
    {
        Log.Error(
            "RouteResolution:PostgreSql:ConnectionString is not set — " +
            "using in-memory route repository (suitable for development / demos only)");
        builder.Services.AddSingleton<IRouteRepository, InMemoryRouteRepository>();
    }

    // ── App pipeline ──────────────────────────────────────────────────────────
    var app = builder.Build();

    app.UseSerilogRequestLogging(opts =>
    {
        opts.EnrichDiagnosticContext = (diag, httpCtx) =>
        {
            diag.Set("RequestHost",   httpCtx.Request.Host.Value ?? string.Empty);
            diag.Set("RequestScheme", httpCtx.Request.Scheme);
        };
    });

    app.UseSwagger();
    app.UseSwaggerUI(c =>
    {
        c.SwaggerEndpoint("/swagger/v1/swagger.json", "RouteResolution Sample App v1");
        c.RoutePrefix = string.Empty;
    });

    app.UseRouting();

    // ① Populates RouteContext for /inspect calls (standard paths)
    app.UseRouteContext();

    // ② Strips /gateway prefix and resolves using the virtual path
    //app.UseGatewayPathRewrite();

    app.UseAuthorization();
    app.MapControllers();

    app.Run();
}
catch (Exception ex) when (ex is not HostAbortedException)
{
    Log.Fatal(ex, "SampleApp terminated unexpectedly");
}
finally
{
    Log.CloseAndFlush();
}

// Make the implicit Program class accessible to test projects.
public partial class Program { }
