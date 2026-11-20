using app.Application.Abstractions;
using app.Application.Abstractions.Queries;
using app.Application.Abstractions.Repositories.Read;
using app.Application.Models;
using app.Domain.Servers;
using FluentResults;

namespace app.Application.Queries;

public sealed class ServerQueries(
    IUserServerReadRepository userServers,
    IServerMemberReadRepository members,
    IServerJournalReadRepository journal,
    IServerChannelReadRepository channelReads,
    IAccessService accessService,
    ICurrentUser currentUser) : IServerQueries
{
    public async Task<Result<IReadOnlyList<UserServerRecord>>> GetMineAsync(CancellationToken cancellationToken)
    {
        var result = await userServers.GetByUserIdAsync(currentUser.UserId, cancellationToken);
        return Result.Ok(result);
    }

    public async Task<Result<IReadOnlyList<UserServerWithChannelsRecord>>> GetMineWithChannelsAsync(
        CancellationToken cancellationToken)
    {
        var servers = await userServers.GetByUserIdAsync(currentUser.UserId, cancellationToken);
        var channels = await channelReads.GetByServerIdsAsync(
            servers.Select(server => server.Id).ToArray(),
            cancellationToken);
        var channelsByServer = channels.ToLookup(channel => channel.ServerId);

        var result = servers
            .Select(server => new UserServerWithChannelsRecord(
                server.Id,
                server.Name,
                server.JoinedAt,
                server.OwnerId,
                server.CreatedAt,
                channelsByServer[server.Id].ToArray()))
            .ToArray();

        return Result.Ok<IReadOnlyList<UserServerWithChannelsRecord>>(result);
    }

    public Task<Result<Server>> GetByIdAsync(Guid serverId, CancellationToken cancellationToken) =>
        accessService.GetServerForMemberAsync(serverId, cancellationToken);

    public async Task<Result<IReadOnlyList<ServerMemberRecord>>> GetMembersAsync(
        Guid serverId,
        CancellationToken cancellationToken)
    {
        var access = await accessService.EnsureMemberAsync(serverId, cancellationToken);
        if (access.IsFailed)
            return Result.Fail<IReadOnlyList<ServerMemberRecord>>(access.Errors);

        var result = await members.GetByServerIdAsync(serverId, cancellationToken);
        return Result.Ok(result);
    }

    public async Task<Result<IReadOnlyList<ServerJournalRecord>>> GetJournalAsync(
        Guid serverId,
        CancellationToken cancellationToken)
    {
        var access = await accessService.EnsureMemberAsync(serverId, cancellationToken);
        if (access.IsFailed)
            return Result.Fail<IReadOnlyList<ServerJournalRecord>>(access.Errors);

        var result = await journal.GetByServerIdAsync(serverId, cancellationToken);
        return Result.Ok(result);
    }
}
