using app.Domain.Common;

namespace app.Domain.UserProfiles;

public sealed class UserProfile : Entity
{
    public const string DefaultDisplayName = "Пользователь";

    public Guid Id { get; init; }

    public string Issuer { get; init; }

    public string Subject { get; init; }

    public string DisplayName { get; init; }

    public DateTimeOffset CreatedAt { get; init; }

    private UserProfile(Guid id, string issuer, string subject, string displayName, DateTimeOffset createdAt)
    {
        Id = id;
        Issuer = issuer;
        Subject = subject;
        DisplayName = displayName;
        CreatedAt = createdAt;
    }

    public static UserProfile Create(Guid id, string issuer, string subject, string? displayName, DateTimeOffset now)
    {
        var name = string.IsNullOrWhiteSpace(displayName) ? DefaultDisplayName : displayName;
        return new UserProfile(id, issuer, subject, name, now);
    }
}
