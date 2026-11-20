using app.Application.Models;
using app.Domain.Servers;

namespace app.Application.Abstractions.Repositories.Write;

public interface IServerRepository
{
    Task<Server?> GetByIdAsync(Guid serverId, CancellationToken cancellationToken);

    Task<ServerMembership?> GetWithMembershipAsync(
        Guid serverId,
        Guid userId,
        CancellationToken cancellationToken);

    void Add(Server server);

    void Update(Server server);
}
