using worker.Application.Projections;
using worker.Application.State;

namespace worker.Application.Tests.Projections;

internal sealed class RecordingProjectionStore : IProjectionStore
{
    public RecordingProjectionWriter Writer { get; } = new();

    public int Transactions { get; private set; }

    public CancellationToken LastToken { get; private set; }

    public Task InTransactionAsync(Func<IProjectionWriter, Task> action, CancellationToken ct)
    {
        Transactions++;
        LastToken = ct;
        return action(Writer);
    }
}

internal sealed class RecordingProjectionWriter : IProjectionWriter
{
    public List<string> Operations { get; } = [];

    public List<ChannelProjection> Channels { get; } = [];

    public List<MembershipProjection> Memberships { get; } = [];

    public List<(Guid ServerId, string Name)> FilledServerNames { get; } = [];

    public List<InviteProjection> Invites { get; } = [];

    public List<(MessageProjection Message, CounterChange Change)> Messages { get; } = [];

    public List<JournalEntry> Journal { get; } = [];

    public MembershipState? Membership { get; set; }

    public MessageState? Message { get; set; }

    public Task RecordChannelAsync(ChannelProjection channel, CancellationToken ct)
    {
        Operations.Add(nameof(RecordChannelAsync));
        Channels.Add(channel);
        return Task.CompletedTask;
    }

    public Task<MembershipState?> GetMembershipStateForUpdateAsync(Guid serverId, Guid userId, CancellationToken ct)
    {
        Operations.Add(nameof(GetMembershipStateForUpdateAsync));
        return Task.FromResult(Membership);
    }

    public Task RecordMembershipAsync(MembershipProjection membership, CancellationToken ct)
    {
        Operations.Add(nameof(RecordMembershipAsync));
        Memberships.Add(membership);
        Membership = membership.State;
        return Task.CompletedTask;
    }

    public Task FillMissingServerNamesAsync(Guid serverId, string name, CancellationToken ct)
    {
        Operations.Add(nameof(FillMissingServerNamesAsync));
        FilledServerNames.Add((serverId, name));
        return Task.CompletedTask;
    }

    public Task RecordInviteAsync(InviteProjection invite, CancellationToken ct)
    {
        Operations.Add(nameof(RecordInviteAsync));
        Invites.Add(invite);
        return Task.CompletedTask;
    }

    public Task<MessageState?> GetMessageStateForUpdateAsync(Guid messageId, CancellationToken ct)
    {
        Operations.Add(nameof(GetMessageStateForUpdateAsync));
        return Task.FromResult(Message);
    }

    public Task RecordMessageAsync(MessageProjection message, CounterChange change, CancellationToken ct)
    {
        Operations.Add(nameof(RecordMessageAsync));
        Messages.Add((message, change));
        Message = message.State;
        return Task.CompletedTask;
    }

    public Task AppendJournalAsync(JournalEntry entry, CancellationToken ct)
    {
        Operations.Add(nameof(AppendJournalAsync));
        Journal.Add(entry);
        return Task.CompletedTask;
    }
}
