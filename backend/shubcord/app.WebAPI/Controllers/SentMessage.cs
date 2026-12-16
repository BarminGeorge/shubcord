using app.Domain.Messages;

namespace app.WebAPI.Controllers;

public sealed record SentMessage(Guid Id, Guid ServerId, Guid ChannelId, Guid AuthorId,
    string? Body, DateTimeOffset CreatedAt, int Revision)
{
    internal static SentMessage From(Message message) => new(message.Id, message.ServerId, message.ChannelId,
        message.AuthorId, message.Body, message.CreatedAt, message.Revision);
}
