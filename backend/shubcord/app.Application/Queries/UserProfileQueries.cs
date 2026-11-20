using app.Application.Abstractions;
using app.Application.Abstractions.Queries;
using app.Application.Abstractions.Repositories.Read;
using app.Application.Models;
using app.Domain.Errors;
using FluentResults;

namespace app.Application.Queries;

public sealed class UserProfileQueries(
    IUserProfileReadRepository profiles,
    ICurrentUser currentUser) : IUserProfileQueries
{
    public async Task<Result<UserProfileRecord>> GetCurrentAsync(CancellationToken cancellationToken)
    {
        var profile = await profiles.GetByIdAsync(currentUser.UserId, cancellationToken);

        return profile is null
            ? Result.Fail<UserProfileRecord>(DomainErrors.ResourceNotFound)
            : Result.Ok(profile);
    }
}
