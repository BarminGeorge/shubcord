using app.Application.Abstractions;
using app.Application.Abstractions.Repositories.Write;
using app.Application.Errors;
using app.Application.Models;
using app.Domain.Errors;
using app.Domain.Messages;
using app.Domain.Servers;
using FluentResults;

namespace app.Application.Services;

public sealed class AccessService(
    IServerRepository servers,
    IChannelRepository channels,
    IMessageRepository messages,
    ICurrentUserProfile currentUser) : IAccessService
{
    public async Task<Result> EnsureMemberAsync(Guid serverId, CancellationToken ct)
    {
        var user = await currentUser.GetUserIdAsync(ct);
        if (user.IsFailed)
            return Result.Fail(user.Errors);

        var access = await servers.GetWithMembershipAsync(serverId, user.Value, ct);

        if (access is null)
            return Result.Fail(ApplicationErrors.ResourceNotFound);

        return access.Member is null
            ? Result.Fail(DomainErrors.MembershipRequired)
            : Result.Ok();
    }

    public async Task<Result> EnsureOwnerAsync(Guid serverId, CancellationToken ct)
    {
        var user = await currentUser.GetUserIdAsync(ct);
        if (user.IsFailed)
            return Result.Fail(user.Errors);

        var server = await servers.GetByIdAsync(serverId, ct);
        if (server is null)
            return Result.Fail(ApplicationErrors.ResourceNotFound);

        return ServerAccessPolicy.EnsureOwner(server, user.Value);
    }

    public async Task<Result<ServerLeaveAccess>> GetMembershipForLeaveAsync(Guid serverId, CancellationToken ct)
    {
        var user = await currentUser.GetUserIdAsync(ct);
        if (user.IsFailed)
            return Result.Fail<ServerLeaveAccess>(user.Errors);

        var access = await servers.GetWithMembershipAsync(serverId, user.Value, ct);

        if (access is null)
            return Result.Fail<ServerLeaveAccess>(ApplicationErrors.ResourceNotFound);

        if (access.Member is null)
            return Result.Fail<ServerLeaveAccess>(DomainErrors.MembershipRequired);

        return Result.Ok(new ServerLeaveAccess(access.Server, access.Member));
    }

    public async Task<Result> EnsureChannelMemberAsync(Guid serverId, Guid channelId, CancellationToken ct)
    {
        var user = await currentUser.GetUserIdAsync(ct);
        if (user.IsFailed)
            return Result.Fail(user.Errors);

        var access = await channels.GetAccessAsync(serverId, channelId, user.Value, ct);

        if (access is null)
            return Result.Fail(ApplicationErrors.ResourceNotFound);

        return access.IsMember
            ? Result.Ok()
            : Result.Fail(DomainErrors.MembershipRequired);
    }

    public async Task<Result<Message>> GetMessageForModificationAsync(
        Guid serverId,
        Guid channelId,
        Guid messageId,
        CancellationToken ct)
    {
        var user = await currentUser.GetUserIdAsync(ct);
        if (user.IsFailed)
            return Result.Fail<Message>(user.Errors);

        var access = await messages.GetForModificationAsync(serverId, channelId, messageId, user.Value, ct);

        if (access is null)
            return Result.Fail<Message>(ApplicationErrors.ResourceNotFound);

        if (access.Membership is null)
            return Result.Fail<Message>(DomainErrors.MembershipRequired);

        if (access.Message is null)
            return Result.Fail<Message>(ApplicationErrors.ResourceNotFound);

        var check = ServerAccessPolicy.EnsureCanModifyMessage(access.Message, access.Membership);
        return check.IsFailed
            ? Result.Fail<Message>(check.Errors)
            : Result.Ok(access.Message);
    }
}
