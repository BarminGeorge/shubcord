using System.Security.Cryptography;
using app.Application.Abstractions;
using app.Application.Configuration;
using app.Application.Models;
using app.Domain.Errors;
using app.Domain.Invites;
using app.Domain.Repositories;
using app.Domain.Servers;
using FluentResults;
using Microsoft.Extensions.Options;

namespace app.Application.Services;

public sealed class InviteService(
    IServerRepository servers,
    IServerMemberRepository members,
    IInviteRepository invites,
    IAuditRepository audit,
    ICurrentUser currentUser,
    IClock clock,
    IUnitOfWork unitOfWork,
    IOptionsMonitor<InviteOptions> inviteOptions) : IInviteService
{
    public async Task<Result<Invite>> CreateAsync(Guid serverId, CancellationToken cancellationToken)
    {
        var server = await servers.GetByIdAsync(serverId, cancellationToken);
        if (server is null)
            return Result.Fail<Invite>(DomainErrors.ResourceNotFound);

        var access = ServerAccessPolicy.EnsureOwner(server, currentUser.UserId);
        if (access.IsFailed)
            return Result.Fail<Invite>(access.Errors);

        var code = await GenerateCodeAsync(cancellationToken);
        if (code is null)
            return Result.Fail<Invite>(DomainErrors.InviteCodeGenerationFailed);

        var now = clock.UtcNow;
        var invite = Invite.Create(
            Guid.NewGuid(),
            serverId,
            currentUser.UserId,
            code,
            now);

        invites.Add(invite);
        audit.Add(new AuditRecord(
            Guid.NewGuid(),
            serverId,
            "invite.created",
            currentUser.UserId,
            now));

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

        var access = ServerAccessPolicy.EnsureOwner(server, currentUser.UserId);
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
        var now = clock.UtcNow;
        var join = ServerMember.Join(server, invite, currentUser.UserId, existingMembership, now);
        if (join.IsFailed)
            return join;

        if (existingMembership is null)
        {
            members.Add(join.Value);
            audit.Add(new AuditRecord(
                Guid.NewGuid(),
                invite.ServerId,
                "member.joined",
                currentUser.UserId,
                now));

            await unitOfWork.SaveChangesAsync(cancellationToken);
        }

        return join;
    }

    private async Task<string?> GenerateCodeAsync(CancellationToken cancellationToken)
    {
        var options = inviteOptions.CurrentValue;
        var length = options.CodeLength > 0 ? options.CodeLength : InviteOptions.DefaultCodeLength;
        var attempts = options.MaxCodeGenerationAttempts > 0
            ? options.MaxCodeGenerationAttempts
            : InviteOptions.DefaultMaxCodeGenerationAttempts;
        var alphabet = IsValidAlphabet(options.CodeAlphabet)
            ? options.CodeAlphabet
            : InviteOptions.DefaultCodeAlphabet;

        for (var attempt = 0; attempt < attempts; attempt++)
        {
            var code = RandomNumberGenerator.GetString(alphabet, length);
            if (!await invites.CodeExistsAsync(code, cancellationToken))
                return code;
        }

        return null;
    }

    private static bool IsValidAlphabet(string alphabet) =>
        !string.IsNullOrWhiteSpace(alphabet) 
        && alphabet.Length >= 2 
        && alphabet.All(character => !char.IsWhiteSpace(character)) 
        && alphabet.Distinct().Count() == alphabet.Length;
}
