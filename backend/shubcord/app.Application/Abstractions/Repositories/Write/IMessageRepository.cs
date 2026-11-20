using app.Application.Models;
using app.Domain.Messages;

namespace app.Application.Abstractions.Repositories.Write;

public interface IMessageRepository
{
    Task<Message?> GetByIdAsync(
        Guid serverId,
        Guid channelId,
        Guid messageId,
        CancellationToken cancellationToken);

    Task<MessageAccess?> GetForModificationAsync(
        Guid serverId,
        Guid channelId,
        Guid messageId,
        Guid userId,
        CancellationToken cancellationToken);

    void Add(Message message);

    void Update(Message message, int expectedRevision);
}
