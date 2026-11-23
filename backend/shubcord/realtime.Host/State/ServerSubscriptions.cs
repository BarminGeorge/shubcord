namespace realtime.Host.State;

internal sealed class ServerSubscriptions
{
    private readonly object gate = new();
    private readonly Dictionary<Guid, UserLock> userLocks = new();
    private readonly Dictionary<string, Connection> connections = new();

    public async Task WithUserLockAsync(Guid userId, Func<Task> action, CancellationToken cancellationToken = default)
    {
        UserLock userLock;
        lock (gate)
        {
            if (!userLocks.TryGetValue(userId, out userLock!))
                userLocks.Add(userId, userLock = new UserLock());
            userLock.References++;
        }

        try
        {
            await userLock.Semaphore.WaitAsync(cancellationToken);
            try
            {
                await action();
            }
            finally
            {
                userLock.Semaphore.Release();
            }
        }
        finally
        {
            lock (gate)
            {
                if (--userLock.References == 0)
                {
                    userLocks.Remove(userId);
                    userLock.Semaphore.Dispose();
                }
            }
        }
    }

    public void Connect(string connectionId, CancellationToken connectionAborted)
    {
        lock (gate)
            connections.Add(connectionId, new Connection(connectionAborted));
    }

    public void Disconnect(string connectionId)
    {
        lock (gate)
            connections.Remove(connectionId);
    }

    public void Subscribe(string connectionId, Guid serverId)
    {
        lock (gate)
        {
            if (connections.TryGetValue(connectionId, out var connection) &&
                !connection.Aborted.IsCancellationRequested)
                connection.Servers.Add(serverId);
        }
    }

    public void Unsubscribe(string connectionId, Guid serverId)
    {
        lock (gate)
        {
            if (connections.TryGetValue(connectionId, out var connection))
                connection.Servers.Remove(serverId);
        }
    }

    public string[] GetRecipients(Guid serverId)
    {
        lock (gate)
        {
            return connections
                .Where(entry => !entry.Value.Aborted.IsCancellationRequested && entry.Value.Servers.Contains(serverId))
                .Select(entry => entry.Key)
                .ToArray();
        }
    }

    private sealed class UserLock
    {
        public SemaphoreSlim Semaphore { get; } = new(1, 1);
        public int References { get; set; }
    }

    private sealed record Connection(CancellationToken Aborted)
    {
        public HashSet<Guid> Servers { get; } = new();
    }
}
