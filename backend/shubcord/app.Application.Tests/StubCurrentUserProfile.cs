using app.Application.Abstractions;
using FluentResults;

namespace app.Application.Tests;

internal sealed class StubCurrentUserProfile(Guid userId) : ICurrentUserProfile
{
    public Task<Result<Guid>> GetUserIdAsync(CancellationToken cancellationToken) =>
        Task.FromResult(Result.Ok(userId));
}
