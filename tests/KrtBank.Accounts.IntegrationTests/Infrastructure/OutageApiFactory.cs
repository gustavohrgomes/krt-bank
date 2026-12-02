namespace KrtBank.Accounts.IntegrationTests.Infrastructure;

/// <summary>
/// A second API with its own containers, for tests that stop a dependency under the running host.
/// Stopping the shared <see cref="KrtBankApiFactory"/>'s containers would break every other test.
/// </summary>
public sealed class OutageApiFactory : KrtBankApiFactory
{
    public Task StopRabbitMqAsync(CancellationToken ct) => StopRabbitMqContainerAsync(ct);

    public Task StopPostgresAsync(CancellationToken ct) => StopPostgresContainerAsync(ct);
}
