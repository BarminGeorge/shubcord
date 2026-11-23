using FluentResults;

namespace app.Domain.Errors;

public sealed class DomainError(string code, string message, DomainErrorKind kind) : Error(message)
{
    public string Code { get; } = code;

    public DomainErrorKind Kind { get; } = kind;
}
