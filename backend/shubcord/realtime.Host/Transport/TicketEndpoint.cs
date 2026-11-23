using System.Text.Json;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using realtime.Host.Integrations;
using realtime.Host.State;

namespace realtime.Host.Transport;

internal static class TicketEndpoint
{
    public static async Task<IResult> IssueAsync(HttpContext context, AppUserDirectory directory,
        ConnectionTickets tickets, TimeProvider clock, CancellationToken cancellationToken)
    {
        context.Response.Headers.CacheControl = "no-store";
        var authentication = await context.AuthenticateAsync(JwtBearerDefaults.AuthenticationScheme);
        if (authentication.Properties?.ExpiresUtc is not { } expiresAt || expiresAt <= clock.GetUtcNow())
            return Results.Unauthorized();

        Guid? userId;
        try
        {
            userId = await directory.ResolveAsync(context.User.FindFirst(claim => claim.Type == "iss")!.Value,
                context.User.FindFirst(claim => claim.Type == "sub")!.Value, cancellationToken);
        }
        catch (Exception exception) when (exception is HttpRequestException or JsonException ||
            exception is OperationCanceledException && !cancellationToken.IsCancellationRequested)
        {
            return Results.StatusCode(StatusCodes.Status503ServiceUnavailable);
        }

        if (userId is null || expiresAt <= clock.GetUtcNow())
            return Results.Unauthorized();

        var ticket = tickets.Issue(userId.Value, expiresAt);
        if (ticket is not null)
            return Results.Ok(ticket);
        return expiresAt <= clock.GetUtcNow()
            ? Results.Unauthorized()
            : Results.StatusCode(StatusCodes.Status503ServiceUnavailable);
    }
}
