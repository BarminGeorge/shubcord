using app.Domain.Servers;

namespace app.Application.Abstractions.Repositories.Write;

public interface IServerMemberRepository
{
    Task<ServerMember?> GetAsync(Guid serverId, Guid userId, CancellationToken cancellationToken);

    Task<IReadOnlyList<Guid>> GetServerIdsAsync(Guid userId, CancellationToken cancellationToken);

    void Add(ServerMember member);

    void Remove(ServerMember member);
}
