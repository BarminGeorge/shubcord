using app.Domain.Messages;

namespace app.Application.Abstractions;

public interface IMessageRepository
{
    Task<Message?> GetByIdAsync(
        Guid serverId,
        Guid channelId,
        Guid messageId,
        CancellationToken cancellationToken);

    /// <summary>
    /// Возвращает сообщения канала до курсора (beforeCreatedAt, beforeId), отсортированные по (CreatedAt, Id) по убыванию.
    /// </summary>
    Task<IReadOnlyList<Message>> GetHistoryAsync(
        Guid serverId,
        Guid channelId,
        DateTimeOffset? beforeCreatedAt,
        Guid? beforeId,
        int limit,
        CancellationToken cancellationToken);

    void Add(Message message);

    /// <summary>
    /// Атомарно обновляет сообщение, проверяя, что текущая ревизия в хранилище равна expectedRevision.
    /// Возвращает true при успешной записи и false при конфликте версий.
    /// </summary>
    Task<bool> UpdateAsync(Message message, int expectedRevision, CancellationToken cancellationToken);
}
