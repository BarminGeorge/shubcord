using worker.Domain.Messages;

namespace worker.Application.Projections;

public sealed class UpdateReadModel(IProjectionStore store)
{
    public Task ServerCreatedAsync(
        MembershipProjection owner, ChannelProjection? channel, JournalEntry journal, CancellationToken ct) =>
        store.InTransactionAsync(async writer =>
        {
            await writer.RecordMembershipAsync(owner, ct);
            if (channel is not null)
                await writer.RecordChannelAsync(channel, ct);

            await writer.AppendJournalAsync(journal, ct);
        }, ct);

    public Task ChannelCreatedAsync(ChannelProjection channel, JournalEntry journal, CancellationToken ct) =>
        store.InTransactionAsync(async writer =>
        {
            await writer.RecordChannelAsync(channel, ct);
            await writer.AppendJournalAsync(journal, ct);
        }, ct);

    public Task MembershipChangedAsync(MembershipProjection membership, JournalEntry journal, CancellationToken ct) =>
        store.InTransactionAsync(async writer =>
        {
            await writer.RecordMembershipAsync(membership, ct);
            await writer.AppendJournalAsync(journal, ct);
        }, ct);

    public Task InviteCreatedAsync(InviteProjection invite, JournalEntry journal, CancellationToken ct) =>
        store.InTransactionAsync(async writer =>
        {
            await writer.RecordInviteAsync(invite, ct);
            await writer.AppendJournalAsync(journal, ct);
        }, ct);

    public Task MessageChangedAsync(MessageProjection message, JournalEntry? journal, CancellationToken ct) =>
        store.InTransactionAsync(async writer =>
        {
            var previous = await writer.GetMessageStateForUpdateAsync(message.Id, ct);
            var change = MessageState.GetCounterChange(previous, message.State);
            if (change is { } counterChange)
                await writer.RecordMessageAsync(message, counterChange, ct);

            if (journal is not null)
                await writer.AppendJournalAsync(journal, ct);
        }, ct);
}
