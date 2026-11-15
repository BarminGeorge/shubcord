using app.Domain.Messages;
using FluentResults;

namespace app.Application.Abstractions;

public interface IMessageService
{
    Task<Result<IReadOnlyList<Message>>> GetHistoryAsync(
        Guid serverId,
        Guid channelId,
        DateTimeOffset? beforeCreatedAt,
        Guid? beforeId,
        int limit,
        CancellationToken cancellationToken);

    Task<Result<Message>> SendAsync(
        Guid serverId,
        Guid channelId,
        string body,
        CancellationToken cancellationToken);

    Task<Result<Message>> EditAsync(
        Guid serverId,
        Guid channelId,
        Guid messageId,
        int expectedRevision,
        string body,
        CancellationToken cancellationToken);

    Task<Result> DeleteAsync(
        Guid serverId,
        Guid channelId,
        Guid messageId,
        int expectedRevision,
        CancellationToken cancellationToken);
}
