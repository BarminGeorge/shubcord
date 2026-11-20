using app.Application.Models;

namespace app.Application.Abstractions.Repositories.Read;

public interface IServerInviteReadRepository
{
    Task<IReadOnlyList<ServerInviteRecord>> GetByServerIdAsync(Guid serverId, CancellationToken cancellationToken);
}
