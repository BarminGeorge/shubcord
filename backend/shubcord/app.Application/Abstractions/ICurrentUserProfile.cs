using FluentResults;

namespace app.Application.Abstractions;

public interface ICurrentUserProfile
{
    Task<Result<Guid>> GetUserIdAsync(CancellationToken ct);
}
