using app.Domain.Errors;
using Microsoft.AspNetCore.Http;

namespace app.WebAPI.Controllers;

// One mapping from domain errors to HTTP status for the public and internal APIs.
internal static class DomainErrorStatus
{
    public static int For(DomainErrorKind? kind) => kind switch
    {
        DomainErrorKind.AccessDenied => StatusCodes.Status403Forbidden,
        DomainErrorKind.MembershipRequired => StatusCodes.Status404NotFound,
        DomainErrorKind.NotFound => StatusCodes.Status404NotFound,
        DomainErrorKind.Duplicate => StatusCodes.Status409Conflict,
        DomainErrorKind.InvalidState => StatusCodes.Status409Conflict,
        DomainErrorKind.VersionConflict => StatusCodes.Status409Conflict,
        DomainErrorKind.Expired => StatusCodes.Status409Conflict,
        DomainErrorKind.BusinessRuleViolation => StatusCodes.Status409Conflict,
        DomainErrorKind.Validation => StatusCodes.Status400BadRequest,
        DomainErrorKind.Unknown => StatusCodes.Status500InternalServerError,
        _ => StatusCodes.Status400BadRequest
    };
}
