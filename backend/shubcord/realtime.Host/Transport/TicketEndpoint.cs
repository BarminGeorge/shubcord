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
        catch (Exception exception) when (AppUserDirectory.IsUnavailable(exception, cancellationToken))
        {
            return Results.StatusCode(StatusCodes.Status503ServiceUnavailable);
        }

        cancellationToken.ThrowIfCancellationRequested();
        if (userId is null)
            return Results.Unauthorized();

        var issue = tickets.Issue(userId.Value, expiresAt);
        return issue.Failure switch
        {
            TicketFailure.None => Results.Ok(issue.Ticket),
            TicketFailure.Expired => Results.Unauthorized(),
            TicketFailure.Limited => Results.StatusCode(StatusCodes.Status429TooManyRequests),
            _ => Results.StatusCode(StatusCodes.Status503ServiceUnavailable)
        };
    }
}
