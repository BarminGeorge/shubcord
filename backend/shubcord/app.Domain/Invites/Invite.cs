using app.Domain.Common;
using app.Domain.Errors;
using app.Domain.Events;
using FluentResults;

namespace app.Domain.Invites;

public sealed class Invite : Entity
{
    public static readonly TimeSpan Lifetime = TimeSpan.FromDays(7);

    public Guid Id { get; init; }

    public Guid ServerId { get; init; }

    public Guid CreatedBy { get; init; }

    public string Code { get; init; }

    public DateTimeOffset CreatedAt { get; init; }

    public DateTimeOffset ExpiresAt { get; init; }

    private Invite(Guid id, Guid serverId, Guid createdBy, string code, DateTimeOffset createdAt, DateTimeOffset expiresAt)
    {
        Id = id;
        ServerId = serverId;
        CreatedBy = createdBy;
        Code = code;
        CreatedAt = createdAt;
        ExpiresAt = expiresAt;
    }

    public static Invite Create(Guid id, Guid serverId, Guid createdBy, string code, DateTimeOffset now)
    {
        var expiresAt = now.Add(Lifetime);
        var invite = new Invite(id, serverId, createdBy, code, now, expiresAt);
        invite.Raise(new InviteCreated(id, serverId, createdBy, code, now, expiresAt));

        return invite;
    }

    public Result EnsureUsable(DateTimeOffset now) =>
        now < ExpiresAt ? Result.Ok() : Result.Fail(DomainErrors.InviteExpired);
}
