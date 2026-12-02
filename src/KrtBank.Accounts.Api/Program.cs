using System.Diagnostics;
using System.Text.Json.Serialization;
using KrtBank.Accounts.Api.Errors;
using KrtBank.Accounts.Infrastructure;
using KrtBank.ServiceDefaults;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using Scalar.AspNetCore;
using Serilog;

ServiceDefaultsExtensions.CreateBootstrapLogger();

try
{
    var builder = WebApplication.CreateBuilder(args);

    // Broker down is Degraded, not Unhealthy: events wait in the durable outbox and writes keep working,
    // so pulling the replica out of the load balancer would only turn a delay into an outage.
    builder.AddServiceDefaults(messageBrokerFailureStatus: HealthStatus.Degraded);
    builder.Services.AddInfrastructure(builder.Configuration);

    builder.Services
        .AddControllers()
        .AddJsonOptions(o => o.JsonSerializerOptions.Converters.Add(new JsonStringEnumConverter()));

    // Every error is a ProblemDetails with traceId; coded errors also carry `code` (see CodedExceptionHandler).
    builder.Services.AddProblemDetails(o => o.CustomizeProblemDetails = ctx =>
        ctx.ProblemDetails.Extensions.TryAdd("traceId", Activity.Current?.Id ?? ctx.HttpContext.TraceIdentifier));
    builder.Services.AddExceptionHandler<CodedExceptionHandler>();
    builder.Services.AddSingleton<Serilog.Core.ILogEventFilter, ExpectedErrorLogFilter>();

    builder.Services.AddOpenApi();

    var app = builder.Build();

    if (app.Configuration.GetValue<bool>(DependencyInjection.ApplyMigrationsOnStartupKey))
    {
        await app.Services.MigrateDatabaseAsync();
    }

    // One log line per request; health probes are left out to keep the noise down.
    app.UseSerilogRequestLogging(o => o.GetLevel = (ctx, _, ex) =>
        ex is not null || ctx.Response.StatusCode >= 500
            ? Serilog.Events.LogEventLevel.Error
            : ctx.Request.Path.StartsWithSegments("/health")
                ? Serilog.Events.LogEventLevel.Verbose
                : Serilog.Events.LogEventLevel.Information);

    app.UseExceptionHandler();
    app.UseStatusCodePages();

    if (app.Environment.IsDevelopment())
    {
        app.MapOpenApi();
        app.MapScalarApiReference();
    }

    app.MapControllers();
    app.MapDefaultEndpoints();

    await app.RunAsync();
}
catch (Exception ex) when (ex is not HostAbortedException)
{
    // HostAbortedException is the EF tools / WebApplicationFactory stopping the host on purpose.
    Log.Fatal(ex, "API host terminated unexpectedly");
    throw;
}
finally
{
    await Log.CloseAndFlushAsync();
}
