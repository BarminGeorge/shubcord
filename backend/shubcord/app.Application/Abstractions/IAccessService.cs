using app.Application.Models;
using app.Domain.Messages;
using FluentResults;

namespace app.Application.Abstractions;

public interface IAccessService
{
    Task<Result> EnsureMemberAsync(Guid serverId, CancellationToken ct);

    Task<Result> EnsureOwnerAsync(Guid serverId, CancellationToken ct);

    Task<Result<ServerLeaveAccess>> GetMembershipForLeaveAsync(Guid serverId, CancellationToken ct);

    Task<Result> EnsureChannelMemberAsync(Guid serverId, Guid channelId, CancellationToken ct);

    Task<Result<Message>> GetMessageForModificationAsync(
        Guid serverId,
        Guid channelId,
        Guid messageId,
        CancellationToken ct);
}
