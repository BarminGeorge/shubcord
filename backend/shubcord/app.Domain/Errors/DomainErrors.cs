namespace app.Domain.Errors;

public static class DomainErrors
{
    public static readonly DomainError MembershipRequired = new("server.membership_required", DomainErrorKind.MembershipRequired);
    public static readonly DomainError OwnerRequired = new("server.owner_required", DomainErrorKind.AccessDenied);
    public static readonly DomainError MessageNotAuthor = new("message.not_author", DomainErrorKind.AccessDenied);

    public static readonly DomainError MessageDeleted = new("message.deleted", DomainErrorKind.InvalidState);
    public static readonly DomainError OwnerCannotLeave = new("member.owner_cannot_leave", DomainErrorKind.BusinessRuleViolation);
    public static readonly DomainError ChannelNameTaken = new("channel.name_taken", DomainErrorKind.Duplicate);

    public static readonly DomainError InviteNotFound = new("invite.not_found", DomainErrorKind.NotFound);
    public static readonly DomainError InviteExpired = new("invite.expired", DomainErrorKind.Expired);

    public static readonly DomainError MessageVersionConflict = new("message.version_conflict", DomainErrorKind.VersionConflict);
}
