using app.Domain.Servers;

namespace app.Application.Abstractions;

public interface IServerMemberRepository
{
    Task<ServerMember?> GetAsync(Guid serverId, Guid userId, CancellationToken cancellationToken);

    Task<bool> IsMemberAsync(Guid serverId, Guid userId, CancellationToken cancellationToken);

    Task<IReadOnlyList<ServerMember>> GetByServerIdAsync(Guid serverId, CancellationToken cancellationToken);

    Task<IReadOnlyList<Guid>> GetServerIdsAsync(Guid userId, CancellationToken cancellationToken);

    void Add(ServerMember member);

    /// <summary>
    /// Атомарно добавляет членство или возвращает существующее при параллельной вставке.
    /// Флаг Inserted равен true, если запись была фактически добавлена в хранилище.
    /// </summary>
    Task<(ServerMember Member, bool Inserted)> AddOrGetExistingAsync(ServerMember member, CancellationToken cancellationToken);

    void Remove(ServerMember member);
}
