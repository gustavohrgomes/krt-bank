using KrtBank.Accounts.Contracts;
using KrtBank.Consumers.Sample.Idempotency;
using Microsoft.Extensions.Logging;

namespace KrtBank.Consumers.Sample.Areas;

/// <summary>Cards (fictitious Area): consumes only <see cref="AccountOpened"/> and only logs it.</summary>
public sealed partial class CardsHandler(IProcessedEventStore processedEvents, ILogger<CardsHandler> logger)
{
    public const string Area = "cards";

    public void Handle(AccountOpened accountOpened)
    {
        if (processedEvents.TryAccept(Area, accountOpened))
        {
            LogOpened(logger, accountOpened.AccountId, accountOpened.HolderName, accountOpened.AccountVersion,
                accountOpened.EventId);
        }
    }

    [LoggerMessage(Level = LogLevel.Information,
        Message = "cards received AccountOpened for Account {AccountId}: offering a card to {HolderName}, v{AccountVersion} (event {EventId})")]
    private static partial void LogOpened(ILogger logger, Guid accountId, string holderName, int accountVersion, Guid eventId);
}
