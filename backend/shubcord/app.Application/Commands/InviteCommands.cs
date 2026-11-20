using System.Security.Cryptography;
using app.Application.Abstractions;
using app.Application.Abstractions.Commands;
using app.Application.Abstractions.Repositories.Write;
using app.Application.Exceptions;
using app.Domain.Errors;
using app.Domain.Invites;
using app.Domain.Servers;
using FluentResults;

namespace app.Application.Commands;

public sealed class InviteCommands(
    IServerMemberRepository members,
    IInviteRepository invites,
    IAccessService accessService,
    ICurrentUser currentUser,
    TimeProvider timeProvider,
    IUnitOfWork unitOfWork) : IInviteCommands
{
    private const string CodeAlphabet = "ABCDEFGHJKLMNPQRSTUVWXYZ23456789";
    private const int CodeLength = 10;
    private const int MaxCodeGenerationAttempts = 5;

    public async Task<Result<Invite>> CreateAsync(Guid serverId, CancellationToken cancellationToken)
    {
        var access = await accessService.EnsureCanCreateInviteAsync(serverId, cancellationToken);
        if (access.IsFailed)
            return Result.Fail<Invite>(access.Errors);

        for (var attempt = 0; attempt < MaxCodeGenerationAttempts; attempt++)
        {
            var code = RandomNumberGenerator.GetString(CodeAlphabet, CodeLength);
            var now = timeProvider.GetUtcNow();
            var invite = Invite.Create(
                Guid.NewGuid(),
                serverId,
                currentUser.UserId,
                code,
                now);

            invites.Add(invite);

            try
            {
                await unitOfWork.SaveChangesAsync(cancellationToken);
                return Result.Ok(invite);
            }
            catch (UniqueConstraintViolationException exception)
                when (exception.Constraint == PersistenceConstraint.InviteCode)
            {
            }
        }

        return Result.Fail<Invite>(DomainErrors.InviteCodeGenerationFailed);
    }

    public async Task<Result<ServerMember>> JoinAsync(string code, CancellationToken cancellationToken)
    {
        var invite = await invites.GetByCodeAsync((code ?? string.Empty).Trim(), cancellationToken);
        if (invite is null)
            return Result.Fail<ServerMember>(DomainErrors.InviteNotFound);

        var existingMembership = await members.GetAsync(
            invite.ServerId,
            currentUser.UserId,
            cancellationToken);

        if (existingMembership is not null)
            return Result.Ok(existingMembership);

        var join = ServerMember.Join(invite, currentUser.UserId, timeProvider.GetUtcNow());
        if (join.IsFailed)
            return join;

        members.Add(join.Value);

        try
        {
            await unitOfWork.SaveChangesAsync(cancellationToken);
            return Result.Ok(join.Value);
        }
        catch (UniqueConstraintViolationException exception)
            when (exception.Constraint == PersistenceConstraint.ServerMember)
        {
            var concurrentMembership = await members.GetAsync(
                invite.ServerId,
                currentUser.UserId,
                cancellationToken);

            if (concurrentMembership is not null)
                return Result.Ok(concurrentMembership);

            throw;
        }
    }
}
