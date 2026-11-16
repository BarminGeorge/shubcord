using app.Application.Models;
using app.Domain.Channels;
using FluentResults;

namespace app.Application.Abstractions.Services;

public interface IInternalApiService
{
    Task<Result<Guid>> ResolveUserAsync(string issuer, string subject, CancellationToken cancellationToken);

    Task<Result<IReadOnlyList<Guid>>> GetUserServersAsync(Guid userId, CancellationToken cancellationToken);

    Task<Result<MemberStatus>> GetMemberStatusAsync(Guid serverId, Guid userId, CancellationToken cancellationToken);

    Task<Result<Channel>> GetChannelAsync(Guid serverId, Guid channelId, CancellationToken cancellationToken);
}
