using System.Security.Cryptography;
using Microsoft.Extensions.Caching.Memory;

namespace realtime.Host.State;

internal sealed class ConnectionTickets(TimeProvider clock) : IDisposable
{
    private readonly MemoryCache cache = new(new MemoryCacheOptions { SizeLimit = 4096 });
    private readonly object gate = new();

    public TicketResponse? Issue(Guid userId, DateTimeOffset authenticationExpiresAt)
    {
        lock (gate)
        {
            var now = clock.GetUtcNow();
            var expiresAt = now.AddSeconds(60);
            if (authenticationExpiresAt < expiresAt)
                expiresAt = authenticationExpiresAt;
            if (expiresAt <= now)
                return null;

            string ticket;
            do
            {
                ticket = Convert.ToHexString(RandomNumberGenerator.GetBytes(32));
            } while (cache.TryGetValue(ticket, out _));

            cache.Set(ticket, new ConnectionTicket(userId, expiresAt, authenticationExpiresAt),
                new MemoryCacheEntryOptions { AbsoluteExpiration = expiresAt, Size = 1 });
            return cache.TryGetValue(ticket, out _)
                ? new TicketResponse(ticket, expiresAt, (int)Math.Ceiling((expiresAt - now).TotalSeconds),
                    authenticationExpiresAt)
                : null;
        }
    }

    public ConnectionTicket? Consume(string ticket)
    {
        lock (gate)
        {
            if (!cache.TryGetValue<ConnectionTicket>(ticket, out var entry) || entry is null)
                return null;

            cache.Remove(ticket);
            return entry.ExpiresAt > clock.GetUtcNow() ? entry : null;
        }
    }

    public void Dispose() => cache.Dispose();
}

internal sealed record ConnectionTicket(Guid UserId, DateTimeOffset ExpiresAt, DateTimeOffset AuthenticationExpiresAt);
internal sealed record TicketResponse(string Ticket, DateTimeOffset ExpiresAt, int ExpiresIn,
    DateTimeOffset AuthenticationExpiresAt);
