using app.Application.Abstractions.Repositories.Read;
using app.Application.Models;
using app.Infrastructure.Persistence.ReadModels;
using Microsoft.EntityFrameworkCore;

namespace app.Infrastructure.Persistence.Repositories.Read;

internal sealed class ServerChannelReadRepository(
    AppDbContext dbContext,
    ReadModelDbContext readModelDbContext) : IServerChannelReadRepository
{
    public async Task<IReadOnlyList<ServerChannelRecord>> GetByServerIdAsync(Guid serverId, CancellationToken ct)
    {
        return await GetByServerIdsAsync([serverId], ct);
    }

    public async Task<IReadOnlyList<ServerChannelRecord>> GetByServerIdsAsync(
        IReadOnlyList<Guid> serverIds,
        CancellationToken ct)
    {
        if (serverIds.Count == 0)
            return [];

        var channels = await dbContext.Channels
            .AsNoTracking()
            .Where(c => serverIds.Contains(c.ServerId))
            .OrderBy(c => c.CreatedAt)
            .ThenBy(c => c.Id)
            .Select(c => new
            {
                c.Id,
                c.ServerId,
                c.Name,
                c.CreatedAt
            })
            .ToListAsync(ct);

        if (channels.Count == 0)
            return [];

        var counters = await readModelDbContext.ChannelMessageCounters
            .AsNoTracking()
            .Where(c => serverIds.Contains(c.ServerId))
            .ToDictionaryAsync(c => c.ChannelId, ct);

        return channels.Select(c =>
        {
            counters.TryGetValue(c.Id, out var counter);
            return new ServerChannelRecord(
                c.Id,
                c.ServerId,
                c.Name,
                c.CreatedAt,
                counter?.TotalCount ?? 0,
                counter?.ActiveCount ?? 0);
        }).ToList();
    }
}
