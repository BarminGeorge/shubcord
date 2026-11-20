using app.Application.Abstractions.Repositories.Write;
using app.Application.Models;
using app.Domain.Channels;
using app.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace app.Infrastructure.Persistence.Repositories;

internal sealed class ChannelRepository(AppDbContext dbContext) : IChannelRepository
{
    public Task<Channel?> GetByIdAsync(
        Guid serverId,
        Guid channelId,
        CancellationToken cancellationToken) =>
        dbContext.Channels.FirstOrDefaultAsync(
            channel => channel.ServerId == serverId && channel.Id == channelId,
            cancellationToken);

    public async Task<ChannelAccess?> GetAccessAsync(
        Guid serverId,
        Guid channelId,
        Guid userId,
        CancellationToken cancellationToken)
    {
        var access = await dbContext.Channels
            .AsNoTracking()
            .Where(channel => channel.ServerId == serverId && channel.Id == channelId)
            .Select(channel => new
            {
                IsMember = dbContext.ServerMembers.Any(
                    member => member.ServerId == serverId && member.UserId == userId)
            })
            .FirstOrDefaultAsync(cancellationToken);

        return access is null ? null : new ChannelAccess(access.IsMember);
    }

    public void Add(Channel channel) => dbContext.Channels.Add(channel);
}
