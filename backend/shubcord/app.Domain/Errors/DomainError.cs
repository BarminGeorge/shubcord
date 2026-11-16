using FluentResults;

namespace app.Domain.Errors;

public sealed class DomainError(string code, string message, DomainErrorKind kind) : Error(message)
{
    public string Code { get; init; } = code;

    public DomainErrorKind Kind { get; init; } = kind;
}
