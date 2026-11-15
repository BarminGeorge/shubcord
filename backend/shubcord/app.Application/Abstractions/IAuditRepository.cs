using app.Application.Models;

namespace app.Application.Abstractions;

public interface IAuditRepository
{
    Task<IReadOnlyList<AuditRecord>> GetByServerIdAsync(Guid serverId, CancellationToken cancellationToken);
}
