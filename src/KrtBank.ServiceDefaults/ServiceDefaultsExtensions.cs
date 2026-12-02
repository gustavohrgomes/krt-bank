using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Diagnostics.HealthChecks;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using Microsoft.Extensions.Hosting;
using Npgsql;
using OpenTelemetry;
using OpenTelemetry.Metrics;
using OpenTelemetry.Resources;
using OpenTelemetry.Trace;
using RabbitMQ.Client;
using Serilog;
using Serilog.Events;
using Serilog.Formatting.Compact;
using Serilog.Sinks.OpenTelemetry;
using ZiggyCreatures.Caching.Fusion.OpenTelemetry;

namespace KrtBank.ServiceDefaults;

/// <summary>
/// Host defaults shared by the API and the worker: Serilog, OpenTelemetry and health checks.
/// Nothing is exported unless <c>OTEL_EXPORTER_OTLP_ENDPOINT</c> is set, so <c>dotnet run</c> needs no collector.
/// </summary>
public static class ServiceDefaultsExtensions
{
    public const string OtlpEndpointKey = "OTEL_EXPORTER_OTLP_ENDPOINT";
    public const string ServiceNameKey = "OTEL_SERVICE_NAME";
    public const string LivenessPath = "/health/live";
    public const string ReadinessPath = "/health/ready";

    public const string LiveTag = "live";
    public const string ReadyTag = "ready";

    /// <summary>
    /// Shared by the OTel SDK (traces, metrics) and the Serilog OTLP sink (logs): with different resource
    /// attributes the Aspire Dashboard would list logs and traces as two separate resources.
    /// </summary>
    private static readonly string ServiceInstanceId = Guid.NewGuid().ToString();

    /// <summary>
    /// Console logger used until the host builds its own (Serilog's two-stage initialization),
    /// so startup failures are logged too.
    /// </summary>
    public static void CreateBootstrapLogger() =>
        Log.Logger = new LoggerConfiguration()
            .MinimumLevel.Override("Microsoft.AspNetCore", LogEventLevel.Warning)
            .MinimumLevel.Override("Wolverine", LogEventLevel.Warning)
            .WriteTo.Console()
            .CreateBootstrapLogger();

    /// <param name="builder">The host builder.</param>
    /// <param name="messageBrokerFailureStatus">
    /// What the <c>rabbitmq</c> readiness check reports when the broker is unreachable. Required, so each host
    /// decides it: the API publishes through the durable outbox and keeps accepting writes without the broker
    /// (<see cref="HealthStatus.Degraded"/>); a consumer has nothing to do without it (<see cref="HealthStatus.Unhealthy"/>).
    /// </param>
    public static TBuilder AddServiceDefaults<TBuilder>(this TBuilder builder, HealthStatus messageBrokerFailureStatus)
        where TBuilder : IHostApplicationBuilder
    {
        builder.AddSerilogDefaults();
        builder.AddOpenTelemetryDefaults();
        builder.AddDefaultHealthChecks(messageBrokerFailureStatus);
        return builder;
    }

    /// <summary>Maps <c>/health/live</c> (no dependencies) and <c>/health/ready</c> (PostgreSQL, RabbitMQ, Redis).</summary>
    public static WebApplication MapDefaultEndpoints(this WebApplication app)
    {
        app.MapHealthChecks(LivenessPath, new HealthCheckOptions { Predicate = r => r.Tags.Contains(LiveTag) });
        // Degraded answers 200 with "Degraded" in the body, so the replica stays in the load balancer: without Redis
        // reads fall through to the database, and without RabbitMQ events wait in the outbox. Only Unhealthy
        // (PostgreSQL down) takes it out. These are ASP.NET Core's defaults, spelled out because readiness relies on them.
        app.MapHealthChecks(ReadinessPath, new HealthCheckOptions
        {
            Predicate = r => r.Tags.Contains(ReadyTag),
            ResultStatusCodes =
            {
                [HealthStatus.Healthy] = StatusCodes.Status200OK,
                [HealthStatus.Degraded] = StatusCodes.Status200OK,
                [HealthStatus.Unhealthy] = StatusCodes.Status503ServiceUnavailable,
            },
        });
        return app;
    }

    private static string ServiceName(IHostApplicationBuilder builder) =>
        builder.Configuration[ServiceNameKey] is { Length: > 0 } name ? name : builder.Environment.ApplicationName;

    private static string? OtlpEndpoint(IHostApplicationBuilder builder) =>
        builder.Configuration[OtlpEndpointKey] is { Length: > 0 } endpoint ? endpoint : null;

    private static void AddSerilogDefaults(this IHostApplicationBuilder builder)
    {
        var serviceName = ServiceName(builder);
        var otlpEndpoint = OtlpEndpoint(builder);
        var isDevelopment = builder.Environment.IsDevelopment();

        builder.Services.AddSerilog((services, logger) =>
        {
            // Code defaults first, so appsettings ("Serilog" section) can override them.
            logger
                .MinimumLevel.Information()
                .MinimumLevel.Override("Microsoft.AspNetCore", LogEventLevel.Warning)
                .MinimumLevel.Override("Wolverine", LogEventLevel.Warning)
                .ReadFrom.Configuration(builder.Configuration)
                .ReadFrom.Services(services)
                .Enrich.FromLogContext()
                .Enrich.WithProperty("service", serviceName);

            // Text for a developer at a terminal; compact JSON (with TraceId/SpanId) everywhere else.
            if (isDevelopment)
            {
                logger.WriteTo.Console();
            }
            else
            {
                logger.WriteTo.Console(new RenderedCompactJsonFormatter());
            }

            // Logs go to OTLP through Serilog (not builder.Logging.AddOpenTelemetry, which would duplicate them).
            // Without the guard the sink would default to localhost:4317 and fail on every batch.
            if (otlpEndpoint is not null)
            {
                logger.WriteTo.OpenTelemetry(o =>
                {
                    o.Endpoint = otlpEndpoint;
                    o.Protocol = OtlpProtocol.Grpc;
                    o.ResourceAttributes = new Dictionary<string, object>
                    {
                        ["service.name"] = serviceName,
                        ["service.instance.id"] = ServiceInstanceId,
                    };
                });
            }
        });
    }

    private static void AddOpenTelemetryDefaults(this IHostApplicationBuilder builder)
    {
        var otel = builder.Services.AddOpenTelemetry()
            .ConfigureResource(r => r.AddService(ServiceName(builder), serviceInstanceId: ServiceInstanceId))
            .WithTracing(tracing => tracing
                .AddAspNetCoreInstrumentation(o =>
                    o.Filter = ctx => !ctx.Request.Path.StartsWithSegments("/health"))
                .AddHttpClientInstrumentation()
                // Npgsql spans carry the SQL, which covers EF Core too (EF's own instrumentation is beta-only).
                .AddNpgsql()
                // Wolverine propagates W3C trace context through the outbox and RabbitMQ: HTTP -> worker is one trace.
                .AddSource("Wolverine")
                // FusionCache spans include the L2 (Redis) and backplane operations.
                .AddFusionCacheInstrumentation())
            .WithMetrics(metrics => metrics
                .AddAspNetCoreInstrumentation()
                .AddHttpClientInstrumentation()
                .AddRuntimeInstrumentation()
                .AddMeter("Npgsql")
                // Wolverine's meter is named "Wolverine:{ServiceName}".
                .AddMeter("Wolverine*")
                .AddFusionCacheInstrumentation());

        if (OtlpEndpoint(builder) is not null)
        {
            // Reads the OTEL_EXPORTER_OTLP_* variables; one call covers traces and metrics.
            otel.UseOtlpExporter();
        }
    }

    /// <summary>
    /// Liveness has no dependencies. Readiness checks each dependency whose connection string is configured
    /// (the API has all three; the worker only RabbitMQ and exposes no endpoint).
    /// </summary>
    private static void AddDefaultHealthChecks(this IHostApplicationBuilder builder, HealthStatus messageBrokerFailureStatus)
    {
        var checks = builder.Services.AddHealthChecks()
            .AddCheck("self", () => HealthCheckResult.Healthy(), tags: [LiveTag]);

        if (builder.Configuration.GetConnectionString("Postgres") is { Length: > 0 } postgres)
        {
            checks.AddNpgSql(postgres, name: "postgres", tags: [ReadyTag]);
        }

        if (builder.Configuration.GetConnectionString("RabbitMq") is { Length: > 0 } rabbitMq)
        {
            // HealthChecks.Rabbitmq 9 needs an IConnection. Created lazily, on the first probe, so the host
            // still starts while RabbitMQ is down; Wolverine keeps its own connection.
            builder.Services.AddSingleton(new RabbitMqHealthConnection(new Uri(rabbitMq)));
            checks.AddRabbitMQ(
                sp => sp.GetRequiredService<RabbitMqHealthConnection>().GetAsync(),
                name: "rabbitmq",
                failureStatus: messageBrokerFailureStatus,
                tags: [ReadyTag]);
        }

        if (builder.Configuration.GetConnectionString("Redis") is { Length: > 0 } redis)
        {
            // Redis down degrades the API (reads fall through to the database), it does not take it out.
            checks.AddRedis(redis, name: "redis", failureStatus: HealthStatus.Degraded, tags: [ReadyTag]);
        }
    }

    private sealed class RabbitMqHealthConnection(Uri uri) : IAsyncDisposable
    {
        private readonly SemaphoreSlim _gate = new(1, 1);
        private IConnection? _connection;

        public async Task<IConnection> GetAsync()
        {
            if (_connection is { IsOpen: true })
            {
                return _connection;
            }

            await _gate.WaitAsync();
            try
            {
                if (_connection is not { IsOpen: true })
                {
                    if (_connection is not null)
                    {
                        await _connection.DisposeAsync();
                    }

                    _connection = await new ConnectionFactory { Uri = uri }.CreateConnectionAsync("krtbank-healthcheck");
                }

                return _connection;
            }
            finally
            {
                _gate.Release();
            }
        }

        public async ValueTask DisposeAsync()
        {
            if (_connection is not null)
            {
                await _connection.DisposeAsync();
            }

            _gate.Dispose();
        }
    }
}
