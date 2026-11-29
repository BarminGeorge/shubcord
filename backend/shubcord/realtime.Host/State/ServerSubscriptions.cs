namespace realtime.Host.State;

internal sealed class ServerSubscriptions
{
    private readonly object gate = new();
    private readonly Dictionary<Guid, UserLock> userLocks = new();
    private readonly Dictionary<string, Connection> connections = new();

    public async Task<T> WithUserLockAsync<T>(Guid userId, Func<Task<T>> action, CancellationToken cancellationToken)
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
                return await action();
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

    public bool Connect(Guid userId, string connectionId, CancellationToken aborted)
    {
        lock (gate)
        {
            var first = UserConnections(userId).Length == 0;
            connections.Add(connectionId, new Connection(userId, aborted));
            return first;
        }
    }

    public void Disconnect(Guid userId, string connectionId)
    {
        lock (gate)
        {
            connections.Remove(connectionId);
        }
    }

    public void CheckSubscription(Guid userId, string connectionId, Guid serverId, bool requireSubscription)
    {
        lock (gate)
        {
            if (requireSubscription && !IsSubscribed(connectionId, serverId))
                throw new Microsoft.AspNetCore.SignalR.HubException("subscription.required");
        }
    }

    public bool Subscribe(string connectionId, Guid serverId)
    {
        lock (gate)
        {
            return connections.TryGetValue(connectionId, out var connection) && !connection.Aborted.IsCancellationRequested &&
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
            return Recipients(serverId);
    }

    public int ConnectionCount
    {
        get { lock (gate) return connections.Count; }
    }

    private bool IsSubscribed(string connectionId, Guid serverId) =>
        connections.TryGetValue(connectionId, out var connection) && !connection.Aborted.IsCancellationRequested &&
        connection.Servers.Contains(serverId);

    private string[] UserConnections(Guid userId) => connections
        .Where(entry => entry.Value.UserId == userId && !entry.Value.Aborted.IsCancellationRequested)
        .Select(entry => entry.Key).ToArray();

    private string[] Recipients(Guid serverId, Guid? except = null) => connections
        .Where(entry => entry.Value.UserId != except &&
            IsSubscribed(entry.Key, serverId))
        .Select(entry => entry.Key).ToArray();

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
