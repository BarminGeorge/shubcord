using app.Application.Abstractions.Repositories.Write;
using app.Domain.Servers;
using app.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace app.Infrastructure.Persistence.Repositories;

internal sealed class ServerMemberRepository(AppDbContext dbContext) : IServerMemberRepository
{
    public Task<ServerMember?> GetAsync(Guid serverId, Guid userId, CancellationToken ct)
    {
        return dbContext.ServerMembers.AsNoTracking().FirstOrDefaultAsync(
            member => member.ServerId == serverId && member.UserId == userId,
            ct);
    }

    public void Add(ServerMember member) => dbContext.ServerMembers.Add(member);

    public void Remove(ServerMember member) => dbContext.ServerMembers.Remove(member);
}
