using app.Application.Abstractions.Commands;
using app.Application.Abstractions.Repositories.Write;
using app.Application.Errors;
using app.Domain.Errors;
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
        CancellationToken ct)
    {
        var normalizedIssuer = (issuer ?? string.Empty).Trim();
        var normalizedSubject = (subject ?? string.Empty).Trim();
        var normalizedDisplayName = string.IsNullOrWhiteSpace(displayName)
            ? null
            : displayName.Trim();

        var existing = await profiles.GetByIdentityAsync(normalizedIssuer, normalizedSubject, ct);

        if (existing is not null)
            return await UpdateDisplayNameAsync(existing, normalizedDisplayName, ct);

        var profile = UserProfile.Create(
            Guid.NewGuid(),
            normalizedIssuer,
            normalizedSubject,
            normalizedDisplayName,
            timeProvider.GetUtcNow());

        profiles.Add(profile);

        var saved = await unitOfWork.SaveAsync(profile, ct);
        if (saved.IsSuccess)
            return saved;

        var isCreationConflict = saved.Errors
            .OfType<DomainError>()
            .Any(error => error.Code == ApplicationErrors.UserProfileCreationConflict.Code);

        if (!isCreationConflict)
            return saved;

        var winner = await profiles.GetByIdentityAsync(normalizedIssuer, normalizedSubject, ct);

        return winner is null
            ? saved
            : Result.Ok(winner);
    }

    private async Task<Result<UserProfile>> UpdateDisplayNameAsync(
        UserProfile profile,
        string? displayName,
        CancellationToken ct)
    {
        if (displayName is null || profile.DisplayName == displayName)
            return Result.Ok(profile);

        profile.UpdateDisplayName(displayName);

        return await unitOfWork.SaveAsync(profile, ct);
    }
}
