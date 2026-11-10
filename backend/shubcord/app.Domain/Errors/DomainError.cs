using FluentResults;

namespace app.Domain.Errors;

public sealed class DomainError(string code) : Error(code)
{
    public string Code { get; init; } = code;
}
