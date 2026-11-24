using worker.Domain.Memberships;
using worker.Domain.Messages;

namespace worker.Application.Projections;

public interface IProjectionStore
{
    Task InTransactionAsync(Func<IProjectionWriter, Task> action, CancellationToken ct);
}

public interface IProjectionWriter
{
    Task RecordChannelAsync(ChannelProjection channel, CancellationToken ct);
    Task<MembershipState?> GetMembershipStateForUpdateAsync(Guid serverId, Guid userId, CancellationToken ct);
    Task RecordMembershipAsync(MembershipProjection membership, CancellationToken ct);
    Task FillMissingServerNamesAsync(Guid serverId, string name, CancellationToken ct);
    Task RecordInviteAsync(InviteProjection invite, CancellationToken ct);
    Task<MessageState?> GetMessageStateForUpdateAsync(Guid messageId, CancellationToken ct);
    Task RecordMessageAsync(MessageProjection message, CounterChange change, CancellationToken ct);
    Task AppendJournalAsync(JournalEntry entry, CancellationToken ct);
}
