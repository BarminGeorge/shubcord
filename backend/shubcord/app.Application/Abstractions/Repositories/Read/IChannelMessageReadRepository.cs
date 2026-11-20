using app.Application.Models;
using app.Application.Pagination;

namespace app.Application.Abstractions.Repositories.Read;

public interface IChannelMessageReadRepository
{
    Task<IReadOnlyList<ChannelMessageRecord>> GetHistoryAsync(
        Guid serverId,
        Guid channelId,
        CursorPageQuery page);
}
