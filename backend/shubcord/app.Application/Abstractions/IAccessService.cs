using app.Application.Models;
using app.Domain.Messages;
using app.Domain.Servers;
using FluentResults;

namespace app.Application.Abstractions;

public interface IAccessService
{
    Task<Result> EnsureMemberAsync(Guid serverId, CancellationToken cancellationToken);

    Task<Result<Server>> GetServerForMemberAsync(Guid serverId, CancellationToken cancellationToken);

    Task<Result> EnsureOwnerAsync(Guid serverId, CancellationToken cancellationToken);

    Task<Result> EnsureCanCreateChannelAsync(Guid serverId, CancellationToken cancellationToken);

    Task<Result> EnsureCanCreateInviteAsync(Guid serverId, CancellationToken cancellationToken);

    Task<Result<ServerLeaveAccess>> GetMembershipForLeaveAsync(Guid serverId, CancellationToken cancellationToken);

    Task<Result> EnsureCanPostMessageAsync(
        Guid serverId,
        Guid channelId,
        CancellationToken cancellationToken);

    Task<Result> EnsureCanViewChannelAsync(
        Guid serverId,
        Guid channelId,
        CancellationToken cancellationToken);

    Task<Result<Message>> GetMessageForModificationAsync(
        Guid serverId,
        Guid channelId,
        Guid messageId,
        CancellationToken cancellationToken);
}
