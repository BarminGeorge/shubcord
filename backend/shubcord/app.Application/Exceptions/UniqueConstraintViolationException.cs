namespace app.Application.Exceptions;

public sealed class UniqueConstraintViolationException(
    PersistenceConstraint constraint,
    Exception innerException) : Exception(
        $"A unique constraint '{constraint}' was violated.",
        innerException)
{
    public PersistenceConstraint Constraint { get; } = constraint;
}
