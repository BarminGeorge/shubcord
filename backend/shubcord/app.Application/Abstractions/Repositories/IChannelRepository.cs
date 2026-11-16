using app.Domain.Channels;

namespace app.Application.Abstractions.Repositories;

public interface IChannelRepository
{
    Task<Channel?> GetByIdAsync(Guid serverId, Guid channelId, CancellationToken cancellationToken);

    Task<IReadOnlyList<Channel>> GetByServerIdAsync(Guid serverId, CancellationToken cancellationToken);

    Task<bool> NameExistsAsync(Guid serverId, string name, CancellationToken cancellationToken);

    void Add(Channel channel);
}
