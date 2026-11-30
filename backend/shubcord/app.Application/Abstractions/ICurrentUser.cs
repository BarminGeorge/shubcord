namespace app.Application.Abstractions;

public interface ICurrentUser
{
    string Issuer { get; }

    string Subject { get; }

    bool IsAuthenticated { get; }
}
