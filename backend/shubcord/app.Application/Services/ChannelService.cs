using app.Application.Abstractions;
using app.Application.Models;
using app.Domain.Channels;
using app.Domain.Errors;
using app.Domain.Repositories;
using app.Domain.Servers;
using FluentResults;

namespace app.Application.Services;

public sealed class ChannelService(
    IServerRepository servers,
    IServerMemberRepository members,
    IChannelRepository channels,
    IAuditRepository audit,
    ICurrentUser currentUser,
    IClock clock,
    IUnitOfWork unitOfWork) : IChannelService
{
    public async Task<Result<IReadOnlyList<Channel>>> GetAsync(
        Guid serverId,
        CancellationToken cancellationToken)
    {
        var server = await servers.GetByIdAsync(serverId, cancellationToken);
        if (server is null)
            return Result.Fail<IReadOnlyList<Channel>>(DomainErrors.ResourceNotFound);

        if (!await members.IsMemberAsync(serverId, currentUser.UserId, cancellationToken))
            return Result.Fail<IReadOnlyList<Channel>>(DomainErrors.MembershipRequired);

        var result = await channels.GetByServerIdAsync(serverId, cancellationToken);

        return Result.Ok(result);
    }

    public async Task<Result<Channel>> CreateAsync(
        Guid serverId,
        string name,
        CancellationToken cancellationToken)
    {
        var server = await servers.GetByIdAsync(serverId, cancellationToken);
        if (server is null)
            return Result.Fail<Channel>(DomainErrors.ResourceNotFound);

        var access = ServerAccessPolicy.EnsureOwner(server, currentUser.UserId);
        if (access.IsFailed)
            return Result.Fail<Channel>(access.Errors);

        var normalizedName = name.Trim();
        if (await channels.NameExistsAsync(serverId, normalizedName, cancellationToken))
            return Result.Fail<Channel>(DomainErrors.ChannelNameTaken);

        var now = clock.UtcNow;
        var channel = Channel.Create(
            Guid.NewGuid(),
            serverId,
            normalizedName,
            currentUser.UserId,
            now);

        channels.Add(channel);
        audit.Add(new AuditRecord(
            Guid.NewGuid(),
            serverId,
            "channel.created",
            currentUser.UserId,
            now));

        await unitOfWork.SaveChangesAsync(cancellationToken);

        return Result.Ok(channel);
    }
}
