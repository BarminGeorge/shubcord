using app.Domain.Messages;
using app.Domain.Repositories;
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
        DateTimeOffset? before,
        int limit,
        CancellationToken cancellationToken)
    {
        if (limit <= 0)
            return Array.Empty<Message>();

        var query = dbContext.Messages
            .AsNoTracking()
            .Where(message => message.ServerId == serverId && message.ChannelId == channelId);

        if (before is not null)
            query = query.Where(message => message.CreatedAt < before);

        return await query
            .OrderByDescending(message => message.CreatedAt)
            .ThenByDescending(message => message.Id)
            .Take(limit)
            .ToListAsync(cancellationToken);
    }

    public void Add(Message message) => dbContext.Messages.Add(message);

    public void Update(Message message) => dbContext.Messages.Update(message);
}
