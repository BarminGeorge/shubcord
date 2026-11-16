using app.Application.Abstractions;
using app.Application.Abstractions.Repositories;
using app.Application.Abstractions.Services;
using app.Domain.Errors;
using app.Domain.Messages;
using app.Domain.Servers;
using FluentResults;

namespace app.Application.Services;

public sealed class MessageService(
    IServerRepository servers,
    IServerMemberRepository members,
    IChannelRepository channels,
    IMessageRepository messages,
    IAccessService accessService,
    ICurrentUser currentUser,
    TimeProvider timeProvider,
    IUnitOfWork unitOfWork) : IMessageService
{
    public async Task<Result<IReadOnlyList<Message>>> GetHistoryAsync(
        Guid serverId,
        Guid channelId,
        (DateTimeOffset CreatedAt, Guid Id)? cursor,
        int limit,
        CancellationToken cancellationToken)
    {
        var access = await EnsureChannelAccessAsync(serverId, channelId, cancellationToken);
        if (access.IsFailed)
            return Result.Fail<IReadOnlyList<Message>>(access.Errors);

        var result = await messages.GetHistoryAsync(
            serverId,
            channelId,
            cursor,
            limit,
            cancellationToken);

        return Result.Ok(result);
    }

    public async Task<Result<Message>> SendAsync(
        Guid serverId,
        Guid channelId,
        string body,
        CancellationToken cancellationToken)
    {
        var access = await EnsureChannelAccessAsync(serverId, channelId, cancellationToken);
        if (access.IsFailed)
            return Result.Fail<Message>(access.Errors);

        var message = Message.Create(
            Guid.NewGuid(),
            serverId,
            channelId,
            currentUser.UserId,
            body.Trim(),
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
        var message = await messages.GetByIdAsync(serverId, channelId, messageId, cancellationToken);
        if (message is null)
            return Result.Fail<Message>(DomainErrors.ResourceNotFound);

        var membership = await members.GetAsync(serverId, currentUser.UserId, cancellationToken);
        var access = accessService.EnsureCanModifyMessage(message, membership);
        if (access.IsFailed)
            return Result.Fail<Message>(access.Errors);

        var revision = message.Revision;
        var edit = message.Edit(expectedRevision, body.Trim(), timeProvider.GetUtcNow());
        if (edit.IsFailed)
            return Result.Fail<Message>(edit.Errors);

        if (message.Revision == revision)
            return Result.Ok(message);

        var updated = await messages.UpdateAsync(message, expectedRevision, cancellationToken);
        if (!updated)
            return Result.Fail<Message>(DomainErrors.MessageVersionConflict);

        await unitOfWork.SaveChangesAsync(cancellationToken);

        return Result.Ok(message);
    }

    public async Task<Result> DeleteAsync(
        Guid serverId,
        Guid channelId,
        Guid messageId,
        int expectedRevision,
        CancellationToken cancellationToken)
    {
        var message = await messages.GetByIdAsync(serverId, channelId, messageId, cancellationToken);
        if (message is null)
            return Result.Fail(DomainErrors.ResourceNotFound);

        var membership = await members.GetAsync(serverId, currentUser.UserId, cancellationToken);
        var access = accessService.EnsureCanModifyMessage(message, membership);
        if (access.IsFailed)
            return access;

        var wasDeleted = message.IsDeleted;
        var delete = message.Delete(expectedRevision, timeProvider.GetUtcNow());
        if (delete.IsFailed)
            return delete;

        if (wasDeleted)
            return Result.Ok();

        var updated = await messages.UpdateAsync(message, expectedRevision, cancellationToken);
        if (!updated)
            return Result.Fail(DomainErrors.MessageVersionConflict);

        await unitOfWork.SaveChangesAsync(cancellationToken);

        return Result.Ok();
    }

    private async Task<Result> EnsureChannelAccessAsync(
        Guid serverId,
        Guid channelId,
        CancellationToken cancellationToken)
    {
        var server = await servers.GetByIdAsync(serverId, cancellationToken);
        if (server is null)
            return Result.Fail(DomainErrors.ResourceNotFound);

        var access = await accessService.EnsureMemberAsync(serverId, cancellationToken);
        if (access.IsFailed)
            return access;

        return await channels.GetByIdAsync(serverId, channelId, cancellationToken) is null
            ? Result.Fail(DomainErrors.ResourceNotFound)
            : Result.Ok();
    }
}
