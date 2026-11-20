using app.Application.Abstractions;
using app.Application.Abstractions.Repositories.Read;
using app.Application.Models;
using app.Infrastructure.Persistence.ReadModels;
using Microsoft.EntityFrameworkCore;

namespace app.Infrastructure.Persistence.Repositories;

internal sealed class ServerEventRepository(ReadModelDbContext dbContext)
    : IServerEventRepository
{
    public async Task<IReadOnlyList<ServerEventRecord>> GetByServerIdAsync(
        Guid serverId,
        DateTimeOffset? before,
        int limit,
        CancellationToken cancellationToken)
    {
        if (limit <= 0)
            return [];

        var query = dbContext.ServerEvents
            .AsNoTracking()
            .Where(serverEvent => serverEvent.ServerId == serverId);

        if (before is not null)
            query = query.Where(serverEvent => serverEvent.OccurredAt < before);

        return await query
            .OrderByDescending(serverEvent => serverEvent.OccurredAt)
            .ThenByDescending(serverEvent => serverEvent.EventId)
            .Take(limit)
            .Select(serverEvent => new ServerEventRecord(
                serverEvent.EventId,
                serverEvent.ServerId,
                serverEvent.OccurredAt,
                serverEvent.Type,
                serverEvent.ActorId,
                serverEvent.ChannelId,
                serverEvent.Payload))
            .ToListAsync(cancellationToken);
    }
}
