using app.Application.Abstractions.Repositories.Read;
using app.Application.Models;
using app.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace app.Infrastructure.Persistence.Repositories;

internal sealed class ChannelMessageReadRepository(AppDbContext dbContext) : IChannelMessageReadRepository
{
    public async Task<IReadOnlyList<ChannelMessageRecord>> GetHistoryAsync(
        Guid serverId,
        Guid channelId,
        (DateTimeOffset CreatedAt, Guid Id)? cursor,
        int limit,
        CancellationToken cancellationToken)
    {
        if (limit <= 0)
            return [];

        var query = dbContext.Messages
            .AsNoTracking()
            .Where(m => m.ServerId == serverId && m.ChannelId == channelId);

        if (cursor is { } c)
        {
            query = query.Where(m =>
                m.CreatedAt < c.CreatedAt
                || (m.CreatedAt == c.CreatedAt && m.Id < c.Id));
        }

        return await query
            .OrderByDescending(m => m.CreatedAt)
            .ThenByDescending(m => m.Id)
            .Take(limit)
            .Join(
                dbContext.UserProfiles.AsNoTracking(),
                m => m.AuthorId,
                up => up.Id,
                (m, up) => new ChannelMessageRecord(
                    m.Id,
                    m.ChannelId,
                    m.ServerId,
                    m.AuthorId,
                    up.DisplayName,
                    m.Body,
                    m.CreatedAt,
                    m.EditedAt,
                    m.DeletedAt,
                    m.Revision))
            .ToListAsync(cancellationToken);
    }
}
