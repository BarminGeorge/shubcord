using app.Application.Abstractions.Repositories.Write;
using app.Domain.Invites;
using app.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace app.Infrastructure.Persistence.Repositories;

internal sealed class InviteRepository(AppDbContext dbContext) : IInviteRepository
{
    public Task<Invite?> GetByCodeAsync(string code, CancellationToken cancellationToken) =>
        dbContext.Invites.FirstOrDefaultAsync(
            invite => invite.Code == code,
            cancellationToken);

    public void Add(Invite invite) => dbContext.Invites.Add(invite);
}
