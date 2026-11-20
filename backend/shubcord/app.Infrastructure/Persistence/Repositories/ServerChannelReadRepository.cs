using app.Application.Abstractions.Repositories.Read;
using app.Application.Models;
using app.Infrastructure.Persistence;
using app.Infrastructure.Persistence.ReadModels;
using Microsoft.EntityFrameworkCore;

namespace app.Infrastructure.Persistence.Repositories;

internal sealed class ServerChannelReadRepository(
    AppDbContext dbContext,
    ReadModelDbContext readModelDbContext) : IServerChannelReadRepository
{
    public async Task<IReadOnlyList<ServerChannelRecord>> GetByServerIdAsync(
        Guid serverId,
        CancellationToken cancellationToken) =>
        await GetByServerIdsAsync([serverId], cancellationToken);

    public async Task<IReadOnlyList<ServerChannelRecord>> GetByServerIdsAsync(
        IReadOnlyList<Guid> serverIds,
        CancellationToken cancellationToken)
    {
        if (serverIds.Count == 0)
            return [];

        var channels = await dbContext.Channels
            .AsNoTracking()
            .Where(c => serverIds.Contains(c.ServerId))
            .OrderBy(c => c.CreatedAt)
            .ThenBy(c => c.Id)
            .ToListAsync(cancellationToken);

        var channelIds = channels.Select(c => c.Id).ToList();
        var counters = await readModelDbContext.ChannelMessageCounters
            .AsNoTracking()
            .Where(c => channelIds.Contains(c.ChannelId))
            .ToDictionaryAsync(c => c.ChannelId, cancellationToken);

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

    public Task<bool> NameExistsAsync(Guid serverId, string name, CancellationToken cancellationToken)
    {
        return dbContext.Channels
            .AsNoTracking()
            .AnyAsync(c => c.ServerId == serverId && c.Name == name, cancellationToken);
    }
}
