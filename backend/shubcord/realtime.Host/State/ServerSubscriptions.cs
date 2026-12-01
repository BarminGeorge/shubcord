namespace realtime.Host.State;

internal sealed class ServerSubscriptions
{
    private readonly object gate = new();
    private readonly Dictionary<Guid, UserLock> userLocks = new();
    private readonly Dictionary<string, Connection> connections = new();
    private readonly Dictionary<Guid, HashSet<Guid>> memberships = new();
    private readonly HashSet<(Guid UserId, Guid ServerId)> paused = new();
    private readonly Dictionary<(Guid UserId, Guid ServerId, Guid ChannelId), DateTimeOffset> typing = new();
    private readonly HashSet<(Guid UserId, Guid ServerId, Guid ChannelId)> pendingTyping = new();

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

    public (bool First, Notification[] Changes) Connect(Guid userId, string connectionId, CancellationToken aborted)
    {
        lock (gate)
        {
            var first = UserConnections(userId).Length == 0;
            var changes = first ? RemovePresence(userId) : [];
            memberships.TryAdd(userId, new HashSet<Guid>());
            connections.Add(connectionId, new Connection(userId, aborted));
            return (first, changes);
        }
    }

    public Notification[] Disconnect(Guid userId, string connectionId)
    {
        lock (gate)
        {
            connections.Remove(connectionId);
            return UserConnections(userId).Length == 0 ? RemovePresence(userId) : [];
        }
    }

    private Notification[] RemovePresence(Guid userId)
    {
        paused.RemoveWhere(pair => pair.UserId == userId);
        return memberships.Remove(userId, out var servers)
            ? servers.Select(serverId => PresenceChange(userId, serverId, false)).ToArray()
            : [];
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

    public PresenceSnapshot Subscribe(string connectionId, Guid serverId)
    {
        lock (gate)
        {
            if (connections.TryGetValue(connectionId, out var connection) && !connection.Aborted.IsCancellationRequested)
                connection.Servers.TryAdd(serverId, new object());
            return Presence(serverId);
        }
    }

    public bool Unsubscribe(string connectionId, Guid serverId)
    {
        lock (gate)
            return connections.TryGetValue(connectionId, out var connection) && connection.Servers.Remove(serverId);
    }

    public PresenceSnapshot GetPresence(Guid userId, string connectionId, Guid serverId)
    {
        lock (gate)
        {
            CheckSubscription(userId, connectionId, serverId, true);
            return Presence(serverId);
        }
    }

    public Notification[] LoadPresence(Guid userId, Guid[] servers)
    {
        lock (gate)
        {
            if (!memberships.TryGetValue(userId, out var old) || UserConnections(userId).Length == 0)
                return [];

            var fresh = servers.ToHashSet();
            memberships[userId] = fresh;
            return old.Except(fresh).Select(id => PresenceChange(userId, id, false))
                .Concat(fresh.Except(old).Select(id => PresenceChange(userId, id, true))).ToArray();
        }
    }

    public void Pause(Guid userId, Guid serverId)
    {
        lock (gate)
        {
            paused.Add((userId, serverId));
            foreach (var connection in connections.Values.Where(connection =>
                connection.UserId == userId && connection.Servers.ContainsKey(serverId)))
                connection.Servers[serverId] = new object();
            foreach (var key in typing.Keys.Where(key => key.UserId == userId && key.ServerId == serverId).ToArray())
                typing.Remove(key);
        }
    }

    public Notification[] CompleteMembershipCheck(Guid userId, Guid serverId, bool isMember)
    {
        lock (gate)
        {
            var wasPaused = paused.Remove((userId, serverId));
            if (!memberships.TryGetValue(userId, out var servers))
                return [];

            var targets = UserConnections(userId);
            var changed = isMember ? servers.Add(serverId) : servers.Remove(serverId);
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
            if (changed)
                notifications.Add(PresenceChange(userId, serverId, isMember));
            return notifications.ToArray();
        }
    }

    public Notification MembershipChanged(Guid userId, Guid serverId)
    {
        lock (gate)
            return new Notification("ServerMembershipChanged", new { serverId }, UserConnections(userId));
    }

    public object? TryBeginTyping(Guid userId, string connectionId, Guid serverId, Guid channelId, DateTimeOffset now)
    {
        lock (gate)
        {
            CheckSubscription(userId, connectionId, serverId, true);
            var key = (userId, serverId, channelId);
            if ((typing.TryGetValue(key, out var nextAllowed) && nextAllowed > now) || !pendingTyping.Add(key))
                return null;

            return connections[connectionId].Servers[serverId];
        }
    }

    public void EndTyping(Guid userId, Guid serverId, Guid channelId)
    {
        lock (gate)
            pendingTyping.Remove((userId, serverId, channelId));
    }

    public bool IsCurrentTypingSubscription(Guid userId, string connectionId, Guid serverId, object subscription)
    {
        lock (gate)
        {
            if (paused.Contains((userId, serverId)))
                throw new Microsoft.AspNetCore.SignalR.HubException("service_unavailable");
            return IsSubscribed(connectionId, serverId) &&
                ReferenceEquals(connections[connectionId].Servers[serverId], subscription);
        }
    }

    public Notification? StartTyping(Guid userId, string connectionId, Guid serverId, Guid channelId,
        object subscription, DateTimeOffset now)
    {
        lock (gate)
        {
            if (!IsCurrentTypingSubscription(userId, connectionId, serverId, subscription))
                return null;

            foreach (var expired in typing.Where(pair => pair.Value <= now).Select(pair => pair.Key).ToArray())
                typing.Remove(expired);
            typing[(userId, serverId, channelId)] = now.AddSeconds(3);

            return new Notification("TypingStarted", new { serverId, channelId, userId, expiresAt = now.AddSeconds(5) },
                Recipients(serverId, userId));
        }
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
        connection.Servers.ContainsKey(serverId);

    private string[] UserConnections(Guid userId) => connections
        .Where(entry => entry.Value.UserId == userId && !entry.Value.Aborted.IsCancellationRequested)
        .Select(entry => entry.Key).ToArray();

    private string[] Recipients(Guid serverId, Guid? except = null) => connections
        .Where(entry => entry.Value.UserId != except && !paused.Contains((entry.Value.UserId, serverId)) &&
            IsSubscribed(entry.Key, serverId))
        .Select(entry => entry.Key).ToArray();

    private PresenceSnapshot Presence(Guid serverId) => new(serverId, memberships
        .Where(entry => entry.Value.Contains(serverId) && connections.Values.Any(connection =>
            connection.UserId == entry.Key && !connection.Aborted.IsCancellationRequested))
        .Select(entry => entry.Key).ToArray());

    private Notification PresenceChange(Guid userId, Guid serverId, bool isOnline) =>
        new("PresenceChanged", new { serverId, userId, isOnline }, Recipients(serverId));

    private sealed class UserLock
    {
        public SemaphoreSlim Semaphore { get; } = new(1, 1);
        public int References { get; set; }
    }

    private sealed record Connection(Guid UserId, CancellationToken Aborted)
    {
        public Dictionary<Guid, object> Servers { get; } = new();
    }
}

internal sealed record PresenceSnapshot(Guid ServerId, Guid[] OnlineUserIds);
internal sealed record Notification(string Name, object Payload, string[] Recipients);
