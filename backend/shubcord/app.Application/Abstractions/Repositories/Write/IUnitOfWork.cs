using app.Domain.Errors;
using FluentResults;

namespace app.Application.Abstractions.Repositories.Write;

public interface IUnitOfWork
{
    Task SaveChangesAsync(CancellationToken cancellationToken);

    Task<Result> SaveChangesAsync(
        CancellationToken cancellationToken,
        DomainError concurrencyError);
}
