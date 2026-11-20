using app.Application.Abstractions;
using app.Application.Abstractions.Repositories.Write;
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
    ICurrentUser currentUser) : IAccessService
{
    public async Task<Result> EnsureMemberAsync(Guid serverId, CancellationToken cancellationToken)
    {
        var access = await servers.GetWithMembershipAsync(
            serverId,
            currentUser.UserId,
            cancellationToken);

        if (access is null)
            return Result.Fail(DomainErrors.ResourceNotFound);

        return access.Member is null
            ? Result.Fail(DomainErrors.MembershipRequired)
            : Result.Ok();
    }

    public async Task<Result<Server>> GetServerForMemberAsync(
        Guid serverId,
        CancellationToken cancellationToken)
    {
        var access = await servers.GetWithMembershipAsync(
            serverId,
            currentUser.UserId,
            cancellationToken);

        if (access is null)
            return Result.Fail<Server>(DomainErrors.ResourceNotFound);

        return access.Member is null
            ? Result.Fail<Server>(DomainErrors.MembershipRequired)
            : Result.Ok(access.Server);
    }

    public async Task<Result> EnsureOwnerAsync(Guid serverId, CancellationToken cancellationToken)
    {
        var server = await servers.GetByIdAsync(serverId, cancellationToken);
        if (server is null)
            return Result.Fail(DomainErrors.ResourceNotFound);

        return ServerAccessPolicy.EnsureOwner(server, currentUser.UserId);
    }

    public Task<Result> EnsureCanCreateChannelAsync(
        Guid serverId,
        CancellationToken cancellationToken) =>
        EnsureOwnerAsync(serverId, cancellationToken);

    public Task<Result> EnsureCanCreateInviteAsync(
        Guid serverId,
        CancellationToken cancellationToken) =>
        EnsureOwnerAsync(serverId, cancellationToken);

    public async Task<Result<ServerLeaveAccess>> GetMembershipForLeaveAsync(
        Guid serverId,
        CancellationToken cancellationToken)
    {
        var access = await servers.GetWithMembershipAsync(
            serverId,
            currentUser.UserId,
            cancellationToken);

        if (access is null)
            return Result.Fail<ServerLeaveAccess>(DomainErrors.ResourceNotFound);

        if (access.Member is null)
            return Result.Fail<ServerLeaveAccess>(DomainErrors.MembershipRequired);

        return Result.Ok(new ServerLeaveAccess(access.Server, access.Member));
    }

    public async Task<Result> EnsureCanPostMessageAsync(
        Guid serverId,
        Guid channelId,
        CancellationToken cancellationToken) =>
        await EnsureChannelAccessAsync(serverId, channelId, cancellationToken);

    public async Task<Result> EnsureCanViewChannelAsync(
        Guid serverId,
        Guid channelId,
        CancellationToken cancellationToken) =>
        await EnsureChannelAccessAsync(serverId, channelId, cancellationToken);

    public async Task<Result<Message>> GetMessageForModificationAsync(
        Guid serverId,
        Guid channelId,
        Guid messageId,
        CancellationToken cancellationToken)
    {
        var access = await messages.GetForModificationAsync(
            serverId,
            channelId,
            messageId,
            currentUser.UserId,
            cancellationToken);

        if (access is null)
            return Result.Fail<Message>(DomainErrors.ResourceNotFound);

        if (access.Membership is null)
            return Result.Fail<Message>(DomainErrors.MembershipRequired);

        if (access.Message is null)
            return Result.Fail<Message>(DomainErrors.ResourceNotFound);

        var check = ServerAccessPolicy.EnsureCanModifyMessage(access.Message, access.Membership);
        return check.IsFailed
            ? Result.Fail<Message>(check.Errors)
            : Result.Ok(access.Message);
    }

    private async Task<Result> EnsureChannelAccessAsync(
        Guid serverId,
        Guid channelId,
        CancellationToken cancellationToken)
    {
        var access = await channels.GetAccessAsync(
            serverId,
            channelId,
            currentUser.UserId,
            cancellationToken);

        if (access is null)
            return Result.Fail(DomainErrors.ResourceNotFound);

        return access.IsMember
            ? Result.Ok()
            : Result.Fail(DomainErrors.MembershipRequired);
    }
}
