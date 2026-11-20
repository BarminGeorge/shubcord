using app.Application.Abstractions;
using app.Application.Abstractions.Commands;
using app.Application.Abstractions.Repositories.Write;
using app.Domain.Errors;
using app.Domain.Messages;
using FluentResults;

namespace app.Application.Commands;

public sealed class MessageCommands(
    IMessageRepository messages,
    IAccessService accessService,
    ICurrentUser currentUser,
    TimeProvider timeProvider,
    IUnitOfWork unitOfWork) : IMessageCommands
{
    public async Task<Result<Message>> SendAsync(
        Guid serverId,
        Guid channelId,
        string body,
        CancellationToken cancellationToken)
    {
        var access = await accessService.EnsureCanPostMessageAsync(
            serverId,
            channelId,
            cancellationToken);
        if (access.IsFailed)
            return Result.Fail<Message>(access.Errors);

        var normalizedBody = (body ?? string.Empty).Trim();
        if (normalizedBody.Length == 0)
            return Result.Fail<Message>(DomainErrors.MessageBodyInvalid);

        var message = Message.Create(
            Guid.NewGuid(),
            serverId,
            channelId,
            currentUser.UserId,
            normalizedBody,
            timeProvider.GetUtcNow());

        messages.Add(message);
        await unitOfWork.SaveChangesAsync(cancellationToken);

        return Result.Ok(message);
    }

    public async Task<Result<Message>> EditAsync(
        Guid serverId,
        Guid channelId,
        Guid messageId,
        int expectedRevision,
        string body,
        CancellationToken cancellationToken)
    {
        var access = await accessService.GetMessageForModificationAsync(
            serverId,
            channelId,
            messageId,
            cancellationToken);
        if (access.IsFailed)
            return access;

        var message = access.Value;
        var normalizedBody = (body ?? string.Empty).Trim();
        if (normalizedBody.Length == 0)
            return Result.Fail<Message>(DomainErrors.MessageBodyInvalid);

        var updated = message.Edit(expectedRevision, normalizedBody, timeProvider.GetUtcNow());
        if (updated.IsFailed)
            return Result.Fail<Message>(updated.Errors);

        messages.Update(message, expectedRevision);

        return await unitOfWork.SaveChangesAsync(
            message,
            cancellationToken,
            DomainErrors.MessageVersionConflict);
    }

    public async Task<Result> DeleteAsync(
        Guid serverId,
        Guid channelId,
        Guid messageId,
        int expectedRevision,
        CancellationToken cancellationToken)
    {
        var access = await accessService.GetMessageForModificationAsync(
            serverId,
            channelId,
            messageId,
            cancellationToken);
        if (access.IsFailed)
            return Result.Fail(access.Errors);

        var message = access.Value;
        var deleted = message.Delete(expectedRevision, timeProvider.GetUtcNow());
        if (deleted.IsFailed)
            return deleted;

        messages.Update(message, expectedRevision);

        return await unitOfWork.SaveChangesAsync(
            cancellationToken,
            DomainErrors.MessageVersionConflict);
    }
}
