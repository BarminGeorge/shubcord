namespace app.Application.Abstractions;

public interface ICurrentUser
{
    Guid UserId { get; }

    string Issuer { get; }

    string Subject { get; }
    string? DisplayName { get; }

    bool IsAuthenticated { get; }
}
