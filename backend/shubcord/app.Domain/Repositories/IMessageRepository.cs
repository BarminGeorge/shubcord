using app.Domain.Messages;

namespace app.Domain.Repositories;

public interface IMessageRepository
{
    Task<Message?> GetByIdAsync(
        Guid serverId,
        Guid channelId,
        Guid messageId,
        CancellationToken cancellationToken);

    Task<IReadOnlyList<Message>> GetHistoryAsync(
        Guid serverId,
        Guid channelId,
        DateTimeOffset? before,
        int limit,
        CancellationToken cancellationToken);

    void Add(Message message);

    void Update(Message message);
}
