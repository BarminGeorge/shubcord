using app.Domain.UserProfiles;

namespace app.Application.Abstractions.Repositories.Write;

public interface IUserProfileRepository
{
    Task<UserProfile?> GetByIdAsync(Guid userId, CancellationToken cancellationToken);

    Task<UserProfile?> GetByIdentityAsync(
        string issuer,
        string subject,
        CancellationToken cancellationToken);

    void Add(UserProfile profile);
}
