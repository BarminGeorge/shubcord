using app.Domain.Invites;

namespace app.Application.Abstractions;

public interface IInviteRepository
{
    Task<Invite?> GetByCodeAsync(string code, CancellationToken cancellationToken);

    Task<IReadOnlyList<Invite>> GetByServerIdAsync(Guid serverId, CancellationToken cancellationToken);

    void Add(Invite invite);
}
