using app.Application.Abstractions.Repositories;
using app.Domain.Servers;
using app.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace app.Infrastructure.Persistence.Repositories;

internal sealed class ServerMemberRepository(AppDbContext dbContext) : IServerMemberRepository
{
    public Task<ServerMember?> GetAsync(
        Guid serverId,
        Guid userId,
        CancellationToken cancellationToken) =>
        dbContext.ServerMembers.FirstOrDefaultAsync(
            member => member.ServerId == serverId && member.UserId == userId,
            cancellationToken);

    public Task<bool> IsMemberAsync(
        Guid serverId,
        Guid userId,
        CancellationToken cancellationToken) =>
        dbContext.ServerMembers.AnyAsync(
            member => member.ServerId == serverId && member.UserId == userId,
            cancellationToken);

    public async Task<IReadOnlyList<ServerMember>> GetByServerIdAsync(
        Guid serverId,
        CancellationToken cancellationToken) =>
        await dbContext.ServerMembers
            .AsNoTracking()
            .Where(member => member.ServerId == serverId)
            .OrderBy(member => member.JoinedAt)
            .ThenBy(member => member.UserId)
            .ToListAsync(cancellationToken);

    public async Task<IReadOnlyList<Guid>> GetServerIdsAsync(
        Guid userId,
        CancellationToken cancellationToken) =>
        await dbContext.ServerMembers
            .AsNoTracking()
            .Where(member => member.UserId == userId)
            .Select(member => member.ServerId)
            .ToListAsync(cancellationToken);

    public void Add(ServerMember member) => dbContext.ServerMembers.Add(member);

    public async Task<(ServerMember Member, bool Inserted)> AddOrGetExistingAsync(
        ServerMember member,
        CancellationToken cancellationToken)
    {
        var existing = await dbContext.ServerMembers
            .FirstOrDefaultAsync(
                m => m.ServerId == member.ServerId && m.UserId == member.UserId,
                cancellationToken);

        if (existing is not null)
            return (existing, false);

        dbContext.ServerMembers.Add(member);
        return (member, true);
    }

    public void Remove(ServerMember member) => dbContext.ServerMembers.Remove(member);
}
