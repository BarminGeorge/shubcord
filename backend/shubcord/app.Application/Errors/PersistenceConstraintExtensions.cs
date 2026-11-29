using app.Domain.Errors;

namespace app.Application.Errors;

public static class PersistenceConstraintExtensions
{
    public static DomainError ToDomainError(this PersistenceConstraint constraint) =>
        constraint switch
        {
            PersistenceConstraint.ChannelName => ApplicationErrors.ChannelNameTaken,
            PersistenceConstraint.InviteCode => ApplicationErrors.InviteCodeGenerationFailed,
            PersistenceConstraint.UserProfileIdentity => ApplicationErrors.UserProfileCreationConflict,
            PersistenceConstraint.ServerMember => ApplicationErrors.MembershipAlreadyExists,
            _ => ApplicationErrors.PersistenceConflict
        };
}
