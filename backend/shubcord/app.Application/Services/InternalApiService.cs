using app.Application.Abstractions;
using app.Application.Abstractions.Repositories;
using app.Application.Abstractions.Services;
using app.Application.Models;
using app.Domain.Channels;
using app.Domain.Errors;
using FluentResults;

namespace app.Application.Services;

public sealed class InternalApiService(
    IUserProfileRepository profiles,
    IServerRepository servers,
    IServerMemberRepository members,
    IChannelRepository channels) : IInternalApiService
{
    public async Task<Result<Guid>> ResolveUserAsync(
        string issuer,
        string subject,
        CancellationToken cancellationToken)
    {
        var profile = await profiles.GetByIdentityAsync(issuer, subject, cancellationToken);

        return profile is null
            ? Result.Fail<Guid>(DomainErrors.ResourceNotFound)
            : Result.Ok(profile.Id);
    }

    public async Task<Result<IReadOnlyList<Guid>>> GetUserServersAsync(
        Guid userId,
        CancellationToken cancellationToken)
    {
        if (await profiles.GetByIdAsync(userId, cancellationToken) is null)
            return Result.Fail<IReadOnlyList<Guid>>(DomainErrors.ResourceNotFound);

        var result = await members.GetServerIdsAsync(userId, cancellationToken);

        return Result.Ok(result);
    }

    public async Task<Result<MemberStatus>> GetMemberStatusAsync(
        Guid serverId,
        Guid userId,
        CancellationToken cancellationToken)
    {
        var server = await servers.GetByIdAsync(serverId, cancellationToken);
        var status = new MemberStatus(
            server is not null && await members.IsMemberAsync(serverId, userId, cancellationToken),
            server is not null && server.IsOwner(userId));

        return Result.Ok(status);
    }

    public async Task<Result<Channel>> GetChannelAsync(
        Guid serverId,
        Guid channelId,
        CancellationToken cancellationToken)
    {
        var channel = await channels.GetByIdAsync(serverId, channelId, cancellationToken);

        return channel is null
            ? Result.Fail<Channel>(DomainErrors.ResourceNotFound)
            : Result.Ok(channel);
    }
}
