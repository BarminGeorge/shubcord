using app.Application.Abstractions;
using app.Application.Abstractions.Commands;
using app.Application.Abstractions.Repositories.Write;
using app.Application.Exceptions;
using app.Domain.UserProfiles;
using FluentResults;

namespace app.Application.Commands;

public sealed class UserProfileCommands(
    IUserProfileRepository profiles,
    TimeProvider timeProvider,
    IUnitOfWork unitOfWork) : IUserProfileCommands
{
    public async Task<Result<UserProfile>> GetOrCreateAsync(
        string issuer,
        string subject,
        string? displayName,
        CancellationToken cancellationToken)
    {
        var existing = await profiles.GetByIdentityAsync(issuer, subject, cancellationToken);
        if (existing is not null)
            return Result.Ok(existing);

        var profile = UserProfile.Create(
            Guid.NewGuid(),
            issuer,
            subject,
            displayName,
            timeProvider.GetUtcNow());

        profiles.Add(profile);

        try
        {
            await unitOfWork.SaveChangesAsync(cancellationToken);
        }
        catch (UniqueConstraintViolationException exception)
            when (exception.Constraint == PersistenceConstraint.UserProfileIdentity)
        {
            var concurrentProfile = await profiles.GetByIdentityAsync(issuer, subject, cancellationToken);
            if (concurrentProfile is not null)
                return Result.Ok(concurrentProfile);

            throw;
        }

        return Result.Ok(profile);
    }
}
