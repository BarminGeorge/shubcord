using app.Application.Abstractions;
using app.Application.Abstractions.Commands;
using app.Application.Abstractions.Repositories.Write;
using app.Application.Errors;
using app.Domain.Errors;
using app.Domain.Messages;
using FluentResults;

namespace app.Application.Commands;

public sealed class MessageCommands(
    IMessageRepository messages,
    IAccessService accessService,
    ICurrentUserProfile currentUser,
    TimeProvider timeProvider,
    IUnitOfWork unitOfWork) : IMessageCommands
{
    public async Task<Result<Message>> SendAsync(Guid serverId, Guid channelId, string body, CancellationToken ct)
    {
        var access = await accessService.EnsureChannelMemberAsync(serverId, channelId, ct);
        if (access.IsFailed)
            return Result.Fail<Message>(access.Errors);

        var normalizedBody = (body ?? string.Empty).Trim();

        var user = await currentUser.GetUserIdAsync(ct);
        if (user.IsFailed)
            return Result.Fail<Message>(user.Errors);

        var message = Message.Create(
            Guid.NewGuid(),
            serverId,
            channelId,
            user.Value,
            normalizedBody,
            timeProvider.GetUtcNow());

        messages.Add(message);

        return await unitOfWork.SaveAsync(message, ct);
    }

    public async Task<Result<Message>> EditAsync(
        Guid serverId,
        Guid channelId,
        Guid messageId,
        int expectedRevision,
        string body,
        CancellationToken ct)
    {
        var access = await accessService.GetMessageForModificationAsync(serverId, channelId, messageId, ct);
        if (access.IsFailed)
            return access;

        var message = access.Value;
        var normalizedBody = (body ?? string.Empty).Trim();
        var revisionBefore = message.Revision;

        var updated = message.Edit(expectedRevision, normalizedBody, timeProvider.GetUtcNow());
        if (updated.IsFailed)
            return Result.Fail<Message>(updated.Errors);

        if (message.Revision == revisionBefore)
            return Result.Ok(message);

        messages.Update(message, expectedRevision);

        return (await unitOfWork.SaveAsync(message, ct))
            .MapConcurrencyConflictTo(DomainErrors.MessageVersionConflict);
    }

    public async Task<Result> DeleteAsync(Guid serverId, Guid channelId, Guid messageId, int expectedRevision, CancellationToken ct)
    {
        var access = await accessService.GetMessageForModificationAsync(serverId, channelId, messageId, ct);
        if (access.IsFailed)
            return Result.Fail(access.Errors);

        var message = access.Value;
        var revisionBefore = message.Revision;

        var deleted = message.Delete(expectedRevision, timeProvider.GetUtcNow());
        if (deleted.IsFailed)
            return deleted;

        if (message.Revision == revisionBefore)
            return Result.Ok();

        messages.Update(message, expectedRevision);

        return (await unitOfWork.SaveChangesAsync(ct))
            .MapConcurrencyConflictTo(DomainErrors.MessageVersionConflict);
    }
}
