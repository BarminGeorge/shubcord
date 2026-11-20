using app.Application.Models;
using FluentResults;

namespace app.Application.Abstractions.Queries;

public interface IChannelQueries
{
    Task<Result<IReadOnlyList<ServerChannelRecord>>> GetByServerIdAsync(Guid serverId, CancellationToken cancellationToken);
}
