using app.Application.Abstractions;
using app.Application.Abstractions.Repositories.Read;
using app.Application.Models;
using app.Infrastructure.Persistence.ReadModels;
using Microsoft.EntityFrameworkCore;

namespace app.Infrastructure.Persistence.Repositories;

internal sealed class ChannelMessageCounterRepository(ReadModelDbContext dbContext)
    : IChannelMessageCounterRepository
{
    public Task<ChannelMessageCounterRecord?> GetAsync(
        Guid channelId,
        CancellationToken cancellationToken) =>
        dbContext.ChannelMessageCounters
            .AsNoTracking()
            .Where(counter => counter.ChannelId == channelId)
            .Select(counter => new ChannelMessageCounterRecord(
                counter.ChannelId,
                counter.ServerId,
                counter.TotalCount,
                counter.ActiveCount))
            .FirstOrDefaultAsync(cancellationToken);
}
