using app.Domain.UserProfiles;

namespace app.Application.Abstractions;

public interface IUserProfileRepository
{
    Task<UserProfile?> GetByIdentityAsync(string issuer, string subject, CancellationToken cancellationToken);

    Task<UserProfile?> GetByIdAsync(Guid userId, CancellationToken cancellationToken);

    void Add(UserProfile profile);

    /// <summary>
    /// Атомарно добавляет профиль или возвращает существующий при параллельном первом запросе.
    /// </summary>
    Task<UserProfile> AddOrGetExistingAsync(UserProfile profile, CancellationToken cancellationToken);
}
