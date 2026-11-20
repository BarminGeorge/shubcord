using app.Domain.UserProfiles;
using FluentResults;

namespace app.Application.Abstractions.Commands;

public interface IUserProfileCommands
{
    Task<Result<UserProfile>> GetOrCreateAsync(
        string issuer,
        string subject,
        string? displayName,
        CancellationToken cancellationToken);
}
