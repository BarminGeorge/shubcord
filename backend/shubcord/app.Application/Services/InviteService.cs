using System.Security.Cryptography;
using app.Application.Abstractions;
using app.Application.Abstractions.Repositories;
using app.Application.Abstractions.Services;
using app.Domain.Errors;
using app.Domain.Invites;
using app.Domain.Servers;
using FluentResults;

namespace app.Application.Services;

public sealed class InviteService(
    IServerRepository servers,
    IServerMemberRepository members,
    IInviteRepository invites,
    IAccessService accessService,
    ICurrentUser currentUser,
    TimeProvider timeProvider,
    IUnitOfWork unitOfWork) : IInviteService
{
    private const string CodeAlphabet = "ABCDEFGHJKLMNPQRSTUVWXYZ23456789";
    private const int CodeLength = 10;

    public async Task<Result<Invite>> CreateAsync(Guid serverId, CancellationToken cancellationToken)
    {
        var server = await servers.GetByIdAsync(serverId, cancellationToken);
        if (server is null)
            return Result.Fail<Invite>(DomainErrors.ResourceNotFound);

        var access = accessService.EnsureCanCreateInvite(server);
        if (access.IsFailed)
            return Result.Fail<Invite>(access.Errors);

        var code = RandomNumberGenerator.GetString(CodeAlphabet, CodeLength);
        var now = timeProvider.GetUtcNow();
        var invite = Invite.Create(
            Guid.NewGuid(),
            serverId,
            currentUser.UserId,
            code,
            now);

        invites.Add(invite);
        await unitOfWork.SaveChangesAsync(cancellationToken);

        return Result.Ok(invite);
    }

    public async Task<Result<IReadOnlyList<Invite>>> GetAsync(
        Guid serverId,
        CancellationToken cancellationToken)
    {
        var server = await servers.GetByIdAsync(serverId, cancellationToken);
        if (server is null)
            return Result.Fail<IReadOnlyList<Invite>>(DomainErrors.ResourceNotFound);

        var access = accessService.EnsureOwner(server);
        if (access.IsFailed)
            return Result.Fail<IReadOnlyList<Invite>>(access.Errors);

        var result = await invites.GetByServerIdAsync(serverId, cancellationToken);

        return Result.Ok(result);
    }

    public async Task<Result<ServerMember>> JoinAsync(string code, CancellationToken cancellationToken)
    {
        var invite = await invites.GetByCodeAsync(code.Trim(), cancellationToken);
        if (invite is null)
            return Result.Fail<ServerMember>(DomainErrors.InviteNotFound);

        var server = await servers.GetByIdAsync(invite.ServerId, cancellationToken);
        if (server is null)
            return Result.Fail<ServerMember>(DomainErrors.InviteNotFound);

        var existingMembership = await members.GetAsync(invite.ServerId, currentUser.UserId, cancellationToken);
        var now = timeProvider.GetUtcNow();
        
        var join = ServerMember.Join(server, invite, currentUser.UserId, existingMembership, now);
        if (join.IsFailed)
            return join;

        if (existingMembership is null)
        {
            var (member, inserted) = await members.AddOrGetExistingAsync(join.Value, cancellationToken);
            if (inserted)
            {
                await unitOfWork.SaveChangesAsync(cancellationToken);
            }

            return Result.Ok(member);
        }

        return join;
    }
}
