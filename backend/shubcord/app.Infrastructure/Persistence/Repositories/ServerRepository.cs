using app.Application.Abstractions.Repositories.Write;
using app.Application.Models;
using app.Domain.Servers;
using app.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace app.Infrastructure.Persistence.Repositories;

internal sealed class ServerRepository(AppDbContext dbContext) : IServerRepository
{
    public Task<Server?> GetByIdAsync(Guid serverId, CancellationToken cancellationToken) =>
        dbContext.Servers.FirstOrDefaultAsync(server => server.Id == serverId, cancellationToken);

    public async Task<ServerMembership?> GetWithMembershipAsync(
        Guid serverId,
        Guid userId,
        CancellationToken cancellationToken)
    {
        var access = await dbContext.Servers
            .Where(server => server.Id == serverId)
            .Select(server => new
            {
                Server = server,
                Member = dbContext.ServerMembers.FirstOrDefault(
                    member => member.ServerId == serverId && member.UserId == userId)
            })
            .FirstOrDefaultAsync(cancellationToken);

        return access is null
            ? null
            : new ServerMembership(access.Server, access.Member);
    }

    public void Add(Server server) => dbContext.Servers.Add(server);

    public void Update(Server server) => dbContext.Servers.Update(server);
}
