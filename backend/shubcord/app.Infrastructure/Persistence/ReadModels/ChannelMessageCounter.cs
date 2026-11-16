namespace app.Infrastructure.Persistence.ReadModels;

internal sealed class ChannelMessageCounter
{
    public Guid ChannelId { get; set; }

    public Guid ServerId { get; set; }

    public long TotalCount { get; set; }

    public long ActiveCount { get; set; }
}
