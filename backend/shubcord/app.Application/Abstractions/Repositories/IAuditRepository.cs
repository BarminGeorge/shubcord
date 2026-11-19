using app.Application.Models;

namespace app.Application.Abstractions.Repositories;

public interface IAuditRepository
{
    Task<IReadOnlyList<AuditRecord>> GetByServerIdAsync(Guid serverId, CancellationToken cancellationToken);
}
