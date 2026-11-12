using app.Application.Models;

namespace app.Application.Abstractions;

public interface IAuditRepository
{
    void Add(AuditRecord record);

    Task<IReadOnlyList<AuditRecord>> GetByServerIdAsync(Guid serverId, CancellationToken cancellationToken);
}
