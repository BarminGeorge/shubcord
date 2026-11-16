using app.Application.Models;
using app.Domain.Servers;
using FluentResults;

namespace app.Application.Abstractions.Services;

public interface IServerService
{
    Task<Result<IReadOnlyList<Server>>> GetMineAsync(CancellationToken cancellationToken);

    Task<Result<Server>> CreateAsync(string name, CancellationToken cancellationToken);

    Task<Result<Server>> GetAsync(Guid serverId, CancellationToken cancellationToken);

    Task<Result<IReadOnlyList<ServerMember>>> GetMembersAsync(Guid serverId, CancellationToken cancellationToken);

    Task<Result> LeaveAsync(Guid serverId, CancellationToken cancellationToken);

    Task<Result<IReadOnlyList<AuditRecord>>> GetAuditAsync(Guid serverId, CancellationToken cancellationToken);
}
