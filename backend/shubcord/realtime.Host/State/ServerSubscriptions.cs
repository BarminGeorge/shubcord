namespace realtime.Host.State;

internal sealed class ServerSubscriptions
{
    private readonly object gate = new();
    private readonly Dictionary<Guid, UserLock> userLocks = new();
    private readonly Dictionary<string, Connection> connections = new();
    private readonly Dictionary<Guid, HashSet<Guid>> memberships = new();
    private readonly HashSet<(Guid UserId, Guid ServerId)> paused = new();
    private readonly Dictionary<(Guid UserId, Guid ServerId, Guid ChannelId), DateTimeOffset> typing = new();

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

    public (bool FirstConnection, PresenceNotification[] Changes) Connect(Guid userId, string connectionId, CancellationToken aborted)
    {
        lock (gate)
        {
            var firstConnection = !HasLiveConnections(userId);
            var changes = Array.Empty<PresenceNotification>();
            if (firstConnection)
            {
                changes = RemovePresence(userId);
                memberships.Add(userId, []);
            }

            connections.Add(connectionId, new Connection(userId, aborted));
            return (firstConnection, changes);
        }
    }

    public (bool LastConnection, PresenceNotification[] Changes) Disconnect(Guid userId, string connectionId)
    {
        lock (gate)
        {
            if (connections.TryGetValue(connectionId, out var connection) && connection.UserId == userId)
                connections.Remove(connectionId);

            if (HasLiveConnections(userId))
                return (false, []);

            return (true, RemovePresence(userId));
        }
    }

    public bool HasConnections(Guid userId)
    {
        lock (gate)
            return HasLiveConnections(userId);
    }

    public bool IsPaused(Guid userId, Guid serverId)
    {
        lock (gate)
            return paused.Contains((userId, serverId));
    }

    public PresenceSnapshot Subscribe(string connectionId, Guid serverId)
    {
        lock (gate)
        {
            if (connections.TryGetValue(connectionId, out var connection) && !connection.Aborted.IsCancellationRequested)
                connection.Servers.TryAdd(serverId, new SubscriptionVersion());
            return Presence(serverId);
        }
    }

    public (bool IsPaused, PresenceSnapshot? Snapshot) ReadPresence(Guid userId, string connectionId, Guid serverId)
    {
        lock (gate)
        {
            if (!connections.TryGetValue(connectionId, out var connection) ||
                !IsUserConnection(connection, userId) || !connection.Servers.ContainsKey(serverId))
                return (false, null);
            if (paused.Contains((userId, serverId)))
                return (true, null);
            return (false, Presence(serverId));
        }
    }

    public PresenceNotification[] LoadPresence(Guid userId, Guid[] serverIds)
    {
        lock (gate)
        {
            if (!HasLiveConnections(userId) || !memberships.TryGetValue(userId, out var previous))
                return [];

            var current = serverIds.ToHashSet();
            memberships[userId] = current;
            return previous.Except(current).Select(id => PresenceChange(userId, id, false))
                .Concat(current.Except(previous).Select(id => PresenceChange(userId, id, true))).ToArray();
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
            foreach (var connection in connections.Values.Where(connection =>
                connection.UserId == userId && connection.Servers.ContainsKey(serverId)))
                connection.Servers[serverId] = new SubscriptionVersion();
            foreach (var key in typing.Keys.Where(key => key.UserId == userId && key.ServerId == serverId).ToArray())
                typing.Remove(key);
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
            var liveConnections = connections.Where(entry => IsUserConnection(entry.Value, userId)).ToArray();
            var presenceChanged = liveConnections.Length > 0 && memberships.TryGetValue(userId, out var servers) &&
                (isMember ? servers.Add(serverId) : servers.Remove(serverId));

            if (isMember)
            {
                var subscribers = liveConnections.Where(entry => entry.Value.Servers.ContainsKey(serverId))
                    .Select(entry => entry.Key).ToArray();
                return new(serverId, isMember, subscribers,
                    presenceChanged ? PresenceChange(userId, serverId, true) : null);
            }

            var recipients = new List<string>();
            foreach (var (id, connection) in liveConnections)
            {
                connection.Servers.Remove(serverId);
                recipients.Add(id);
            }
            return new(serverId, isMember, recipients.ToArray(),
                presenceChanged ? PresenceChange(userId, serverId, false) : null);
        }
    }

    public (bool IsPaused, SubscriptionVersion? Version) CaptureTypingSubscription(Guid userId, string connectionId, Guid serverId)
    {
        lock (gate)
            return ActiveTypingSubscription(userId, connectionId, serverId);
    }

    private (bool IsPaused, SubscriptionVersion? Version) ActiveTypingSubscription(Guid userId, string connectionId, Guid serverId)
    {
        if (!connections.TryGetValue(connectionId, out var connection) ||
            !IsUserConnection(connection, userId) || !connection.Servers.TryGetValue(serverId, out var version))
            return (false, null);
        return paused.Contains((userId, serverId)) ? (true, null) : (false, version);
    }

    public (bool IsPaused, TypingNotification? Notification) TryStartTyping(Guid userId, string connectionId, Guid serverId, Guid channelId,
        SubscriptionVersion version, DateTimeOffset now)
    {
        lock (gate)
        {
            var (isPaused, currentVersion) = ActiveTypingSubscription(userId, connectionId, serverId);
            if (currentVersion != version)
                return (isPaused, null);

            foreach (var key in typing.Where(pair => pair.Value <= now).Select(pair => pair.Key).ToArray())
                typing.Remove(key);
            if (!typing.TryAdd((userId, serverId, channelId), now.AddSeconds(3)))
                return (false, null);

            return (false, new TypingNotification(serverId, channelId, userId, now.AddSeconds(5), Recipients(serverId, userId)));
        }
    }

    public string[] GetUserConnections(Guid userId)
    {
        lock (gate)
            return connections.Where(entry => IsUserConnection(entry.Value, userId)).Select(entry => entry.Key).ToArray();
    }

    public string[] GetRecipients(Guid serverId)
    {
        lock (gate)
            return Recipients(serverId);
    }

    private string[] Recipients(Guid serverId, Guid? excludedUserId = null) => connections
        .Where(entry => !entry.Value.Aborted.IsCancellationRequested && entry.Value.UserId != excludedUserId &&
            entry.Value.Servers.ContainsKey(serverId) && !paused.Contains((entry.Value.UserId, serverId)))
        .Select(entry => entry.Key).ToArray();

    private PresenceSnapshot Presence(Guid serverId) => new(serverId, connections.Values
        .Where(connection => !connection.Aborted.IsCancellationRequested)
        .Select(connection => connection.UserId)
        .Distinct()
        .Where(userId => memberships.TryGetValue(userId, out var servers) && servers.Contains(serverId))
        .ToArray());

    private PresenceNotification[] RemovePresence(Guid userId)
    {
        paused.RemoveWhere(pair => pair.UserId == userId);
        return memberships.Remove(userId, out var servers)
            ? servers.Select(serverId => PresenceChange(userId, serverId, false)).ToArray()
            : [];
    }

    private PresenceNotification PresenceChange(Guid userId, Guid serverId, bool isOnline) =>
        new(serverId, userId, isOnline, Recipients(serverId));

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
        public Dictionary<Guid, SubscriptionVersion> Servers { get; } = new();
    }
}

internal sealed record MembershipNotification(Guid ServerId, bool IsMember, string[] Recipients, PresenceNotification? Presence);
internal sealed record PresenceNotification(Guid ServerId, Guid UserId, bool IsOnline, string[] Recipients);
internal sealed record PresenceSnapshot(Guid ServerId, Guid[] OnlineUserIds);

internal sealed class SubscriptionVersion { }
internal sealed record TypingNotification(Guid ServerId, Guid ChannelId, Guid UserId, DateTimeOffset ExpiresAt, string[] Recipients);
