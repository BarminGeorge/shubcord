using app.Application.Abstractions.Repositories;
using app.Domain.Messages;
using app.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace app.Infrastructure.Persistence.Repositories;

internal sealed class MessageRepository(AppDbContext dbContext) : IMessageRepository
{
    public Task<Message?> GetByIdAsync(
        Guid serverId,
        Guid channelId,
        Guid messageId,
        CancellationToken cancellationToken) =>
        dbContext.Messages.FirstOrDefaultAsync(
            message => message.ServerId == serverId
                && message.ChannelId == channelId
                && message.Id == messageId,
            cancellationToken);

    public async Task<IReadOnlyList<Message>> GetHistoryAsync(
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
            .Where(message => message.ServerId == serverId && message.ChannelId == channelId);

        if (cursor is { } c)
        {
            query = query.Where(message =>
                message.CreatedAt < c.CreatedAt
                || (message.CreatedAt == c.CreatedAt && message.Id < c.Id));
        }

        return await query
            .OrderByDescending(message => message.CreatedAt)
            .ThenByDescending(message => message.Id)
            .Take(limit)
            .ToListAsync(cancellationToken);
    }

    public void Add(Message message) => dbContext.Messages.Add(message);

    public Task<bool> UpdateAsync(Message message, int expectedRevision, CancellationToken cancellationToken)
    {
        var entry = dbContext.Entry(message);
        if (entry.State == EntityState.Detached)
        {
            dbContext.Messages.Attach(message);
            entry.State = EntityState.Modified;
        }

        entry.OriginalValues[nameof(Message.Revision)] = expectedRevision;
        return Task.FromResult(true);
    }
}
