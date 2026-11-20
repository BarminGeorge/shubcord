using app.Application.Abstractions.Repositories.Read;
using app.Application.Models;
using app.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace app.Infrastructure.Persistence.Repositories;

internal sealed class ServerMemberReadRepository(AppDbContext dbContext) : IServerMemberReadRepository
{
    public async Task<IReadOnlyList<Guid>> GetServerIdsAsync(Guid userId, CancellationToken ct)
    {
        return await dbContext.ServerMembers
            .AsNoTracking()
            .Where(member => member.UserId == userId)
            .OrderBy(member => member.JoinedAt)
            .ThenBy(member => member.ServerId)
            .Select(member => member.ServerId)
            .ToListAsync(ct);
    }

    public async Task<IReadOnlyList<ServerMemberRecord>> GetByServerIdAsync(
        Guid serverId,
        CancellationToken ct)
    {
        return await dbContext.ServerMembers
            .AsNoTracking()
            .Where(member => member.ServerId == serverId)
            .Join(
                dbContext.Servers.AsNoTracking(),
                member => member.ServerId,
                server => server.Id,
                (member, server) => new { Member = member, server.OwnerId })
            .Join(
                dbContext.UserProfiles.AsNoTracking(),
                member => member.Member.UserId,
                profile => profile.Id,
                (member, profile) => new { member.Member, member.OwnerId, Profile = profile })
            .OrderBy(member => member.Member.JoinedAt)
            .ThenBy(member => member.Member.UserId)
            .Select(member => new ServerMemberRecord(
                member.Member.ServerId,
                member.Member.UserId,
                member.Profile.DisplayName,
                member.Member.UserId == member.OwnerId,
                member.Member.JoinedAt))
            .ToListAsync(ct);
    }
}
