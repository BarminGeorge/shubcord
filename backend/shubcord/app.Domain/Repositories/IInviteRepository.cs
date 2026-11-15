using app.Domain.Invites;

namespace app.Domain.Repositories;

public interface IInviteRepository
{
    Task<Invite?> GetByCodeAsync(string code, CancellationToken cancellationToken);

    Task<IReadOnlyList<Invite>> GetByServerIdAsync(Guid serverId, CancellationToken cancellationToken);

    void Add(Invite invite);
}
