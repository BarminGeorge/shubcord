using app.Domain.Errors;
using app.WebAPI.Controllers;
using FluentResults;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;

namespace app.WebAPI.Services;

internal static class InternalApiProblems
{
    public static ObjectResult FromFailure(ResultBase result)
    {
        var error = result.Errors.OfType<DomainError>().FirstOrDefault();
        var status = error is null ? StatusCodes.Status500InternalServerError : DomainErrorStatus.For(error.Kind);
        var problem = new ProblemDetails { Status = status, Detail = error?.Message };
        problem.Extensions["code"] = error?.Code ?? CodeFor(status);
        return new ObjectResult(problem) { StatusCode = status, ContentTypes = { "application/problem+json" } };
    }

    public static bool IsInternalRequest(HttpContext context) =>
        context.Request.Path.StartsWithSegments("/internal/v1");

    public static Task WriteAsync(HttpContext context, int status) =>
        Results.Problem(statusCode: status, extensions: new Dictionary<string, object?> { ["code"] = CodeFor(status) })
            .ExecuteAsync(context);

    public static string CodeFor(int status) => status switch
    {
        StatusCodes.Status400BadRequest or StatusCodes.Status415UnsupportedMediaType => "validation_error",
        StatusCodes.Status401Unauthorized => "unauthenticated",
        StatusCodes.Status403Forbidden => "access_denied",
        StatusCodes.Status404NotFound => "resource.not_found",
        StatusCodes.Status405MethodNotAllowed => "method_not_allowed",
        >= StatusCodes.Status500InternalServerError => "internal_error",
        _ => "request_failed"
    };
}

[AttributeUsage(AttributeTargets.Class)]
internal sealed class InternalApiProblemAttribute : Attribute, IAlwaysRunResultFilter
{
    public void OnResultExecuting(ResultExecutingContext context)
    {
        if (context.Result is ObjectResult { Value: ProblemDetails { Status: int status } problem })
            problem.Extensions.TryAdd("code", InternalApiProblems.CodeFor(status));
    }

    public void OnResultExecuted(ResultExecutedContext context)
    {
    }
}
