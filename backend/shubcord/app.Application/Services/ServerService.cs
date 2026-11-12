using app.Application.Abstractions;
using app.Application.Models;
using app.Domain.Errors;
using app.Domain.Repositories;
using app.Domain.Servers;
using FluentResults;

namespace app.Application.Services;

public sealed class ServerService(
    IServerRepository servers,
    IServerMemberRepository members,
    IChannelRepository channels,
    IAuditRepository audit,
    ICurrentUser currentUser,
    IClock clock,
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
        var now = clock.UtcNow;
        var creation = Server.Create(
            Guid.NewGuid(),
            currentUser.UserId,
            name.Trim(),
            Guid.NewGuid(),
            now);

        servers.Add(creation.Server);
        members.Add(creation.OwnerMembership);
        channels.Add(creation.DefaultChannel);
        audit.Add(new AuditRecord(
            Guid.NewGuid(),
            creation.Server.Id,
            "server.created",
            currentUser.UserId,
            now));

        await unitOfWork.SaveChangesAsync(cancellationToken);

        return Result.Ok(creation.Server);
    }

    public async Task<Result<Server>> GetAsync(Guid serverId, CancellationToken cancellationToken)
    {
        var server = await servers.GetByIdAsync(serverId, cancellationToken);
        if (server is null)
            return Result.Fail<Server>(DomainErrors.ResourceNotFound);

        if (!await members.IsMemberAsync(serverId, currentUser.UserId, cancellationToken))
            return Result.Fail<Server>(DomainErrors.MembershipRequired);

        return Result.Ok(server);
    }

    public async Task<Result<IReadOnlyList<ServerMember>>> GetMembersAsync(
        Guid serverId,
        CancellationToken cancellationToken)
    {
        var server = await servers.GetByIdAsync(serverId, cancellationToken);
        if (server is null)
            return Result.Fail<IReadOnlyList<ServerMember>>(DomainErrors.ResourceNotFound);

        if (!await members.IsMemberAsync(serverId, currentUser.UserId, cancellationToken))
            return Result.Fail<IReadOnlyList<ServerMember>>(DomainErrors.MembershipRequired);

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

        var now = clock.UtcNow;
        var leave = membership.Leave(server, now);
        if (leave.IsFailed)
            return leave;

        members.Remove(membership);
        audit.Add(new AuditRecord(
            Guid.NewGuid(),
            serverId,
            "member.left",
            currentUser.UserId,
            now));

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

        if (!await members.IsMemberAsync(serverId, currentUser.UserId, cancellationToken))
            return Result.Fail<IReadOnlyList<AuditRecord>>(DomainErrors.MembershipRequired);

        var result = await audit.GetByServerIdAsync(serverId, cancellationToken);

        return Result.Ok(result);
    }
}
