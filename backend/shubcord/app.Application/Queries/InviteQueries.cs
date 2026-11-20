using app.Application.Abstractions;
using app.Application.Abstractions.Queries;
using app.Application.Abstractions.Repositories.Read;
using app.Application.Models;
using FluentResults;

namespace app.Application.Queries;

public sealed class InviteQueries(
    IServerInviteReadRepository invites,
    IAccessService accessService) : IInviteQueries
{
    public async Task<Result<IReadOnlyList<ServerInviteRecord>>> GetByServerIdAsync(
        Guid serverId,
        CancellationToken cancellationToken)
    {
        var access = await accessService.EnsureOwnerAsync(serverId, cancellationToken);
        if (access.IsFailed)
            return Result.Fail<IReadOnlyList<ServerInviteRecord>>(access.Errors);

        var result = await invites.GetByServerIdAsync(serverId, cancellationToken);
        return Result.Ok(result);
    }
}
