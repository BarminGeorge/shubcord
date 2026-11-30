namespace realtime.Host.State;

internal sealed class ServerSubscriptions
{
    private readonly object gate = new();
    private readonly Dictionary<Guid, UserLock> userLocks = new();
    private readonly Dictionary<string, Connection> connections = new();

    public async Task<T> WithUserLockAsync<T>(Guid userId, Func<Task<T>> action, CancellationToken cancellationToken)
    {
        UserLock userLock;
        lock (userLocks)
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
                return await action();
            }
            finally
            {
                userLock.Semaphore.Release();
            }
        }
        finally
        {
            lock (userLocks)
            {
                if (--userLock.References == 0)
                {
                    userLocks.Remove(userId);
                    userLock.Semaphore.Dispose();
                }
            }
        }
    }

    public void Connect(Guid userId, string connectionId, CancellationToken aborted)
    {
        lock (gate)
            connections.Add(connectionId, new Connection(userId, aborted));
    }

    public Task DisconnectAsync(Guid userId, string connectionId) =>
        WithUserLockAsync(userId, () =>
        {
            lock (gate)
            {
                return Task.FromResult(connections.TryGetValue(connectionId, out var connection) &&
                    connection.UserId == userId && connections.Remove(connectionId));
            }
        }, CancellationToken.None);

    public void Subscribe(string connectionId, Guid serverId)
    {
        lock (gate)
        {
            if (connections.TryGetValue(connectionId, out var connection) && !connection.Aborted.IsCancellationRequested)
                connection.Servers.Add(serverId);
        }
    }

    public bool Unsubscribe(string connectionId, Guid serverId)
    {
        lock (gate)
            return connections.TryGetValue(connectionId, out var connection) && connection.Servers.Remove(serverId);
    }

    public string[] GetRecipients(Guid serverId)
    {
        lock (gate)
            return connections
                .Where(entry => !entry.Value.Aborted.IsCancellationRequested && entry.Value.Servers.Contains(serverId))
                .Select(entry => entry.Key).ToArray();
    }

    public int ConnectionCount
    {
        get { lock (gate) return connections.Count; }
    }

    private sealed class UserLock
    {
        public SemaphoreSlim Semaphore { get; } = new(1, 1);
        public int References { get; set; }
    }

    private sealed record Connection(Guid UserId, CancellationToken Aborted)
    {
        public HashSet<Guid> Servers { get; } = new();
    }
}
