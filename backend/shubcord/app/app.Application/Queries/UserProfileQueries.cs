using app.Application.Abstractions;
using app.Application.Abstractions.Queries;
using app.Application.Abstractions.Repositories.Read;
using app.Application.Errors;
using app.Application.Models;
using FluentResults;

namespace app.Application.Queries;

public sealed class UserProfileQueries(
    IUserProfileReadRepository profiles,
    ICurrentUserProfile currentUser) : IUserProfileQueries
{
    public async Task<Result<UserProfileRecord>> GetCurrentAsync(CancellationToken ct)
    {
        var user = await currentUser.GetUserIdAsync(ct);
        if (user.IsFailed)
            return Result.Fail<UserProfileRecord>(user.Errors);

        var profile = await profiles.GetByIdAsync(user.Value, ct);

        return profile is null
            ? Result.Fail<UserProfileRecord>(ApplicationErrors.ResourceNotFound)
            : Result.Ok(profile);
    }
}
