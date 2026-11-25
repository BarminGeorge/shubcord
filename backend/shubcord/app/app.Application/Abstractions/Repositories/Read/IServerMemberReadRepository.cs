using app.Application.Models;

namespace app.Application.Abstractions.Repositories.Read;

public interface IServerMemberReadRepository
{
    Task<IReadOnlyList<ServerMemberRecord>> GetByServerIdAsync(Guid serverId, CancellationToken ct);

    Task<IReadOnlyList<Guid>> GetServerIdsAsync(Guid userId, CancellationToken ct);
}
