using app.Application.Abstractions.Repositories.Write;
using app.Application.Models;
using app.Domain.Servers;
using app.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace app.Infrastructure.Persistence.Repositories;

internal sealed class ServerRepository(AppDbContext dbContext) : IServerRepository
{
    public Task<Server?> GetByIdAsync(Guid serverId, CancellationToken ct)
    {
        return dbContext.Servers
            .AsNoTracking()
            .FirstOrDefaultAsync(server => server.Id == serverId, ct);
    }

    public Task<ServerMembership?> GetWithMembershipAsync(Guid serverId, Guid userId, CancellationToken ct)
    {
        return GetWithMembershipAsync(
            dbContext.Servers,
            dbContext.ServerMembers,
            serverId,
            userId,
            ct);
    }

    public void Add(Server server) => dbContext.Servers.Add(server);

    private static async Task<ServerMembership?> GetWithMembershipAsync(
        IQueryable<Server> servers,
        IQueryable<ServerMember> members,
        Guid serverId,
        Guid userId,
        CancellationToken ct)
    {
        var access = await servers
            .Where(server => server.Id == serverId)
            .Select(server => new
            {
                Server = server,
                Member = members.FirstOrDefault(
                    member => member.ServerId == serverId && member.UserId == userId)
            })
            .FirstOrDefaultAsync(ct);

        return access is null
            ? null
            : new ServerMembership(access.Server, access.Member);
    }
}
