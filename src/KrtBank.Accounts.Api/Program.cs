using KrtBank.Accounts.Infrastructure;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddInfrastructure(builder.Configuration);
builder.Services.AddHealthChecks();

var app = builder.Build();

// Liveness only, no dependencies. Readiness (PostgreSQL, RabbitMQ, Redis) arrives with ServiceDefaults.
app.MapHealthChecks("/health/live");

await app.RunAsync();
