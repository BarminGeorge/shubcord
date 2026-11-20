using app.Application.Abstractions.Repositories.Read;
using app.Application.Models;
using app.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace app.Infrastructure.Persistence.Repositories;

internal sealed class ServerInviteReadRepository(AppDbContext dbContext) : IServerInviteReadRepository
{
    public async Task<IReadOnlyList<ServerInviteRecord>> GetByServerIdAsync(Guid serverId, CancellationToken ct)
    {
        return await dbContext.Invites
            .AsNoTracking()
            .Where(invite => invite.ServerId == serverId)
            .Join(
                dbContext.UserProfiles.AsNoTracking(),
                invite => invite.CreatedBy,
                profile => profile.Id,
                (invite, profile) => new { Invite = invite, Profile = profile })
            .OrderByDescending(invite => invite.Invite.CreatedAt)
            .ThenBy(invite => invite.Invite.Id)
            .Select(invite => new ServerInviteRecord(
                invite.Invite.Id,
                invite.Invite.ServerId,
                invite.Invite.CreatedBy,
                invite.Profile.DisplayName,
                invite.Invite.CreatedAt,
                invite.Invite.ExpiresAt))
            .ToListAsync(ct);
    }
}
