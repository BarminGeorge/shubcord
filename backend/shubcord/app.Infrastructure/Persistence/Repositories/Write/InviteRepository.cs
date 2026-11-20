using app.Application.Abstractions.Repositories.Write;
using app.Domain.Invites;
using app.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace app.Infrastructure.Persistence.Repositories;

internal sealed class InviteRepository(AppDbContext dbContext) : IInviteRepository
{
    public Task<Invite?> GetByCodeAsync(string code, CancellationToken ct)
    {
        return dbContext.Invites.AsNoTracking().FirstOrDefaultAsync(
            invite => invite.Code == code,
            ct);
    }

    public void Add(Invite invite) => dbContext.Invites.Add(invite);
}
