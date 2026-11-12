using app.Domain.Servers;

namespace app.Domain.Repositories;

public interface IServerMemberRepository
{
    Task<ServerMember?> GetAsync(Guid serverId, Guid userId, CancellationToken cancellationToken);

    Task<bool> IsMemberAsync(Guid serverId, Guid userId, CancellationToken cancellationToken);

    Task<IReadOnlyList<ServerMember>> GetByServerIdAsync(Guid serverId, CancellationToken cancellationToken);

    Task<IReadOnlyList<Guid>> GetServerIdsAsync(Guid userId, CancellationToken cancellationToken);

    void Add(ServerMember member);

    void Remove(ServerMember member);
}
