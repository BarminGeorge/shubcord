using app.Application.Abstractions.Repositories.Read;
using app.Application.Models;

namespace app.Infrastructure.Persistence.Repositories;

internal sealed class ServerJournalReadRepository : IServerJournalReadRepository
{
    public Task<IReadOnlyList<ServerJournalRecord>> GetByServerIdAsync(Guid serverId, CancellationToken cancellationToken)
    {
        return Task.FromResult<IReadOnlyList<ServerJournalRecord>>(Array.Empty<ServerJournalRecord>());
    }
}
