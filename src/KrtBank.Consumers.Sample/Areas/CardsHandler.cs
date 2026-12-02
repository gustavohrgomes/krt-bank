using KrtBank.Accounts.Contracts;
using KrtBank.Consumers.Sample.Idempotency;
using Microsoft.Extensions.Logging;

namespace KrtBank.Consumers.Sample.Areas;

/// <summary>Cards (fictitious Area): consumes only <see cref="AccountOpened"/> and only logs it.</summary>
public sealed partial class CardsHandler(IProcessedEventStore processedEvents, ILogger<CardsHandler> logger)
{
    public const string Area = "cards";

    public void Handle(AccountOpened accountOpened) =>
        processedEvents.TryProcess(Area, accountOpened, () =>
            LogOpened(logger, accountOpened.AccountId, accountOpened.AccountVersion,
                accountOpened.EventId));

    [LoggerMessage(Level = LogLevel.Information,
        Message = "cards received AccountOpened for Account {AccountId}: offering a card to its Holder, v{AccountVersion} (event {IntegrationEventId})")]
    private static partial void LogOpened(ILogger logger, Guid accountId, int accountVersion, Guid integrationEventId);
}
