using app.Application.Abstractions.Repositories;
using app.Domain.Servers;
using app.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace app.Infrastructure.Persistence.Repositories;

internal sealed class ServerRepository(AppDbContext dbContext) : IServerRepository
{
    public Task<Server?> GetByIdAsync(Guid serverId, CancellationToken cancellationToken) =>
        dbContext.Servers.FirstOrDefaultAsync(server => server.Id == serverId, cancellationToken);

    public async Task<IReadOnlyList<Server>> GetByIdsAsync(
        IReadOnlyCollection<Guid> serverIds,
        CancellationToken cancellationToken)
    {
        if (serverIds.Count == 0)
            return Array.Empty<Server>();

        return await dbContext.Servers
            .AsNoTracking()
            .Where(server => serverIds.Contains(server.Id))
            .ToListAsync(cancellationToken);
    }

    public void Add(Server server) => dbContext.Servers.Add(server);

    public void Update(Server server) => dbContext.Servers.Update(server);
}
