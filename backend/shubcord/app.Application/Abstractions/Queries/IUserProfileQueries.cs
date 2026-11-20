using app.Application.Models;
using FluentResults;

namespace app.Application.Abstractions.Queries;

public interface IUserProfileQueries
{
    Task<Result<UserProfileRecord>> GetCurrentAsync(CancellationToken cancellationToken);
}
