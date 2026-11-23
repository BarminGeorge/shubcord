using app.Domain.Channels;
using FluentResults;

namespace app.Application.Abstractions;

public interface IChannelDirectory
{
    Task<Result<Channel>> GetChannelAsync(Guid serverId, Guid channelId, CancellationToken ct);
}
