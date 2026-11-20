using app.Application.Models;

namespace app.Application.Abstractions.Repositories.Read;

public interface IServerChannelReadRepository
{
    Task<IReadOnlyList<ServerChannelRecord>> GetByServerIdAsync(Guid serverId, CancellationToken cancellationToken);

    Task<IReadOnlyList<ServerChannelRecord>> GetByServerIdsAsync(
        IReadOnlyList<Guid> serverIds,
        CancellationToken cancellationToken);

    Task<bool> NameExistsAsync(Guid serverId, string name, CancellationToken cancellationToken);
}
