using app.Application.Abstractions;
using app.Application.Abstractions.Queries;
using app.Application.Abstractions.Repositories.Read;
using app.Application.Models;
using app.Application.Pagination;
using FluentResults;

namespace app.Application.Queries;

public sealed class ServerQueries(
    IUserServerReadRepository userServers,
    IServerMemberReadRepository members,
    IServerJournalReadRepository journal,
    IServerChannelReadRepository channelReads,
    IAccessService accessService,
    ICurrentUserProfile currentUser,
    CursorPageReader cursorPageReader) : IServerQueries
{
    public async Task<Result<IReadOnlyList<UserServerWithChannelsRecord>>> GetMineWithChannelsAsync(
        CancellationToken ct)
    {
        var user = await currentUser.GetUserIdAsync(ct);
        if (user.IsFailed)
            return Result.Fail<IReadOnlyList<UserServerWithChannelsRecord>>(user.Errors);

        var servers = await userServers.GetByUserIdAsync(user.Value, ct);
        var channels = await channelReads.GetByServerIdsAsync(servers.Select(server => server.Id).ToArray(), ct);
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

    public async Task<Result<IReadOnlyList<ServerMemberRecord>>> GetMembersAsync(Guid serverId, CancellationToken ct)
    {
        var access = await accessService.EnsureMemberAsync(serverId, ct);
        if (access.IsFailed)
            return Result.Fail<IReadOnlyList<ServerMemberRecord>>(access.Errors);

        var result = await members.GetByServerIdAsync(serverId, ct);
        return Result.Ok(result);
    }

    public async Task<Result<CursorPagedResult<ServerJournalRecord>>> GetJournalAsync(
        Guid serverId,
        string? cursor,
        int limit,
        CancellationToken ct)
    {
        var access = await accessService.EnsureMemberAsync(serverId, ct);
        if (access.IsFailed)
            return Result.Fail<CursorPagedResult<ServerJournalRecord>>(access.Errors);

        return await cursorPageReader
            .ReadPage(cursor, limit, DefaultPageSize.Journal)
            .From(query => journal.GetByServerIdAsync(serverId, query))
            .ToResultAsync(ct);
    }
}
