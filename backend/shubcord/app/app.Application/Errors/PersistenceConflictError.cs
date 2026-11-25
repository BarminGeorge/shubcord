using FluentResults;

namespace app.Application.Errors;

public sealed class PersistenceConflictError(PersistenceConstraint constraint)
    : Error($"Persistence conflict: {constraint}")
{
    public PersistenceConstraint Constraint { get; } = constraint;
}
