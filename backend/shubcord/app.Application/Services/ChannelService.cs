using app.Application.Abstractions;
using app.Application.Abstractions.Repositories;
using app.Application.Abstractions.Services;
using app.Domain.Channels;
using app.Domain.Errors;
using FluentResults;

namespace app.Application.Services;

public sealed class ChannelService(
    IServerRepository servers,
    IChannelRepository channels,
    IAccessService accessService,
    ICurrentUser currentUser,
    TimeProvider timeProvider,
    IUnitOfWork unitOfWork) : IChannelService
{
    public async Task<Result<IReadOnlyList<Channel>>> GetAsync(
        Guid serverId,
        CancellationToken cancellationToken)
    {
        var server = await servers.GetByIdAsync(serverId, cancellationToken);
        if (server is null)
            return Result.Fail<IReadOnlyList<Channel>>(DomainErrors.ResourceNotFound);

        var access = await accessService.EnsureMemberAsync(serverId, cancellationToken);
        if (access.IsFailed)
            return Result.Fail<IReadOnlyList<Channel>>(access.Errors);

        var result = await channels.GetByServerIdAsync(serverId, cancellationToken);

        return Result.Ok(result);
    }

    public async Task<Result<Channel>> CreateAsync(
        Guid serverId,
        string name,
        CancellationToken cancellationToken)
    {
        var server = await servers.GetByIdAsync(serverId, cancellationToken);
        if (server is null)
            return Result.Fail<Channel>(DomainErrors.ResourceNotFound);

        var access = accessService.EnsureCanCreateChannel(server);
        if (access.IsFailed)
            return Result.Fail<Channel>(access.Errors);

        var normalizedName = name.Trim();
        // NOTE: В MVP не обрабатываем редкую гонку при создании канала с одинаковым именем,
        // так как каналы может создавать только владелец.
        if (await channels.NameExistsAsync(serverId, normalizedName, cancellationToken))
            return Result.Fail<Channel>(DomainErrors.ChannelNameTaken);

        var now = timeProvider.GetUtcNow();
        var channel = Channel.Create(
            Guid.NewGuid(),
            serverId,
            normalizedName,
            currentUser.UserId,
            now);

        channels.Add(channel);

        await unitOfWork.SaveChangesAsync(cancellationToken);

        return Result.Ok(channel);
    }
}
