using app.Application.Errors;
using FluentResults;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace app.Infrastructure.Persistence;

internal static class PersistenceExceptionTranslator
{
    internal const string ChannelServerIdNameConstraint = "ux_channel_server_id_name";
    internal const string InviteCodeConstraint = "ux_invite_code";
    internal const string UserProfileIssuerSubjectConstraint = "ux_user_profile_issuer_subject";
    internal const string ServerMemberPrimaryKeyConstraint = "PK_server_member";

    public static IError? Translate(Exception exception) =>
        exception switch
        {
            DbUpdateConcurrencyException => new ConcurrencyConflictError(),
            DbUpdateException
            {
                InnerException: PostgresException
                {
                    SqlState: PostgresErrorCodes.UniqueViolation
                } postgresException
            } => new PersistenceConflictError(MapConstraint(postgresException.ConstraintName)),
            _ => null
        };

    private static PersistenceConstraint MapConstraint(string? constraintName) =>
        constraintName switch
        {
            ChannelServerIdNameConstraint => PersistenceConstraint.ChannelName,
            InviteCodeConstraint => PersistenceConstraint.InviteCode,
            UserProfileIssuerSubjectConstraint => PersistenceConstraint.UserProfileIdentity,
            ServerMemberPrimaryKeyConstraint => PersistenceConstraint.ServerMember,
            _ => PersistenceConstraint.Other
        };
}
