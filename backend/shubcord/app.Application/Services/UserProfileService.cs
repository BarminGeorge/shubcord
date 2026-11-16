using app.Application.Abstractions;
using app.Application.Abstractions.Repositories;
using app.Application.Abstractions.Services;
using app.Domain.Errors;
using app.Domain.UserProfiles;
using FluentResults;

namespace app.Application.Services;

public sealed class UserProfileService(
    IUserProfileRepository profiles,
    ICurrentUser currentUser,
    TimeProvider timeProvider,
    IUnitOfWork unitOfWork) : IUserProfileService
{
    public async Task<Result<UserProfile>> GetCurrentAsync(CancellationToken cancellationToken)
    {
        var profile = await profiles.GetByIdAsync(currentUser.UserId, cancellationToken);

        return profile is null
            ? Result.Fail<UserProfile>(DomainErrors.ResourceNotFound)
            : Result.Ok(profile);
    }

    public async Task<Result<UserProfile>> GetOrCreateAsync(
        string issuer,
        string subject,
        string? displayName,
        CancellationToken cancellationToken)
    {
        var existing = await profiles.GetByIdentityAsync(issuer, subject, cancellationToken);
        if (existing is not null)
            return Result.Ok(existing);

        var newProfile = UserProfile.Create(
            Guid.NewGuid(),
            issuer,
            subject,
            displayName,
            timeProvider.GetUtcNow());

        var profile = await profiles.AddOrGetExistingAsync(newProfile, cancellationToken);
        await unitOfWork.SaveChangesAsync(cancellationToken);

        return Result.Ok(profile);
    }
}
