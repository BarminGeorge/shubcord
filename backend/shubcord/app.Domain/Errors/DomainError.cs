using FluentResults;

namespace app.Domain.Errors;

public sealed class DomainError(string code, DomainErrorKind kind) : Error(code)
{
    public string Code { get; init; } = code;

    public DomainErrorKind Kind { get; init; } = kind;
}
