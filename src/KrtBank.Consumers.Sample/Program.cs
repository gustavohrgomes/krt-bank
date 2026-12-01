using KrtBank.Consumers.Sample.Idempotency;
using KrtBank.Consumers.Sample.Messaging;
using Wolverine;

var builder = Host.CreateApplicationBuilder(args);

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
