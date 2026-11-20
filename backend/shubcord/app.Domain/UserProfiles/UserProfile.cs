using app.Domain.Common;

namespace app.Domain.UserProfiles;

public sealed class UserProfile : Entity
{
    public const string DefaultDisplayName = "Пользователь";

    public Guid Id { get; private init; }

    public string Issuer { get; private init; }

    public string Subject { get; private init; }

    public string DisplayName { get; private set; }

    public DateTimeOffset CreatedAt { get; private init; }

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
        var name = string.IsNullOrWhiteSpace(displayName) ? DefaultDisplayName : displayName.Trim();
        return new UserProfile(id, issuer, subject, name, now);
    }

    public void UpdateDisplayName(string displayName) => DisplayName = displayName;
}
