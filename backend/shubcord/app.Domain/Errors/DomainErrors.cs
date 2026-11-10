namespace app.Domain.Errors;

public static class DomainErrors
{
    public static readonly DomainError MembershipRequired = new("server.membership_required");
    public static readonly DomainError OwnerRequired = new("server.owner_required");
    public static readonly DomainError MessageNotAuthor = new("message.not_author");

    public static readonly DomainError MessageDeleted = new("message.deleted");
    public static readonly DomainError OwnerCannotLeave = new("member.owner_cannot_leave");
    public static readonly DomainError ChannelNameTaken = new("channel.name_taken");

    public static readonly DomainError InviteNotFound = new("invite.not_found");
    public static readonly DomainError InviteExpired = new("invite.expired");

    public static readonly DomainError MessageVersionConflict = new("message.version_conflict");
    public static readonly DomainError MessageIdempotencyConflict = new("message.idempotency_conflict");
}
