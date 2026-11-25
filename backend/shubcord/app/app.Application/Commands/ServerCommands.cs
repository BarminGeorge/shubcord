using app.Application.Abstractions;
using app.Application.Abstractions.Commands;
using app.Application.Abstractions.Repositories.Write;
using app.Domain.Errors;
using app.Domain.Servers;
using FluentResults;

namespace app.Application.Commands;

public sealed class ServerCommands(
    IServerRepository servers,
    IServerMemberRepository members,
    IChannelRepository channels,
    IAccessService accessService,
    ICurrentUserProfile currentUser,
    TimeProvider timeProvider,
    IUnitOfWork unitOfWork) : IServerCommands
{
    public async Task<Result<Server>> CreateAsync(string name, CancellationToken ct)
    {
        var normalizedName = (name ?? string.Empty).Trim();

        var user = await currentUser.GetUserIdAsync(ct);
        if (user.IsFailed)
            return Result.Fail<Server>(user.Errors);

        var now = timeProvider.GetUtcNow();
        var creation = ServerFactory.Create(Guid.NewGuid(), user.Value, normalizedName, Guid.NewGuid(), now);

        servers.Add(creation.Server);
        members.Add(creation.OwnerMembership);
        channels.Add(creation.DefaultChannel);

        return await unitOfWork.SaveAsync(creation.Server, ct);
    }

    public async Task<Result> LeaveAsync(Guid serverId, CancellationToken ct)
    {
        var access = await accessService.GetMembershipForLeaveAsync(serverId, ct);
        if (access.IsFailed)
            return Result.Fail(access.Errors);

        var now = timeProvider.GetUtcNow();
        var leave = access.Value.Member.Leave(access.Value.Server, now);
        if (leave.IsFailed)
            return leave;

        members.Remove(access.Value.Member);

        return await unitOfWork.SaveChangesAsync(ct);
    }
}
