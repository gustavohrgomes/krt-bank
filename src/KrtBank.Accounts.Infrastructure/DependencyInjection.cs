using KrtBank.Accounts.Application;
using KrtBank.Accounts.Application.Accounts;
using KrtBank.Accounts.Domain.Accounts;
using KrtBank.Accounts.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using JasperFx;
using Wolverine;
using Wolverine.EntityFrameworkCore;
using Wolverine.Postgresql;

namespace KrtBank.Accounts.Infrastructure;

public static class DependencyInjection
{
    public const string ApplyMigrationsOnStartupKey = "Database:ApplyMigrationsOnStartup";
    public const string WolverineSchema = "wolverine";

    /// <summary>
    /// Registers the infrastructure adapters. Wolverine is the in-process mediator
    /// (<c>IMessageBus.InvokeAsync</c>); handlers are discovered in the Application assembly.
    /// The outbox and the RabbitMQ transport (ADR 0001) plug in here later.
    /// </summary>
    public static IServiceCollection AddInfrastructure(this IServiceCollection services, IConfiguration configuration)
    {
        ArgumentNullException.ThrowIfNull(configuration);

        var postgres = configuration.GetConnectionString("Postgres");

        // Singleton options: Wolverine's generated handlers can then build the DbContext without
        // service location (forbidden by default in 6.x).
        services.AddDbContext<AccountsDbContext>(
            options => options.UseNpgsql(
                postgres,
                npgsql => npgsql.MigrationsHistoryTable("__ef_migrations_history", AccountsDbContext.Schema)),
            optionsLifetime: ServiceLifetime.Singleton);
        services.AddScoped<IAccountRepository, AccountRepository>();
        services.AddScoped<IAccountQueries, AccountQueries>();
        services.AddSingleton(TimeProvider.System);

        services.AddWolverine(opts =>
        {
            opts.Discovery.IncludeAssembly(typeof(ApplicationAssembly).Assembly);

            // Envelope storage (outbox/inbox) in the same database, schema "wolverine" (ADR 0001).
            // The EF Core transaction middleware requires it; Wolverine creates its own tables.
            opts.PersistMessagesWithPostgresql(postgres!, WolverineSchema);
            opts.AutoBuildMessageStorageOnStartup = AutoCreate.CreateOrUpdate;

            // Handlers whose dependencies reach AccountsDbContext get SaveChangesAsync after they return.
            opts.UseEntityFrameworkCoreTransactions();
            opts.Policies.AutoApplyTransactions();
        });

        return services;
    }

    /// <summary>Applies pending EF Core migrations. Called on startup behind <see cref="ApplyMigrationsOnStartupKey"/>.</summary>
    public static async Task MigrateDatabaseAsync(this IServiceProvider services, CancellationToken cancellationToken = default)
    {
        await using var scope = services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<AccountsDbContext>();
        await db.Database.MigrateAsync(cancellationToken);
    }
}
