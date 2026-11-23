using FluentResults;

namespace app.Application.Abstractions.Repositories.Write;

public interface IUnitOfWork
{
    Task<Result> SaveChangesAsync(CancellationToken ct);
}
