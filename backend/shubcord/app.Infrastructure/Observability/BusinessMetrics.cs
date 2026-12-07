using System.Diagnostics.Metrics;
using app.Domain.Common;
using app.Domain.Events;

namespace app.Infrastructure.Observability;

public static class BusinessMetrics
{
    public const string MeterName = "Shubcord.Business";

    private static readonly Meter Meter = new(MeterName);

    private static readonly Counter<long> Events = Meter.CreateCounter<long>(
        "shubcord.business.events",
        unit: "{event}",
        description: "Domain events produced by successfully committed business operations.");

    private static readonly Histogram<long> MessageLength = Meter.CreateHistogram<long>(
        "shubcord.business.message.length",
        unit: "{character}",
        description: "Length of accepted chat messages in characters.");

    public static void Record(DomainEvent domainEvent)
    {
        switch (domainEvent)
        {
            case ServerCreated:
                Add("server.created");
                break;
            case ChannelCreated:
                Add("channel.created");
                break;
            case InviteCreated:
                Add("invite.created");
                break;
            case MemberJoined:
                Add("member.joined");
                break;
            case MemberLeft:
                Add("member.left");
                break;
            case MessageCreated created:
                Add("message.created");
                MessageLength.Record(created.Body.Length);
                break;
            case MessageEdited:
                Add("message.edited");
                break;
            case MessageDeleted:
                Add("message.deleted");
                break;
        }
    }

    private static void Add(string eventName) =>
        Events.Add(1, new KeyValuePair<string, object?>("event", eventName));
}
