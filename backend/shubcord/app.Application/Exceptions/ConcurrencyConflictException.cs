namespace app.Application.Exceptions;

public sealed class ConcurrencyConflictException(Exception innerException)
    : Exception("A concurrency conflict occurred while saving changes.", innerException);
