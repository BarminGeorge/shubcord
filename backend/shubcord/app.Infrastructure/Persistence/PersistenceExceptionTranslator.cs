using app.Application.Errors;
using FluentResults;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace app.Infrastructure.Persistence;

internal static class PersistenceExceptionTranslator
{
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
            "ux_channel_server_id_name" => PersistenceConstraint.ChannelName,
            "ux_invite_code" => PersistenceConstraint.InviteCode,
            "ux_user_profile_issuer_subject" => PersistenceConstraint.UserProfileIdentity,
            "PK_server_member" => PersistenceConstraint.ServerMember,
            _ => PersistenceConstraint.Other
        };
}
