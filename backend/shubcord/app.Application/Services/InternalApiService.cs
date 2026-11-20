using app.Application.Abstractions;
using app.Application.Abstractions.Repositories.Read;
using app.Application.Abstractions.Repositories.Write;
using app.Application.Errors;
using app.Application.Models;
using app.Domain.Channels;
using FluentResults;

namespace app.Application.Services;

public sealed class InternalApiService(
    IUserProfileReadRepository profiles,
    IServerRepository servers,
    IServerMemberReadRepository members,
    IChannelRepository channels) : IUserDirectory, IServerAccessQueries, IChannelDirectory
{
    public async Task<Result<Guid>> ResolveUserAsync(string issuer, string subject, CancellationToken ct)
    {
        var profile = await profiles.GetByIdentityAsync(issuer, subject, ct);

        return profile is null
            ? Result.Fail<Guid>(ApplicationErrors.ResourceNotFound)
            : Result.Ok(profile.Id);
    }

    public async Task<Result<IReadOnlyList<Guid>>> GetUserServersAsync(Guid userId, CancellationToken ct)
    {
        if (await profiles.GetByIdAsync(userId, ct) is null)
            return Result.Fail<IReadOnlyList<Guid>>(ApplicationErrors.ResourceNotFound);

        var result = await members.GetServerIdsAsync(userId, ct);

        return Result.Ok(result);
    }

    public async Task<Result<MemberStatus>> GetMemberStatusAsync(Guid serverId, Guid userId, CancellationToken ct)
    {
        var access = await servers.GetWithMembershipAsync(serverId, userId, ct);
        if (access is null)
            return Result.Fail<MemberStatus>(ApplicationErrors.ResourceNotFound);

        var status = new MemberStatus(access.Member is not null, access.Server.IsOwner(userId));

        return Result.Ok(status);
    }

    public async Task<Result<Channel>> GetChannelAsync(Guid serverId, Guid channelId, CancellationToken ct)
    {
        var channel = await channels.GetByIdAsync(serverId, channelId, ct);

        return channel is null
            ? Result.Fail<Channel>(ApplicationErrors.ResourceNotFound)
            : Result.Ok(channel);
    }
}
