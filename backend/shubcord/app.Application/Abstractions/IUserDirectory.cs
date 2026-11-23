using FluentResults;

namespace app.Application.Abstractions;

public interface IUserDirectory
{
    Task<Result<Guid>> ResolveUserAsync(string issuer, string subject, CancellationToken ct);

    Task<Result<IReadOnlyList<Guid>>> GetUserServersAsync(Guid userId, CancellationToken ct);
}
