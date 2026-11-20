using app.Domain.Invites;

namespace app.Application.Abstractions.Repositories.Write;

public interface IInviteRepository
{
    Task<Invite?> GetByCodeAsync(string code, CancellationToken cancellationToken);

    void Add(Invite invite);
}
