using app.Application.Errors;
using FluentResults;

namespace app.Application.Abstractions.Repositories.Write;

public static class UnitOfWorkExtensions
{
    public static async Task<Result<T>> SaveAsync<T>(
        this IUnitOfWork unitOfWork,
        T value,
        CancellationToken ct)
    {
        var result = await unitOfWork.SaveChangesAsync(ct);
        if (result.IsSuccess)
            return Result.Ok(value);

        var conflict = result.Errors.OfType<PersistenceConflictError>().FirstOrDefault();

        return conflict is null
            ? Result.Fail<T>(result.Errors)
            : Result.Fail<T>(conflict.Constraint.ToDomainError());
    }
}
