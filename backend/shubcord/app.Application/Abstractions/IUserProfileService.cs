using app.Domain.UserProfiles;
using FluentResults;

namespace app.Application.Abstractions;

public interface IUserProfileService
{
    Task<Result<UserProfile>> GetCurrentAsync(CancellationToken cancellationToken);

    Task<Result<UserProfile>> GetOrCreateAsync(
        string issuer,
        string subject,
        string? displayName,
        CancellationToken cancellationToken);
}
