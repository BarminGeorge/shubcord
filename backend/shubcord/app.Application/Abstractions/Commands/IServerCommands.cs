using app.Domain.Servers;
using FluentResults;

namespace app.Application.Abstractions.Commands;

public interface IServerCommands
{
    Task<Result<Server>> CreateAsync(string name, CancellationToken cancellationToken);

    Task<Result> LeaveAsync(Guid serverId, CancellationToken cancellationToken);
}
