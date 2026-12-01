using System.Security.Claims;
using app.Application.Abstractions;
using Microsoft.AspNetCore.Http;

namespace app.WebAPI.Services;

public sealed class CurrentUser(IHttpContextAccessor httpContextAccessor) : ICurrentUser
{
    private ClaimsPrincipal? User => httpContextAccessor.HttpContext?.User;

    public string Issuer => User?.FindFirstValue("iss") ?? string.Empty;

    public string Subject =>
        User?.FindFirstValue("sub") ??
        User?.FindFirstValue(ClaimTypes.NameIdentifier) ??
        string.Empty;

    public bool IsAuthenticated => User?.Identity?.IsAuthenticated ?? false;

    public string? DisplayName => User?.FindFirstValue("name") ?? User?.FindFirstValue("preferred_username");
}
