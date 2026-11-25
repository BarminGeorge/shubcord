using app.Application.Models;

namespace app.Application.Abstractions.Repositories.Read;

public interface IUserProfileReadRepository
{
    Task<UserProfileRecord?> GetByIdAsync(Guid userId, CancellationToken ct);

    Task<UserProfileRecord?> GetByIdentityAsync(string issuer, string subject, CancellationToken ct);
}
