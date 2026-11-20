using app.Domain.Channels;

namespace app.Domain.Servers;

public sealed record ServerCreationResult(
    Server Server,
    ServerMember OwnerMembership,
    Channel DefaultChannel);
