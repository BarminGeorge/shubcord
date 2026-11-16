namespace app.Domain.Common;

public abstract record DomainEvent(Guid ActorId, DateTimeOffset OccurredAt);
