using app.Application.Abstractions.Repositories.Write;
using app.Domain.UserProfiles;
using Microsoft.EntityFrameworkCore;

namespace app.Infrastructure.Persistence.Repositories.Write;

internal sealed class UserProfileRepository(AppDbContext dbContext) : IUserProfileRepository
{
    public Task<UserProfile?> GetByIdentityAsync(string issuer, string subject, CancellationToken ct)
    {
        return dbContext.UserProfiles.FirstOrDefaultAsync(
            profile => profile.Issuer == issuer && profile.Subject == subject,
            ct);
    }

    public void Add(UserProfile profile) => dbContext.UserProfiles.Add(profile);
}
