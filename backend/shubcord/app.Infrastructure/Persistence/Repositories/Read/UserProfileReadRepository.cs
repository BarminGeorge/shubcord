using app.Application.Abstractions.Repositories.Read;
using app.Application.Models;
using app.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace app.Infrastructure.Persistence.Repositories;

internal sealed class UserProfileReadRepository(AppDbContext dbContext) : IUserProfileReadRepository
{
    public Task<UserProfileRecord?> GetByIdAsync(Guid userId, CancellationToken ct)
    {
        return dbContext.UserProfiles
            .AsNoTracking()
            .Where(profile => profile.Id == userId)
            .Select(profile => new UserProfileRecord(
                profile.Id,
                profile.Issuer,
                profile.Subject,
                profile.DisplayName,
                profile.CreatedAt))
            .FirstOrDefaultAsync(ct);
    }

    public Task<UserProfileRecord?> GetByIdentityAsync(string issuer, string subject, CancellationToken ct)
    {
        return dbContext.UserProfiles
            .AsNoTracking()
            .Where(profile => profile.Issuer == issuer && profile.Subject == subject)
            .Select(profile => new UserProfileRecord(
                profile.Id,
                profile.Issuer,
                profile.Subject,
                profile.DisplayName,
                profile.CreatedAt))
            .FirstOrDefaultAsync(ct);
    }
}
