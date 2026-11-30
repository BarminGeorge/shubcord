namespace realtime.Host.State;

internal sealed class ServerSubscriptions
{
    private readonly object gate = new();
    private readonly Dictionary<Guid, UserLock> userLocks = new();
    private readonly Dictionary<string, Connection> connections = new();
    private readonly HashSet<(Guid UserId, Guid ServerId)> paused = new();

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

    public Task WithUserLockAsync(Guid userId, Func<Task> action, CancellationToken cancellationToken) =>
        WithUserLockAsync(userId, async () =>
        {
            await action();
            return true;
        }, cancellationToken);

    public bool Connect(Guid userId, string connectionId, CancellationToken aborted)
    {
        lock (gate)
        {
            var firstConnection = !HasLiveConnections(userId);
            if (firstConnection)
                paused.RemoveWhere(pair => pair.UserId == userId);
            connections.Add(connectionId, new Connection(userId, aborted));
            return firstConnection;
        }
    }

    public bool Disconnect(Guid userId, string connectionId)
    {
        lock (gate)
        {
            if (connections.TryGetValue(connectionId, out var connection) && connection.UserId == userId)
                connections.Remove(connectionId);

            if (HasLiveConnections(userId))
                return false;

            paused.RemoveWhere(pair => pair.UserId == userId);
            return true;
        }
    }

    public bool HasConnections(Guid userId)
    {
        lock (gate)
            return HasLiveConnections(userId);
    }

    public bool HasDesiredSubscription(Guid userId, Guid serverId)
    {
        lock (gate)
            return connections.Values.Any(connection => IsUserConnection(connection, userId) &&
                connection.Servers.Contains(serverId));
    }

    public bool IsPaused(Guid userId, Guid serverId)
    {
        lock (gate)
            return paused.Contains((userId, serverId));
    }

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

    public void Pause(Guid userId, Guid serverId)
    {
        lock (gate)
        {
            paused.Add((userId, serverId));
        }
    }

    public void ClearPause(Guid userId, Guid serverId)
    {
        lock (gate)
            paused.Remove((userId, serverId));
    }

    public MembershipNotification CompleteMembershipCheck(Guid userId, Guid serverId, bool isMember)
    {
        lock (gate)
        {
            paused.Remove((userId, serverId));
            var liveConnections = connections.Where(entry => IsUserConnection(entry.Value, userId));
            if (isMember)
            {
                var subscribers = liveConnections.Where(entry => entry.Value.Servers.Contains(serverId))
                    .Select(entry => entry.Key).ToArray();
                return new(serverId, isMember, subscribers);
            }

            var recipients = new List<string>();
            foreach (var (id, connection) in liveConnections)
            {
                connection.Servers.Remove(serverId);
                recipients.Add(id);
            }
            return new(serverId, isMember, recipients.ToArray());
        }
    }

    public string[] GetRecipients(Guid serverId)
    {
        lock (gate)
            return connections
                .Where(entry => !entry.Value.Aborted.IsCancellationRequested &&
                    entry.Value.Servers.Contains(serverId) && !paused.Contains((entry.Value.UserId, serverId)))
                .Select(entry => entry.Key).ToArray();
    }

    public int ConnectionCount
    {
        get { lock (gate) return connections.Count; }
    }

    private bool HasLiveConnections(Guid userId) =>
        connections.Values.Any(connection => IsUserConnection(connection, userId));

    private static bool IsUserConnection(Connection connection, Guid userId) =>
        connection.UserId == userId && !connection.Aborted.IsCancellationRequested;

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

internal sealed record MembershipNotification(Guid ServerId, bool IsMember, string[] Recipients);
