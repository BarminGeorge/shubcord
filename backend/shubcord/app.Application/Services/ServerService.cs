using app.Application.Abstractions;
using app.Application.Abstractions.Repositories;
using app.Application.Abstractions.Services;
using app.Application.Models;
using app.Domain.Errors;
using app.Domain.Servers;
using FluentResults;

namespace app.Application.Services;

public sealed class ServerService(
    IServerRepository servers,
    IServerMemberRepository members,
    IChannelRepository channels,
    IAuditRepository audit,
    IAccessService accessService,
    ICurrentUser currentUser,
    TimeProvider timeProvider,
    IUnitOfWork unitOfWork) : IServerService
{
    public async Task<Result<IReadOnlyList<Server>>> GetMineAsync(CancellationToken cancellationToken)
    {
        var serverIds = await members.GetServerIdsAsync(currentUser.UserId, cancellationToken);
        if (serverIds.Count == 0)
            return Result.Ok<IReadOnlyList<Server>>(Array.Empty<Server>());

        var result = await servers.GetByIdsAsync(serverIds, cancellationToken);

        return Result.Ok(result);
    }

    public async Task<Result<Server>> CreateAsync(string name, CancellationToken cancellationToken)
    {
        var now = timeProvider.GetUtcNow();
        var creation = Server.Create(
            Guid.NewGuid(),
            currentUser.UserId,
            name.Trim(),
            Guid.NewGuid(),
            now);

        servers.Add(creation.Server);
        members.Add(creation.OwnerMembership);
        channels.Add(creation.DefaultChannel);

        await unitOfWork.SaveChangesAsync(cancellationToken);

        return Result.Ok(creation.Server);
    }

    public async Task<Result<Server>> GetAsync(Guid serverId, CancellationToken cancellationToken)
    {
        var server = await servers.GetByIdAsync(serverId, cancellationToken);
        if (server is null)
            return Result.Fail<Server>(DomainErrors.ResourceNotFound);

        var access = await accessService.EnsureMemberAsync(serverId, cancellationToken);
        if (access.IsFailed)
            return Result.Fail<Server>(access.Errors);

        return Result.Ok(server);
    }

    public async Task<Result<IReadOnlyList<ServerMember>>> GetMembersAsync(
        Guid serverId,
        CancellationToken cancellationToken)
    {
        var server = await servers.GetByIdAsync(serverId, cancellationToken);
        if (server is null)
            return Result.Fail<IReadOnlyList<ServerMember>>(DomainErrors.ResourceNotFound);

        var access = await accessService.EnsureMemberAsync(serverId, cancellationToken);
        if (access.IsFailed)
            return Result.Fail<IReadOnlyList<ServerMember>>(access.Errors);

        var result = await members.GetByServerIdAsync(serverId, cancellationToken);

        return Result.Ok(result);
    }

    public async Task<Result> LeaveAsync(Guid serverId, CancellationToken cancellationToken)
    {
        var server = await servers.GetByIdAsync(serverId, cancellationToken);
        if (server is null)
            return Result.Fail(DomainErrors.ResourceNotFound);

        var membership = await members.GetAsync(serverId, currentUser.UserId, cancellationToken);
        if (membership is null)
            return Result.Fail(DomainErrors.MembershipRequired);

        var access = accessService.EnsureCanLeave(server);
        if (access.IsFailed)
            return access;

        var now = timeProvider.GetUtcNow();
        var leave = membership.Leave(now);
        if (leave.IsFailed)
            return leave;

        members.Remove(membership);

        await unitOfWork.SaveChangesAsync(cancellationToken);

        return Result.Ok();
    }

    public async Task<Result<IReadOnlyList<AuditRecord>>> GetAuditAsync(
        Guid serverId,
        CancellationToken cancellationToken)
    {
        var server = await servers.GetByIdAsync(serverId, cancellationToken);
        if (server is null)
            return Result.Fail<IReadOnlyList<AuditRecord>>(DomainErrors.ResourceNotFound);

        var access = await accessService.EnsureMemberAsync(serverId, cancellationToken);
        if (access.IsFailed)
            return Result.Fail<IReadOnlyList<AuditRecord>>(access.Errors);

        var result = await audit.GetByServerIdAsync(serverId, cancellationToken);

        return Result.Ok(result);
    }
}
