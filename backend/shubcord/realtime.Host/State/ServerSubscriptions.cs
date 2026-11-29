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
            if (connections.Values.Any(connection => connection.UserId == userId))
                return;

            paused.RemoveWhere(pair => pair.UserId == userId);
        }
    }

    public bool HasConnections(Guid userId)
    {
        lock (gate)
            return UserConnections(userId).Length > 0;
    }

    public void CheckSubscription(Guid userId, string connectionId, Guid serverId, bool requireSubscription)
    {
        lock (gate)
        {
            if (paused.Contains((userId, serverId)))
                throw new Microsoft.AspNetCore.SignalR.HubException("service_unavailable");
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

    public void Pause(Guid userId, Guid serverId)
    {
        lock (gate)
        {
            paused.Add((userId, serverId));
        }
    }

    public Notification[] CompleteMembershipCheck(Guid userId, Guid serverId, bool isMember)
    {
        lock (gate)
        {
            var wasPaused = paused.Remove((userId, serverId));
            var targets = UserConnections(userId);
            var notifications = new List<Notification>();
            if (isMember && wasPaused)
            {
                notifications.Add(new Notification("ServerResyncRequired", new { serverId },
                    targets.Where(id => IsSubscribed(id, serverId)).ToArray()));
            }
            if (!isMember)
            {
                foreach (var connectionId in targets)
                    connections[connectionId].Servers.Remove(serverId);
                notifications.Add(new Notification("ServerAccessRevoked",
                    new { serverId, code = "server.membership_required" }, targets));
            }
            return notifications.ToArray();
        }
    }

    public Notification MembershipChanged(Guid userId, Guid serverId)
    {
        lock (gate)
            return new Notification("ServerMembershipChanged", new { serverId }, UserConnections(userId));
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
        .Where(entry => entry.Value.UserId != except && !paused.Contains((entry.Value.UserId, serverId)) &&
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

internal sealed record Notification(string Name, object Payload, string[] Recipients);
