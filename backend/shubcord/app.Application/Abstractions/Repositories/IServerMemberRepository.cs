using app.Domain.Servers;

namespace app.Application.Abstractions.Repositories;

public interface IServerMemberRepository
{
    Task<ServerMember?> GetAsync(Guid serverId, Guid userId, CancellationToken cancellationToken);

    Task<bool> IsMemberAsync(Guid serverId, Guid userId, CancellationToken cancellationToken);

    Task<IReadOnlyList<ServerMember>> GetByServerIdAsync(Guid serverId, CancellationToken cancellationToken);

    Task<IReadOnlyList<Guid>> GetServerIdsAsync(Guid userId, CancellationToken cancellationToken);

    void Add(ServerMember member);

    Task<(ServerMember Member, bool Inserted)> AddOrGetExistingAsync(ServerMember member, CancellationToken cancellationToken);

    void Remove(ServerMember member);
}
