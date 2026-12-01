using app.Application.Abstractions;
using app.Application.Abstractions.Commands;
using app.Application.Errors;
using FluentResults;

namespace app.Application.Services;

public sealed class CurrentUserProfile(ICurrentUser currentUser, IUserProfileCommands commands) : ICurrentUserProfile
{
    private Guid? userId;

    public async Task<Result<Guid>> GetUserIdAsync(CancellationToken ct)
    {
        if (userId is not null)
            return Result.Ok(userId.Value);

        if (!currentUser.IsAuthenticated ||
            string.IsNullOrWhiteSpace(currentUser.Issuer) ||
            string.IsNullOrWhiteSpace(currentUser.Subject))
            return Result.Fail<Guid>(ApplicationErrors.AuthenticationRequired);

        var profile = await commands.GetOrCreateAsync(
            currentUser.Issuer, currentUser.Subject, currentUser.DisplayName, ct);

        if (profile.IsFailed)
            return Result.Fail<Guid>(profile.Errors);

        userId = profile.Value.Id;

        return Result.Ok(userId.Value);
    }
}
