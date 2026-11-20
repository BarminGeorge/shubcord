using app.Application.Abstractions.Repositories.Read;
using app.Application.Models;
using app.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace app.Infrastructure.Persistence.Repositories;

internal sealed class UserServerReadRepository(AppDbContext dbContext) : IUserServerReadRepository
{
    public async Task<IReadOnlyList<UserServerRecord>> GetByUserIdAsync(Guid userId, CancellationToken cancellationToken)
    {
        return await dbContext.ServerMembers
            .AsNoTracking()
            .Where(sm => sm.UserId == userId)
            .Join(
                dbContext.Servers.AsNoTracking(),
                sm => sm.ServerId,
                s => s.Id,
                (sm, s) => new UserServerRecord(s.Id, s.Name, sm.JoinedAt, s.OwnerId, s.CreatedAt))
            .ToListAsync(cancellationToken);
    }
}
