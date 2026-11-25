using app.Domain.Errors;
using FluentResults;

namespace app.Application.Errors;

internal static class ConcurrencyResultExtensions
{
    public static Result<T> MapConcurrencyConflictTo<T>(this Result<T> result, DomainError target) =>
        result.Errors.OfType<ConcurrencyConflictError>().Any()
            ? Result.Fail<T>(target)
            : result;

    public static Result MapConcurrencyConflictTo(this Result result, DomainError target) =>
        result.Errors.OfType<ConcurrencyConflictError>().Any()
            ? Result.Fail(target)
            : result;
}
