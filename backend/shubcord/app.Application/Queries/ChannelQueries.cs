using app.Application.Abstractions;
using app.Application.Abstractions.Queries;
using app.Application.Abstractions.Repositories.Read;
using app.Application.Models;
using FluentResults;

namespace app.Application.Queries;

public sealed class ChannelQueries(
    IServerChannelReadRepository channels,
    IAccessService accessService) : IChannelQueries
{
    public async Task<Result<IReadOnlyList<ServerChannelRecord>>> GetByServerIdAsync(
        Guid serverId,
        CancellationToken cancellationToken)
    {
        var access = await accessService.EnsureMemberAsync(serverId, cancellationToken);
        if (access.IsFailed)
            return Result.Fail<IReadOnlyList<ServerChannelRecord>>(access.Errors);

        var result = await channels.GetByServerIdAsync(serverId, cancellationToken);
        return Result.Ok(result);
    }
}
