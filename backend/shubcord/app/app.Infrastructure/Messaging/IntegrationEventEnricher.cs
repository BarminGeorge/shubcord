using app.Application.Contracts.Events;
using app.Domain.Servers;
using app.Infrastructure.Persistence;

namespace app.Infrastructure.Messaging;

internal sealed class IntegrationEventEnricher(AppDbContext dbContext)
{
    public async Task<IntegrationEvent> EnrichAsync(IntegrationEvent message, CancellationToken ct)
    {
        var actor = await dbContext.UserProfiles.FindAsync([message.ActorId], ct);
        message = message with { ActorDisplayName = actor?.DisplayName };

        return message switch
        {
            ServerCreated created => EnrichServer(created),
            MemberJoined joined => joined with
            {
                UserDisplayName = actor?.DisplayName,
                ServerName = (await dbContext.Servers.FindAsync([joined.ServerId], ct))?.Name
            },
            MemberLeft left => left with { UserDisplayName = actor?.DisplayName },
            MessageCreated created => created with
            {
                AuthorDisplayName = actor?.DisplayName,
                ChannelName = await GetChannelNameAsync(created.ChannelId, ct)
            },
            MessageEdited edited => edited with
            {
                AuthorDisplayName = actor?.DisplayName,
                ChannelName = await GetChannelNameAsync(edited.ChannelId, ct)
            },
            MessageDeleted deleted => deleted with
            {
                AuthorDisplayName = actor?.DisplayName,
                ChannelName = await GetChannelNameAsync(deleted.ChannelId, ct)
            },
            _ => message
        };
    }

    private ServerCreated EnrichServer(ServerCreated created)
    {
        var channel = dbContext.Channels.Local.SingleOrDefault(channel =>
            channel.ServerId == created.ServerId && channel.Name == Server.DefaultChannelName);
        return created with { DefaultChannelId = channel?.Id, ChannelName = channel?.Name };
    }

    private async Task<string?> GetChannelNameAsync(Guid id, CancellationToken ct) =>
        (await dbContext.Channels.FindAsync([id], ct))?.Name;
}
