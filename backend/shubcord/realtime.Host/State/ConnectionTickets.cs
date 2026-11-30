using System.Security.Cryptography;

namespace realtime.Host.State;

internal sealed class ConnectionTickets(TimeProvider clock)
{
    public const int PerUserLimit = 16;
    public const int Capacity = 4096;
    private const int TicketBytes = 32;

    private readonly Dictionary<string, ConnectionTicket> outstanding = new(StringComparer.Ordinal);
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

            var count = CountAndPrune(userId, now);
            if (count >= PerUserLimit)
                return new TicketIssue(null, TicketFailure.Limited);

            if (outstanding.Count >= Capacity)
                return new TicketIssue(null, TicketFailure.Unavailable);

            string ticket;
            do
            {
                ticket = Convert.ToHexString(RandomNumberGenerator.GetBytes(TicketBytes));
            } while (!outstanding.TryAdd(ticket, new ConnectionTicket(userId, expiresAt, authenticationExpiresAt)));

            return new TicketIssue(new TicketResponse(ticket, expiresAt,
                (int)Math.Ceiling((expiresAt - now).TotalSeconds), authenticationExpiresAt), TicketFailure.None);
        }
    }

    public ConnectionTicket? Consume(string ticket)
    {
        if (ticket.Length != TicketBytes * 2)
            return null;

        lock (gate)
        {
            return outstanding.Remove(ticket, out var entry) && entry.ExpiresAt > clock.GetUtcNow()
                ? entry
                : null;
        }
    }

    private int CountAndPrune(Guid userId, DateTimeOffset now)
    {
        var count = 0;
        // Dictionary permits removal while enumerating on net8.0.
        foreach (var (ticket, entry) in outstanding)
        {
            if (entry.ExpiresAt <= now)
                outstanding.Remove(ticket);
            else if (entry.UserId == userId)
                count++;
        }
        return count;
    }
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
