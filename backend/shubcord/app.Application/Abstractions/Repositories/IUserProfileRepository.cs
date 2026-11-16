using app.Domain.UserProfiles;

namespace app.Application.Abstractions.Repositories;

public interface IUserProfileRepository
{
    Task<UserProfile?> GetByIdentityAsync(string issuer, string subject, CancellationToken cancellationToken);

    Task<UserProfile?> GetByIdAsync(Guid userId, CancellationToken cancellationToken);

    void Add(UserProfile profile);

    Task<UserProfile> AddOrGetExistingAsync(UserProfile profile, CancellationToken cancellationToken);
}
