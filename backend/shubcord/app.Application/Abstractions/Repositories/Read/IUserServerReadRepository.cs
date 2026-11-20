using app.Application.Models;

namespace app.Application.Abstractions.Repositories.Read;

public interface IUserServerReadRepository
{
    Task<IReadOnlyList<UserServerRecord>> GetByUserIdAsync(Guid userId, CancellationToken cancellationToken);
}
