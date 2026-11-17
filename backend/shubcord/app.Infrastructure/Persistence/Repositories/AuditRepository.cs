using app.Application.Abstractions.Repositories;
using app.Application.Models;

namespace app.Infrastructure.Persistence.Repositories;

internal sealed class AuditRepository : IAuditRepository
{
    public Task<IReadOnlyList<AuditRecord>> GetByServerIdAsync(Guid serverId, CancellationToken cancellationToken)
    {
        return Task.FromResult<IReadOnlyList<AuditRecord>>(Array.Empty<AuditRecord>());
    }
}
