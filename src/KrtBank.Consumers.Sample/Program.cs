using KrtBank.Consumers.Sample.Idempotency;
using KrtBank.Consumers.Sample.Messaging;
using KrtBank.ServiceDefaults;
using Serilog;
using Wolverine;

ServiceDefaultsExtensions.CreateBootstrapLogger();

try
{
    var builder = Host.CreateApplicationBuilder(args);

    builder.AddServiceDefaults();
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
