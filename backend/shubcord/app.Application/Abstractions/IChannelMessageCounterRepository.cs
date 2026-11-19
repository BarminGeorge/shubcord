using app.Application.Models;

namespace app.Application.Abstractions;

public interface IChannelMessageCounterRepository
{
    Task<ChannelMessageCounterRecord?> GetAsync(
        Guid channelId,
        CancellationToken cancellationToken);
}
