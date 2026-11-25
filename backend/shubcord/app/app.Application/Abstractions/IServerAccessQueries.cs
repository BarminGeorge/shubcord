using app.Application.Models;
using FluentResults;

namespace app.Application.Abstractions;

public interface IServerAccessQueries
{
    Task<Result<MemberStatus>> GetMemberStatusAsync(Guid serverId, Guid userId, CancellationToken ct);
}
