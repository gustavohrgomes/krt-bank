using KrtBank.Consumers.Sample.Idempotency;
using KrtBank.Consumers.Sample.Messaging;
using KrtBank.ServiceDefaults;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using Serilog;
using Wolverine;

ServiceDefaultsExtensions.CreateBootstrapLogger();

try
{
    var builder = Host.CreateApplicationBuilder(args);

    // Broker down stays Unhealthy here, unlike the API: RabbitMQ is the worker's only input, so without it the
    // worker does nothing. It serves no traffic, so Unhealthy takes nothing out of a load balancer, and the check
    // is readiness-only, so it never restarts the process (RabbitMQ.Client reconnects on its own).
    builder.AddServiceDefaults(messageBrokerFailureStatus: HealthStatus.Unhealthy);
    builder.Services.AddSingleton<IProcessedEventStore, InMemoryProcessedEventStore>();

    var rabbitMq = builder.Configuration.GetConnectionString("RabbitMq");
    if (string.IsNullOrWhiteSpace(rabbitMq))
    {
        throw new InvalidOperationException("Connection string 'RabbitMq' is not configured.");
    }

    builder.UseWolverine(opts =>
    {
        opts.ServiceName = "krtbank-consumers-sample";
        opts.ApplicationAssembly = typeof(Program).Assembly;
        opts.ConsumeAccountEvents(new Uri(rabbitMq));
    });

    var host = builder.Build();
    await host.RunAsync();
}
catch (Exception ex)
{
    Log.Fatal(ex, "Worker host terminated unexpectedly");
    throw;
}
finally
{
    await Log.CloseAndFlushAsync();
}
