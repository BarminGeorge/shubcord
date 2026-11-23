using app.Domain.Servers;
using FluentResults;

namespace app.Application.Abstractions.Commands;

public interface IServerCommands
{
    Task<Result<Server>> CreateAsync(string name, CancellationToken ct);

    Task<Result> LeaveAsync(Guid serverId, CancellationToken ct);
}
