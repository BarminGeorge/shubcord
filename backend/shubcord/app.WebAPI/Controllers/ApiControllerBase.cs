using app.Domain.Errors;
using FluentResults;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;

namespace app.WebAPI.Controllers;

[Authorize]
public abstract class ApiControllerBase : ControllerBase
{
    protected IActionResult ToOk<T>(Result<T> result, Func<T, object?>? map = null)
    {
        if (result.IsFailed)
            return ToError(result);

        object? payload = map is null ? result.Value : map(result.Value);

        return Ok(payload);
    }

    protected IActionResult ToNoContent(Result result)
    {
        return result.IsFailed ? ToError(result) : NoContent();
    }

    protected IActionResult ToError(ResultBase result)
    {
        var domainError = result.Errors.OfType<DomainError>().FirstOrDefault();
        var status = domainError?.Kind switch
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
            null => StatusCodes.Status400BadRequest,
            _ => StatusCodes.Status400BadRequest
        };

        var code = domainError?.Code ?? "validation_error";
        var detail = domainError?.Message
            ?? result.Errors.FirstOrDefault()?.Message
            ?? "Request failed.";

        return StatusCode(status, new { status, code, detail });
    }

    protected IActionResult NotFoundError() =>
        StatusCode(
            StatusCodes.Status404NotFound,
            new
            {
                status = StatusCodes.Status404NotFound,
                code = "resource.not_found",
                detail = "Resource not found."
            });
}
