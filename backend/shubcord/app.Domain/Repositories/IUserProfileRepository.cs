using app.Domain.UserProfiles;

namespace app.Domain.Repositories;

public interface IUserProfileRepository
{
    Task<UserProfile?> GetByIdentityAsync(string issuer, string subject, CancellationToken cancellationToken);

    Task<UserProfile?> GetByIdAsync(Guid userId, CancellationToken cancellationToken);

    void Add(UserProfile profile);
}
