using app.Domain.Messages;
using FluentResults;

namespace app.Application.Abstractions.Commands;

public interface IMessageCommands
{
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
