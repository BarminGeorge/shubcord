using app.Application.Abstractions.Repositories;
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

    public async Task<IReadOnlyList<Channel>> GetByServerIdAsync(
        Guid serverId,
        CancellationToken cancellationToken) =>
        await dbContext.Channels
            .AsNoTracking()
            .Where(channel => channel.ServerId == serverId)
            .OrderBy(channel => channel.CreatedAt)
            .ThenBy(channel => channel.Id)
            .ToListAsync(cancellationToken);

    public Task<bool> NameExistsAsync(
        Guid serverId,
        string name,
        CancellationToken cancellationToken) =>
        dbContext.Channels.AnyAsync(
            channel => channel.ServerId == serverId && channel.Name == name,
            cancellationToken);

    public void Add(Channel channel) => dbContext.Channels.Add(channel);
}
