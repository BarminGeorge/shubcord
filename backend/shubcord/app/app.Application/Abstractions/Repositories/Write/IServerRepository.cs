using app.Application.Models;
using app.Domain.Servers;

namespace app.Application.Abstractions.Repositories.Write;

public interface IServerRepository
{
    Task<Server?> GetByIdAsync(Guid serverId, CancellationToken ct);

    Task<ServerMembership?> GetWithMembershipAsync(Guid serverId, Guid userId, CancellationToken ct);

    void Add(Server server);
}
