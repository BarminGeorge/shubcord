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
    ICurrentUser currentUser,
    TimeProvider timeProvider,
    IUnitOfWork unitOfWork) : IServerCommands
{
    public async Task<Result<Server>> CreateAsync(string name, CancellationToken cancellationToken)
    {
        var normalizedName = (name ?? string.Empty).Trim();
        if (normalizedName.Length is 0 or > 100)
            return Result.Fail<Server>(DomainErrors.ServerNameInvalid);

        var now = timeProvider.GetUtcNow();
        var creation = Server.Create(
            Guid.NewGuid(),
            currentUser.UserId,
            normalizedName,
            Guid.NewGuid(),
            now);

        servers.Add(creation.Server);
        members.Add(creation.OwnerMembership);
        channels.Add(creation.DefaultChannel);

        await unitOfWork.SaveChangesAsync(cancellationToken);

        return Result.Ok(creation.Server);
    }

    public async Task<Result> LeaveAsync(Guid serverId, CancellationToken cancellationToken)
    {
        var access = await accessService.GetMembershipForLeaveAsync(serverId, cancellationToken);
        if (access.IsFailed)
            return Result.Fail(access.Errors);

        var now = timeProvider.GetUtcNow();
        var leave = access.Value.Member.Leave(access.Value.Server, now);
        if (leave.IsFailed)
            return leave;

        members.Remove(access.Value.Member);
        await unitOfWork.SaveChangesAsync(cancellationToken);

        return Result.Ok();
    }
}
