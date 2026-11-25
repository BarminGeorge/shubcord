using System.Security.Claims;
using System.Text.Encodings.Web;
using Microsoft.AspNetCore.Authentication;
using Microsoft.Extensions.Options;
using realtime.Host.State;

namespace realtime.Host.Transport;

internal sealed class TicketAuthenticationHandler(
    IOptionsMonitor<AuthenticationSchemeOptions> options, ILoggerFactory logger,
    UrlEncoder encoder, ConnectionTickets tickets) : AuthenticationHandler<AuthenticationSchemeOptions>(options, logger, encoder)
{
    public const string SchemeName = "RealtimeTicket";
    internal static readonly object TicketItem = new();

    protected override Task<AuthenticateResult> HandleAuthenticateAsync()
    {
        var ticket = Context.Items[TicketItem] is string value ? tickets.Consume(value) : null;
        if (ticket is null)
            return Task.FromResult(AuthenticateResult.Fail("Invalid connection ticket."));

        var identity = new ClaimsIdentity([new Claim(ClaimTypes.NameIdentifier, ticket.UserId.ToString())], SchemeName);
        var properties = new AuthenticationProperties { ExpiresUtc = ticket.AuthenticationExpiresAt };
        return Task.FromResult(AuthenticateResult.Success(
            new AuthenticationTicket(new ClaimsPrincipal(identity), properties, SchemeName)));
    }
}
