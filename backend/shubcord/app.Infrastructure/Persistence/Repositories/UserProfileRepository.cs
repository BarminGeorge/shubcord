using app.Application.Abstractions.Repositories.Write;
using app.Domain.UserProfiles;
using app.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace app.Infrastructure.Persistence.Repositories;

internal sealed class UserProfileRepository(AppDbContext dbContext) : IUserProfileRepository
{
    public Task<UserProfile?> GetByIdentityAsync(
        string issuer,
        string subject,
        CancellationToken cancellationToken) =>
        dbContext.UserProfiles.FirstOrDefaultAsync(
            profile => profile.Issuer == issuer && profile.Subject == subject,
            cancellationToken);

    public Task<UserProfile?> GetByIdAsync(Guid userId, CancellationToken cancellationToken) =>
        dbContext.UserProfiles.FirstOrDefaultAsync(
            profile => profile.Id == userId,
            cancellationToken);

    public void Add(UserProfile profile) => dbContext.UserProfiles.Add(profile);
}
