using app.Application.Abstractions.Repositories.Read;
using app.Application.Models;
using app.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace app.Infrastructure.Persistence.Repositories;

internal sealed class UserServerReadRepository(AppDbContext dbContext) : IUserServerReadRepository
{
    public async Task<IReadOnlyList<UserServerRecord>> GetByUserIdAsync(Guid userId, CancellationToken ct)
    {
        return await dbContext.ServerMembers
            .AsNoTracking()
            .Where(member => member.UserId == userId)
            .Join(
                dbContext.Servers.AsNoTracking(),
                member => member.ServerId,
                server => server.Id,
                (member, server) => new { Member = member, Server = server })
            .OrderBy(server => server.Member.JoinedAt)
            .ThenBy(server => server.Server.Id)
            .Select(server => new UserServerRecord(
                server.Server.Id,
                server.Server.Name,
                server.Member.JoinedAt,
                server.Server.OwnerId,
                server.Server.CreatedAt))
            .ToListAsync(ct);
    }
}
