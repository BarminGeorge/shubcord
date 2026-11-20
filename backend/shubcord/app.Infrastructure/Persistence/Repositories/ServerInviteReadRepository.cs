using app.Application.Abstractions.Repositories.Read;
using app.Application.Models;
using app.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace app.Infrastructure.Persistence.Repositories;

internal sealed class ServerInviteReadRepository(AppDbContext dbContext) : IServerInviteReadRepository
{
    public async Task<IReadOnlyList<ServerInviteRecord>> GetByServerIdAsync(
        Guid serverId,
        CancellationToken cancellationToken)
    {
        return await dbContext.Invites
            .AsNoTracking()
            .Where(i => i.ServerId == serverId)
            .Join(
                dbContext.UserProfiles.AsNoTracking(),
                i => i.CreatedBy,
                up => up.Id,
                (i, up) => new ServerInviteRecord(
                    i.Id,
                    i.ServerId,
                    i.CreatedBy,
                    up.DisplayName,
                    i.CreatedAt,
                    i.ExpiresAt))
            .ToListAsync(cancellationToken);
    }
}
