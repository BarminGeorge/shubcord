using app.Application.Models;

namespace app.Application.Abstractions.Repositories.Read;

public interface IChannelMessageReadRepository
{
    Task<IReadOnlyList<ChannelMessageRecord>> GetHistoryAsync(
        Guid serverId,
        Guid channelId,
        (DateTimeOffset CreatedAt, Guid Id)? cursor,
        int limit,
        CancellationToken cancellationToken);
}
