using FluentResults;

namespace app.Application.Errors;

public sealed class ConcurrencyConflictError()
    : Error("A concurrency conflict occurred while saving changes.");
