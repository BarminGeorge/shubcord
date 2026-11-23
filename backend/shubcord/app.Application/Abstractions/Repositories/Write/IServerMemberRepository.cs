using app.Domain.Servers;

namespace app.Application.Abstractions.Repositories.Write;

public interface IServerMemberRepository
{
    Task<ServerMember?> GetAsync(Guid serverId, Guid userId, CancellationToken ct);

    void Add(ServerMember member);

    void Remove(ServerMember member);
}
