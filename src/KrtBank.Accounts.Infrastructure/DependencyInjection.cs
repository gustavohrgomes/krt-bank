using KrtBank.Accounts.Application;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Wolverine;

namespace KrtBank.Accounts.Infrastructure;

public static class DependencyInjection
{
    /// <summary>
    /// Registers the infrastructure adapters. Wolverine is the in-process mediator
    /// (<c>IMessageBus.InvokeAsync</c>); handlers are discovered in the Application assembly.
    /// Persistence, the outbox and the RabbitMQ transport (ADR 0001) plug in here later.
    /// </summary>
    public static IServiceCollection AddInfrastructure(this IServiceCollection services, IConfiguration configuration)
    {
        ArgumentNullException.ThrowIfNull(configuration);

        services.AddWolverine(opts =>
        {
            opts.Discovery.IncludeAssembly(typeof(ApplicationAssembly).Assembly);
            opts.Policies.AutoApplyTransactions();
        });

        return services;
    }
}
