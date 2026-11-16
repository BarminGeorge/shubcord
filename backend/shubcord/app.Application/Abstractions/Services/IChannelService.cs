using app.Domain.Channels;
using FluentResults;

namespace app.Application.Abstractions.Services;

public interface IChannelService
{
    Task<Result<IReadOnlyList<Channel>>> GetAsync(Guid serverId, CancellationToken cancellationToken);

    Task<Result<Channel>> CreateAsync(Guid serverId, string name, CancellationToken cancellationToken);
}
