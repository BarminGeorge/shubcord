using app.Application.Models;
using app.Domain.Channels;

namespace app.Application.Abstractions.Repositories.Write;

public interface IChannelRepository
{
    Task<Channel?> GetByIdAsync(Guid serverId, Guid channelId, CancellationToken ct);

    Task<ChannelAccess?> GetAccessAsync(Guid serverId, Guid channelId, Guid userId, CancellationToken ct);

    void Add(Channel channel);
}
