using System.Diagnostics;
using System.Text.Json.Serialization;
using KrtBank.Accounts.Api.Errors;
using KrtBank.Accounts.Infrastructure;
using Scalar.AspNetCore;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddInfrastructure(builder.Configuration);

builder.Services
    .AddControllers()
    .AddJsonOptions(o => o.JsonSerializerOptions.Converters.Add(new JsonStringEnumConverter()));

// Every error is a ProblemDetails with traceId; coded errors also carry `code` (see CodedExceptionHandler).
builder.Services.AddProblemDetails(o => o.CustomizeProblemDetails = ctx =>
    ctx.ProblemDetails.Extensions.TryAdd("traceId", Activity.Current?.Id ?? ctx.HttpContext.TraceIdentifier));
builder.Services.AddExceptionHandler<CodedExceptionHandler>();

builder.Services.AddOpenApi();
builder.Services.AddHealthChecks();

var app = builder.Build();

if (app.Configuration.GetValue<bool>(DependencyInjection.ApplyMigrationsOnStartupKey))
{
    await app.Services.MigrateDatabaseAsync();
}

app.UseExceptionHandler();
app.UseStatusCodePages();

if (app.Environment.IsDevelopment())
{
    app.MapOpenApi();
    app.MapScalarApiReference();
}

app.MapControllers();

// Liveness only, no dependencies. Readiness (PostgreSQL, RabbitMQ, Redis) arrives with ServiceDefaults.
app.MapHealthChecks("/health/live");

await app.RunAsync();
