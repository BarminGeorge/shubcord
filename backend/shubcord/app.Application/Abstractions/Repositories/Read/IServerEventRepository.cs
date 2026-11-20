using app.Application.Models;

namespace app.Application.Abstractions.Repositories.Read;

public interface IServerEventRepository
{
    Task<IReadOnlyList<ServerEventRecord>> GetByServerIdAsync(
        Guid serverId,
        DateTimeOffset? before,
        int limit,
        CancellationToken cancellationToken);
}
