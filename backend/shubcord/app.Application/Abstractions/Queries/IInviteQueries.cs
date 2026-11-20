using app.Application.Models;
using FluentResults;

namespace app.Application.Abstractions.Queries;

public interface IInviteQueries
{
    Task<Result<IReadOnlyList<ServerInviteRecord>>> GetByServerIdAsync(Guid serverId, CancellationToken cancellationToken);
}
