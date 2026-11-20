using app.Application.Models;

namespace app.Application.Abstractions.Repositories.Read;

public interface IServerJournalReadRepository
{
    Task<IReadOnlyList<ServerJournalRecord>> GetByServerIdAsync(Guid serverId, CancellationToken cancellationToken);
}
