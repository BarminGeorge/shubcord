using app.Domain.Errors;
using FluentResults;

namespace app.Application.Abstractions.Repositories.Write;

public static class UnitOfWorkExtensions
{
    public static async Task<Result<T>> SaveChangesAsync<T>(
        this IUnitOfWork unitOfWork,
        T value,
        CancellationToken cancellationToken,
        DomainError concurrencyError)
    {
        var result = await unitOfWork.SaveChangesAsync(cancellationToken, concurrencyError);

        return result.IsFailed
            ? Result.Fail<T>(result.Errors)
            : Result.Ok(value);
    }
}
