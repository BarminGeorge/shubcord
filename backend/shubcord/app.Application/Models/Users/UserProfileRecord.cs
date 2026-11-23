namespace app.Application.Models;

public sealed record UserProfileRecord(
    Guid Id,
    string Issuer,
    string Subject,
    string DisplayName,
    DateTimeOffset CreatedAt);
