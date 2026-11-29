namespace app.Application.Abstractions;

public interface ICurrentUser
{
    string Issuer { get; }

    string Subject { get; }

    string? DisplayName { get; }

    bool IsAuthenticated { get; }
}
