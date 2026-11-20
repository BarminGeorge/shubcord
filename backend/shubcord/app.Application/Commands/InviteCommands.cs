using System.Security.Cryptography;
using app.Application.Abstractions;
using app.Application.Abstractions.Commands;
using app.Application.Abstractions.Repositories.Write;
using app.Application.Errors;
using app.Domain.Invites;
using app.Domain.Servers;
using FluentResults;

namespace app.Application.Commands;

public sealed class InviteCommands(
    IServerMemberRepository members,
    IInviteRepository invites,
    IAccessService accessService,
    ICurrentUserProfile currentUser,
    TimeProvider timeProvider,
    IUnitOfWork unitOfWork) : IInviteCommands
{
    private const string CodeAlphabet = "ABCDEFGHJKLMNPQRSTUVWXYZ23456789";
    private const int CodeLength = 10;

    public async Task<Result<Invite>> CreateAsync(Guid serverId, CancellationToken ct)
    {
        var access = await accessService.EnsureOwnerAsync(serverId, ct);
        if (access.IsFailed)
            return Result.Fail<Invite>(access.Errors);

        var user = await currentUser.GetUserIdAsync(ct);
        if (user.IsFailed)
            return Result.Fail<Invite>(user.Errors);

        var code = RandomNumberGenerator.GetString(CodeAlphabet, CodeLength);
        var now = timeProvider.GetUtcNow();
        var invite = Invite.Create(Guid.NewGuid(), serverId, user.Value, code, now);

        invites.Add(invite);

        // Коллизия 10-символьного кода (~32^10) маловероятна, ретрай не делаем:
        // при конфликте вернётся InviteCodeGenerationFailed.
        return await unitOfWork.SaveAsync(invite, ct);
    }

    public async Task<Result<ServerMember>> JoinAsync(string code, CancellationToken ct)
    {
        var normalizedCode = (code ?? string.Empty).Trim();

        var user = await currentUser.GetUserIdAsync(ct);
        if (user.IsFailed)
            return Result.Fail<ServerMember>(user.Errors);

        var invite = await invites.GetByCodeAsync(normalizedCode, ct);
        if (invite is null)
            return Result.Fail<ServerMember>(ApplicationErrors.InviteNotFound);

        var existingMembership = await members.GetAsync(invite.ServerId, user.Value, ct);

        if (existingMembership is not null)
            return Result.Ok(existingMembership);

        var join = ServerMember.Join(invite, user.Value, timeProvider.GetUtcNow());
        if (join.IsFailed)
            return join;

        members.Add(join.Value);

        // Одновременный join одного и того же пользователя маловероятен:
        // конфликт уникального ключа вернётся как MembershipAlreadyExists.
        return await unitOfWork.SaveAsync(join.Value, ct);
    }
}
