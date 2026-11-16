using app.Domain.Servers;

namespace app.Application.Abstractions;

public interface IServerRepository
{
    Task<Server?> GetByIdAsync(Guid serverId, CancellationToken cancellationToken);

    Task<IReadOnlyList<Server>> GetByIdsAsync(
        IReadOnlyCollection<Guid> serverIds,
        CancellationToken cancellationToken);

    void Add(Server server);

    void Update(Server server);
}
