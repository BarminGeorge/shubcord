using app.Domain.Channels;

namespace app.Domain.Servers;

public sealed class ServerCreationResult(
    Server server,
    ServerMember ownerMembership,
    Channel defaultChannel)
{
    public Server Server { get; init; } = server;

    public ServerMember OwnerMembership { get; init; } = ownerMembership;

    public Channel DefaultChannel { get; init; } = defaultChannel;
}
