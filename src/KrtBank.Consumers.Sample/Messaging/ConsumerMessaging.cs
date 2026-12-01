using System.Text.Json.Serialization;
using KrtBank.Accounts.Contracts;
using KrtBank.Consumers.Sample.Areas;
using Wolverine;
using Wolverine.RabbitMQ;
using Wolverine.Util;

namespace KrtBank.Consumers.Sample.Messaging;

/// <summary>
/// Consuming side of the Account events: each Area owns its queues and binds them to the API's fanout exchanges.
/// No message storage: errors follow Wolverine's defaults (retries, then the RabbitMQ dead-letter queue).
/// </summary>
public static class ConsumerMessaging
{
    public const string FraudPreventionAccountOpenedQueue = "fraud-prevention.account-opened";
    public const string FraudPreventionAccountChangedQueue = "fraud-prevention.account-changed";
    public const string FraudPreventionAccountRemovedQueue = "fraud-prevention.account-removed";
    public const string CardsAccountOpenedQueue = "cards.account-opened";

    public static void ConsumeAccountEvents(this WolverineOptions opts, Uri rabbitMq)
    {
        ArgumentNullException.ThrowIfNull(opts);

        // Same wire identity as the API (account-opened.v1, ...), read from the shared topology table.
        WolverineMessageNaming.InsertFirst<AccountEventMessageNaming>();
        opts.UseSystemTextJsonForSerialization(json => json.Converters.Add(new JsonStringEnumConverter()));

        opts.UseRabbitMq(rabbitMq)
            .AutoProvision()
            .DisableSystemRequestReplyQueueDeclaration()
            .BindExchange(AccountEventTopology.AccountOpenedExchange, ExchangeType.Fanout).ToQueue(FraudPreventionAccountOpenedQueue)
            .BindExchange(AccountEventTopology.AccountChangedExchange, ExchangeType.Fanout).ToQueue(FraudPreventionAccountChangedQueue)
            .BindExchange(AccountEventTopology.AccountRemovedExchange, ExchangeType.Fanout).ToQueue(FraudPreventionAccountRemovedQueue)
            .BindExchange(AccountEventTopology.AccountOpenedExchange, ExchangeType.Fanout).ToQueue(CardsAccountOpenedQueue);

        // Two queues carry AccountOpened. Wolverine dispatches by message type, so without Separated mode and
        // sticky handlers each queue would run both Areas' handlers.
        opts.MultipleHandlerBehavior = MultipleHandlerBehavior.Separated;

        opts.ListenToRabbitQueue(FraudPreventionAccountOpenedQueue).AddStickyHandler(typeof(FraudPreventionHandler));
        opts.ListenToRabbitQueue(FraudPreventionAccountChangedQueue).AddStickyHandler(typeof(FraudPreventionHandler));
        opts.ListenToRabbitQueue(FraudPreventionAccountRemovedQueue).AddStickyHandler(typeof(FraudPreventionHandler));
        opts.ListenToRabbitQueue(CardsAccountOpenedQueue).AddStickyHandler(typeof(CardsHandler));
    }
}

/// <summary>Maps each Account event type to its logical message name (for example <c>account-opened.v1</c>).</summary>
public sealed class AccountEventMessageNaming : IMessageTypeNaming
{
    private static readonly Dictionary<Type, string> Names =
        AccountEventTopology.Routes.ToDictionary(route => route.EventType, route => route.MessageName);

    public bool TryDetermineName(Type messageType, out string messageTypeName) =>
        Names.TryGetValue(messageType, out messageTypeName!);
}
