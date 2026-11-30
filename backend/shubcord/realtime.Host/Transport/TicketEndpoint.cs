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

        var user = await directory.ResolveAsync(context.User.FindFirst(claim => claim.Type == "iss")!.Value,
            context.User.FindFirst(claim => claim.Type == "sub")!.Value, cancellationToken);
        cancellationToken.ThrowIfCancellationRequested();
        if (user.Status == UserResolutionStatus.Unavailable)
            return Results.StatusCode(StatusCodes.Status503ServiceUnavailable);

        if (user.Status == UserResolutionStatus.NotFound)
            return Results.Unauthorized();

        var issue = tickets.Issue(user.UserId, expiresAt);
        return issue.Failure switch
        {
            TicketFailure.None => Results.Ok(issue.Ticket),
            TicketFailure.Expired => Results.Unauthorized(),
            TicketFailure.Limited => Results.StatusCode(StatusCodes.Status429TooManyRequests),
            _ => Results.StatusCode(StatusCodes.Status503ServiceUnavailable)
        };
    }
}
