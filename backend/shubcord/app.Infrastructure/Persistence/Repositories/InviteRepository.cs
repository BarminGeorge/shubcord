using app.Application.Abstractions.Repositories;
using app.Domain.Invites;
using app.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace app.Infrastructure.Persistence.Repositories;

internal sealed class InviteRepository(AppDbContext dbContext) : IInviteRepository
{
    public Task<Invite?> GetByCodeAsync(string code, CancellationToken cancellationToken) =>
        dbContext.Invites
            .AsNoTracking()
            .FirstOrDefaultAsync(invite => invite.Code == code, cancellationToken);

    public async Task<IReadOnlyList<Invite>> GetByServerIdAsync(
        Guid serverId,
        CancellationToken cancellationToken) =>
        await dbContext.Invites
            .AsNoTracking()
            .Where(invite => invite.ServerId == serverId)
            .OrderByDescending(invite => invite.CreatedAt)
            .ThenByDescending(invite => invite.Id)
            .ToListAsync(cancellationToken);

    public Task<bool> CodeExistsAsync(string code, CancellationToken cancellationToken) =>
        dbContext.Invites.AnyAsync(invite => invite.Code == code, cancellationToken);

    public void Add(Invite invite) => dbContext.Invites.Add(invite);
}
