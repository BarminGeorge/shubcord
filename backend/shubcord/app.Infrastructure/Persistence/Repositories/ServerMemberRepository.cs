using app.Application.Abstractions.Repositories.Write;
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

    public async Task<IReadOnlyList<Guid>> GetServerIdsAsync(
        Guid userId,
        CancellationToken cancellationToken) =>
        await dbContext.ServerMembers
            .AsNoTracking()
            .Where(member => member.UserId == userId)
            .Select(member => member.ServerId)
            .ToListAsync(cancellationToken);

    public void Add(ServerMember member) => dbContext.ServerMembers.Add(member);

    public void Remove(ServerMember member) => dbContext.ServerMembers.Remove(member);
}
