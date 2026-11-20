using app.Application.Models;

namespace app.Application.Abstractions.Repositories.Read;

public interface IChannelMessageCounterRepository
{
    Task<ChannelMessageCounterRecord?> GetAsync(
        Guid channelId,
        CancellationToken cancellationToken);
}
