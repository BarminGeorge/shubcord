using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;
using app.Application.Abstractions;
using Microsoft.AspNetCore.Http;

namespace app.WebAPI.Services;

public sealed class CurrentUser(IHttpContextAccessor httpContextAccessor) : ICurrentUser
{
    private ClaimsPrincipal? User => httpContextAccessor.HttpContext?.User;

    public Guid UserId
    {
        get
        {
            var sub = User?.FindFirstValue("sub") ?? User?.FindFirstValue(ClaimTypes.NameIdentifier);
            if (Guid.TryParse(sub, out var guid))
            {
                return guid;
            }

            var headerUserId = httpContextAccessor.HttpContext?.Request.Headers["X-User-Id"].FirstOrDefault();
            if (Guid.TryParse(headerUserId, out var parsedHeaderId))
            {
                return parsedHeaderId;
            }

            if (!string.IsNullOrEmpty(sub))
            {
                return CreateDeterministicGuid(sub);
            }

            return DevFallbackUserId;
        }
    }

    public string Issuer => User?.FindFirst("iss")?.Value ?? "local";

    public string Subject =>
        User?.FindFirstValue("sub") ??
        User?.FindFirstValue(ClaimTypes.NameIdentifier) ??
        DevFallbackUserId.ToString();

    public bool IsAuthenticated => User?.Identity?.IsAuthenticated ?? false;

    public string? DisplayName => User?.FindFirstValue("name") ?? User?.FindFirstValue("preferred_username");

    public static readonly Guid DevFallbackUserId = Guid.Parse("11111111-1111-1111-1111-111111111111");

    private static Guid CreateDeterministicGuid(string input)
    {
        using var md5 = MD5.Create();
        var hash = md5.ComputeHash(Encoding.UTF8.GetBytes(input));
        return new Guid(hash);
    }
}
