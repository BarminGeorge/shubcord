namespace app.Domain.Common;

public abstract class Entity
{
    public IReadOnlyCollection<DomainEvent> DomainEvents => domainEvents.AsReadOnly();

    private readonly List<DomainEvent> domainEvents = [];

    public void ClearDomainEvents() => domainEvents.Clear();

    protected void Raise(DomainEvent domainEvent) => domainEvents.Add(domainEvent);
}
