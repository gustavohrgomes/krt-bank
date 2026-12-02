using KrtBank.Accounts.Contracts;
using KrtBank.Consumers.Sample.Idempotency;
using Microsoft.Extensions.Logging;

namespace KrtBank.Consumers.Sample.Areas;

/// <summary>Fraud Prevention (fictitious Area): consumes every Account event and only logs it.</summary>
public sealed partial class FraudPreventionHandler(IProcessedEventStore processedEvents, ILogger<FraudPreventionHandler> logger)
{
    public const string Area = "fraud-prevention";

    public void Handle(AccountOpened accountOpened) =>
        processedEvents.TryProcess(Area, accountOpened, () =>
            LogOpened(logger, accountOpened.AccountId, accountOpened.AccountVersion,
                PersonalDataRedaction.RedactCpf(accountOpened.Cpf),
                accountOpened.EventId));

    public void Handle(AccountChanged accountChanged) =>
        processedEvents.TryProcess(Area, accountChanged, () =>
            LogChanged(logger, accountChanged.AccountId, accountChanged.Change, accountChanged.Status,
                accountChanged.AccountVersion, accountChanged.EventId));

    public void Handle(AccountRemoved accountRemoved) =>
        processedEvents.TryProcess(Area, accountRemoved, () =>
            LogRemoved(logger, accountRemoved.AccountId, accountRemoved.RemovedAt, accountRemoved.AccountVersion,
                accountRemoved.EventId));

    [LoggerMessage(Level = LogLevel.Information,
        Message = "fraud-prevention received AccountOpened for Account {AccountId} v{AccountVersion}: screening CPF {RedactedCpf} (event {IntegrationEventId})")]
    private static partial void LogOpened(ILogger logger, Guid accountId, int accountVersion, string redactedCpf, Guid integrationEventId);

    [LoggerMessage(Level = LogLevel.Information,
        Message = "fraud-prevention received AccountChanged ({Change}) for Account {AccountId}, now {Status}, v{AccountVersion} (event {IntegrationEventId})")]
    private static partial void LogChanged(ILogger logger, Guid accountId, AccountChange change, AccountStatus status,
        int accountVersion, Guid integrationEventId);

    [LoggerMessage(Level = LogLevel.Information,
        Message = "fraud-prevention received AccountRemoved for Account {AccountId} at {RemovedAt}, v{AccountVersion} (event {IntegrationEventId})")]
    private static partial void LogRemoved(ILogger logger, Guid accountId, DateTimeOffset removedAt, int accountVersion,
        Guid integrationEventId);
}
