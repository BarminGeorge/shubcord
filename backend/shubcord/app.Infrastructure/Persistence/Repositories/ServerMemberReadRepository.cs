using app.Application.Abstractions.Repositories.Read;
using app.Application.Models;
using app.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace app.Infrastructure.Persistence.Repositories;

internal sealed class ServerMemberReadRepository(AppDbContext dbContext) : IServerMemberReadRepository
{
    public async Task<IReadOnlyList<ServerMemberRecord>> GetByServerIdAsync(
        Guid serverId,
        CancellationToken cancellationToken)
    {
        var server = await dbContext.Servers
            .AsNoTracking()
            .FirstOrDefaultAsync(s => s.Id == serverId, cancellationToken);
        var ownerId = server?.OwnerId ?? Guid.Empty;

        return await dbContext.ServerMembers
            .AsNoTracking()
            .Where(sm => sm.ServerId == serverId)
            .Join(
                dbContext.UserProfiles.AsNoTracking(),
                sm => sm.UserId,
                up => up.Id,
                (sm, up) => new ServerMemberRecord(
                    sm.ServerId,
                    sm.UserId,
                    up.DisplayName,
                    sm.UserId == ownerId,
                    sm.JoinedAt))
            .ToListAsync(cancellationToken);
    }
}
