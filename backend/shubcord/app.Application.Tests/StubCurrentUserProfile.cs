using app.Application.Abstractions;
using FluentResults;

namespace app.Application.Tests;

internal sealed class StubCurrentUserProfile(Result<Guid> result) : ICurrentUserProfile
{
    public StubCurrentUserProfile(Guid userId)
        : this(Result.Ok(userId))
    {
    }

    public static StubCurrentUserProfile Failed(IError error) =>
        new(Result.Fail<Guid>(error));

    public Task<Result<Guid>> GetUserIdAsync(CancellationToken cancellationToken) =>
        Task.FromResult(result);
}
