using app.Application.Models;
using app.Application.Pagination;

namespace app.Application.Abstractions.Repositories.Read;

public interface IServerJournalReadRepository
{
    Task<IReadOnlyList<ServerJournalRecord>> GetByServerIdAsync(
        Guid serverId,
        CursorPageQuery page);
}
