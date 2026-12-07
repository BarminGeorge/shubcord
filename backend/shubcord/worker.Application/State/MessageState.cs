namespace worker.Application.State;

public sealed record MessageState(int Revision, bool IsDeleted)
{
    public static CounterChange? GetCounterChange(MessageState? previous, MessageState incoming)
    {
        if (previous is null)
            return new CounterChange(1, incoming.IsDeleted ? 0 : 1);

        if (incoming.Revision <= previous.Revision)
            return null;

        var activeBefore = previous.IsDeleted ? 0 : 1;
        var activeAfter = incoming.IsDeleted ? 0 : 1;
        return new CounterChange(0, activeAfter - activeBefore);
    }
}

public readonly record struct CounterChange(int Total, int Active);
