using System.Text.Json.Serialization;
using KrtBank.Accounts.Contracts;
using Wolverine;
using Wolverine.RabbitMQ;
using Wolverine.Util;

namespace KrtBank.Accounts.Infrastructure.Messaging;

/// <summary>
/// Publishing side of the Account integration events (ADR 0001): every event in
/// <see cref="AccountEventTopology"/> goes through the durable outbox to its own fanout exchange.
/// </summary>
public static class AccountEventMessaging
{
    public static void PublishAccountEvents(this WolverineOptions opts, Uri rabbitMq)
    {
        ArgumentNullException.ThrowIfNull(opts);

        // Wire identity comes from the topology table, not from the CLR type name.
        WolverineMessageNaming.InsertFirst<AccountEventMessageNaming>();

        // camelCase is already Wolverine's default; enums travel as strings.
        opts.UseSystemTextJsonForSerialization(json => json.Converters.Add(new JsonStringEnumConverter()));

        // The API only declares exchanges; consumers bind their own queues.
        opts.UseRabbitMq(rabbitMq)
            .AutoProvision()
            .DisableSystemRequestReplyQueueDeclaration();

        foreach (var route in AccountEventTopology.Routes)
        {
            // RabbitMQ endpoints are Inline by default; without the durable outbox the event
            // would not be stored in the same transaction as the Account.
            opts.PublishMessage(route.EventType)
                .ToRabbitExchange(route.Exchange, exchange => exchange.ExchangeType = ExchangeType.Fanout)
                .UseDurableOutbox();
        }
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
