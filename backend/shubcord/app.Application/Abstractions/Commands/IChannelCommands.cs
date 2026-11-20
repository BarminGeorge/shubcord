using app.Domain.Channels;
using FluentResults;

namespace app.Application.Abstractions.Commands;

public interface IChannelCommands
{
    Task<Result<Channel>> CreateAsync(Guid serverId, string name, CancellationToken cancellationToken);
}
