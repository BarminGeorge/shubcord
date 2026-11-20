using app.Domain.UserProfiles;

namespace app.Application.Abstractions.Repositories.Write;

public interface IUserProfileRepository
{
    Task<UserProfile?> GetByIdentityAsync(string issuer, string subject, CancellationToken ct);

    void Add(UserProfile profile);
}
