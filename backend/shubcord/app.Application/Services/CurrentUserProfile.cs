using app.Application.Abstractions;
using app.Application.Abstractions.Commands;
using FluentResults;

namespace app.Application.Services;

public sealed class CurrentUserProfile(ICurrentUser currentUser, IUserProfileCommands commands) : ICurrentUserProfile
{
    private Guid? userId;

    public async Task<Result<Guid>> GetUserIdAsync(CancellationToken ct)
    {
        if (userId is not null)
            return Result.Ok(userId.Value);

        var subject = currentUser.IsAuthenticated
            ? currentUser.Subject
            : currentUser.UserId.ToString();

        var profile = await commands.GetOrCreateAsync(currentUser.Issuer, subject, currentUser.DisplayName, ct);

        if (profile.IsFailed)
            return Result.Fail<Guid>(profile.Errors);

        userId = profile.Value.Id;

        return Result.Ok(userId.Value);
    }
}
