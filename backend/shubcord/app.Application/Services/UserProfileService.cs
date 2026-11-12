using app.Application.Abstractions;
using app.Domain.Errors;
using app.Domain.Repositories;
using app.Domain.UserProfiles;
using FluentResults;

namespace app.Application.Services;

public sealed class UserProfileService(
    IUserProfileRepository profiles,
    ICurrentUser currentUser) : IUserProfileService
{
    public async Task<Result<UserProfile>> GetCurrentAsync(CancellationToken cancellationToken)
    {
        var profile = await profiles.GetByIdAsync(currentUser.UserId, cancellationToken);

        return profile is null
            ? Result.Fail<UserProfile>(DomainErrors.ResourceNotFound)
            : Result.Ok(profile);
    }
}
