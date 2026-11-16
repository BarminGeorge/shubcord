using app.Domain.Channels;

namespace app.Application.Abstractions;

public interface IChannelRepository
{
    Task<Channel?> GetByIdAsync(Guid serverId, Guid channelId, CancellationToken cancellationToken);

    /// <summary>
    /// Возвращает список каналов сервера, отсортированный по (CreatedAt, Id).
    /// </summary>
    Task<IReadOnlyList<Channel>> GetByServerIdAsync(Guid serverId, CancellationToken cancellationToken);

    Task<bool> NameExistsAsync(Guid serverId, string name, CancellationToken cancellationToken);

    void Add(Channel channel);
}
