using app.Application.Abstractions.Repositories.Write;
using app.Application.Models;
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

    public async Task<MessageAccess?> GetForModificationAsync(
        Guid serverId,
        Guid channelId,
        Guid messageId,
        Guid userId,
        CancellationToken cancellationToken)
    {
        var access = await dbContext.Channels
            .AsNoTracking()
            .Where(channel => channel.ServerId == serverId && channel.Id == channelId)
            .Select(channel => new
            {
                Membership = dbContext.ServerMembers
                    .AsNoTracking()
                    .FirstOrDefault(member =>
                        member.ServerId == serverId && member.UserId == userId),
                Message = dbContext.Messages
                    .AsNoTracking()
                    .FirstOrDefault(message =>
                        message.ServerId == serverId
                        && message.ChannelId == channelId
                        && message.Id == messageId)
            })
            .FirstOrDefaultAsync(cancellationToken);

        return access is null
            ? null
            : new MessageAccess(access.Message, access.Membership);
    }

    public void Add(Message message) => dbContext.Messages.Add(message);

    public void Update(Message message, int expectedRevision)
    {
        var entry = dbContext.Entry(message);
        if (entry.State == EntityState.Detached)
        {
            dbContext.Messages.Attach(message);
            entry.State = EntityState.Modified;
        }

        entry.OriginalValues[nameof(Message.Revision)] = expectedRevision;
    }
}
