using app.Application.Abstractions.Commands;
using app.Application.Abstractions.Repositories.Write;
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

        // Одновременное создание профиля одним пользователем маловероятно:
        // при конфликте вернётся UserProfileCreationConflict без повторного чтения.
        return await unitOfWork.SaveAsync(profile, ct);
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
