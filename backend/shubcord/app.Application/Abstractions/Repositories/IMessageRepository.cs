using app.Domain.Messages;

namespace app.Application.Abstractions.Repositories;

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
        (DateTimeOffset CreatedAt, Guid Id)? cursor,
        int limit,
        CancellationToken cancellationToken);

    void Add(Message message);

    Task<bool> UpdateAsync(Message message, int expectedRevision, CancellationToken cancellationToken);
}
