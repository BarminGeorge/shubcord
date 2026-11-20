using app.Application.Models;

namespace app.Application.Abstractions.Repositories.Read;

public interface IServerChannelReadRepository
{
    Task<IReadOnlyList<ServerChannelRecord>> GetByServerIdAsync(Guid serverId, CancellationToken ct);

    Task<IReadOnlyList<ServerChannelRecord>> GetByServerIdsAsync(IReadOnlyList<Guid> serverIds, CancellationToken ct);
}
