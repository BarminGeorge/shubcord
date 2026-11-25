namespace app.Domain.Common;

public abstract record DomainEvent(Guid ActorId, DateTimeOffset OccurredAt)
{
    public Guid EventId { get; init; } = Guid.NewGuid();
}
