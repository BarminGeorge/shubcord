using app.Application.Abstractions;
using app.Application.Abstractions.Commands;
using app.Application.Abstractions.Repositories.Write;
using app.Domain.Channels;
using FluentResults;

namespace app.Application.Commands;

public sealed class ChannelCommands(
    IChannelRepository channels,
    IAccessService accessService,
    ICurrentUserProfile currentUser,
    TimeProvider timeProvider,
    IUnitOfWork unitOfWork) : IChannelCommands
{
    public async Task<Result<Channel>> CreateAsync(Guid serverId, string name, CancellationToken ct)
    {
        var access = await accessService.EnsureOwnerAsync(serverId, ct);
        if (access.IsFailed)
            return Result.Fail<Channel>(access.Errors);

        var normalizedName = (name ?? string.Empty).Trim();

        var user = await currentUser.GetUserIdAsync(ct);
        if (user.IsFailed)
            return Result.Fail<Channel>(user.Errors);

        var channel = Channel.Create(
            Guid.NewGuid(),
            serverId,
            normalizedName,
            user.Value,
            timeProvider.GetUtcNow());

        channels.Add(channel);

        return await unitOfWork.SaveAsync(channel, ct);
    }
}
