using app.Domain.Channels;
using app.Domain.Common;

namespace app.Domain.Servers;

public sealed class ServerCreationResult(
    Server server,
    ServerMember ownerMembership,
    Channel defaultChannel)
{
    public Server Server { get; init; } = server;

    public ServerMember OwnerMembership { get; init; } = ownerMembership;

    public Channel DefaultChannel { get; init; } = defaultChannel;

    public IReadOnlyCollection<DomainEvent> DomainEvents =>
        Server.DomainEvents
            .Concat(OwnerMembership.DomainEvents)
            .Concat(DefaultChannel.DomainEvents)
            .ToArray();

    public void ClearDomainEvents()
    {
        Server.ClearDomainEvents();
        OwnerMembership.ClearDomainEvents();
        DefaultChannel.ClearDomainEvents();
    }
}
