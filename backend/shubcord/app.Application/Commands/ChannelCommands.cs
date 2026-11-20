using app.Application.Abstractions;
using app.Application.Abstractions.Commands;
using app.Application.Abstractions.Repositories.Read;
using app.Application.Abstractions.Repositories.Write;
using app.Application.Exceptions;
using app.Domain.Channels;
using app.Domain.Errors;
using FluentResults;

namespace app.Application.Commands;

public sealed class ChannelCommands(
    IChannelRepository channels,
    IServerChannelReadRepository channelReads,
    IAccessService accessService,
    ICurrentUser currentUser,
    TimeProvider timeProvider,
    IUnitOfWork unitOfWork) : IChannelCommands
{
    public async Task<Result<Channel>> CreateAsync(
        Guid serverId,
        string name,
        CancellationToken cancellationToken)
    {
        var access = await accessService.EnsureCanCreateChannelAsync(serverId, cancellationToken);
        if (access.IsFailed)
            return Result.Fail<Channel>(access.Errors);

        var normalizedName = (name ?? string.Empty).Trim();
        if (normalizedName.Length is 0 or > 100)
            return Result.Fail<Channel>(DomainErrors.ChannelNameInvalid);

        var exists = await channelReads.NameExistsAsync(serverId, normalizedName, cancellationToken);
        if (exists)
            return Result.Fail<Channel>(DomainErrors.ChannelNameTaken);

        var channel = Channel.Create(
            Guid.NewGuid(),
            serverId,
            normalizedName,
            currentUser.UserId,
            timeProvider.GetUtcNow());

        channels.Add(channel);

        try
        {
            await unitOfWork.SaveChangesAsync(cancellationToken);
        }
        catch (UniqueConstraintViolationException exception)
            when (exception.Constraint == PersistenceConstraint.ChannelName)
        {
            return Result.Fail<Channel>(DomainErrors.ChannelNameTaken);
        }

        return Result.Ok(channel);
    }
}
