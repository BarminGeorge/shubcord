using System.Security.Cryptography;
using Microsoft.Extensions.Caching.Memory;

namespace realtime.Host.State;

internal sealed class ConnectionTickets(TimeProvider clock) : IDisposable
{
    // One user cannot occupy more than a few slots of the shared cache.
    public const int PerUserLimit = 16;

    private readonly MemoryCache cache = new(new MemoryCacheOptions { SizeLimit = 4096 });
    private readonly MemoryCache issuedByUser = new(new MemoryCacheOptions());
    private readonly object gate = new();

    public TicketIssue Issue(Guid userId, DateTimeOffset authenticationExpiresAt)
    {
        lock (gate)
        {
            var now = clock.GetUtcNow();
            var expiresAt = now.AddSeconds(60);
            if (authenticationExpiresAt < expiresAt)
                expiresAt = authenticationExpiresAt;
            if (expiresAt <= now)
                return new TicketIssue(null, TicketFailure.Expired);

            var issued = Outstanding(userId, now);
            if (issued.Count >= PerUserLimit)
                return new TicketIssue(null, TicketFailure.Limited);

            string ticket;
            do
            {
                ticket = Convert.ToHexString(RandomNumberGenerator.GetBytes(32));
            } while (cache.TryGetValue(ticket, out _));

            cache.Set(ticket, new ConnectionTicket(userId, expiresAt, authenticationExpiresAt),
                new MemoryCacheEntryOptions { AbsoluteExpiration = expiresAt, Size = 1 });
            if (!cache.TryGetValue(ticket, out _))
                return new TicketIssue(null, TicketFailure.Unavailable);

            issued.Add(new IssuedTicket(ticket, expiresAt));
            issuedByUser.Set(userId, issued, issued.Max(entry => entry.ExpiresAt));
            return new TicketIssue(new TicketResponse(ticket, expiresAt,
                (int)Math.Ceiling((expiresAt - now).TotalSeconds), authenticationExpiresAt), TicketFailure.None);
        }
    }

    public ConnectionTicket? Consume(string ticket)
    {
        lock (gate)
        {
            if (!cache.TryGetValue<ConnectionTicket>(ticket, out var entry) || entry is null)
                return null;

            cache.Remove(ticket);
            if (issuedByUser.TryGetValue<List<IssuedTicket>>(entry.UserId, out var issued) && issued is not null)
                issued.RemoveAll(item => item.Ticket == ticket);
            return entry.ExpiresAt > clock.GetUtcNow() ? entry : null;
        }
    }

    public void Dispose()
    {
        cache.Dispose();
        issuedByUser.Dispose();
    }

    private List<IssuedTicket> Outstanding(Guid userId, DateTimeOffset now)
    {
        if (!issuedByUser.TryGetValue<List<IssuedTicket>>(userId, out var issued) || issued is null)
            return [];

        issued.RemoveAll(item => item.ExpiresAt <= now || !cache.TryGetValue(item.Ticket, out _));
        return issued;
    }

    private sealed record IssuedTicket(string Ticket, DateTimeOffset ExpiresAt);
}

internal enum TicketFailure
{
    None,
    Expired,
    Limited,
    Unavailable
}

internal sealed record TicketIssue(TicketResponse? Ticket, TicketFailure Failure);
internal sealed record ConnectionTicket(Guid UserId, DateTimeOffset ExpiresAt, DateTimeOffset AuthenticationExpiresAt);
internal sealed record TicketResponse(string Ticket, DateTimeOffset ExpiresAt, int ExpiresIn,
    DateTimeOffset AuthenticationExpiresAt);
