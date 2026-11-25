using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;
using System.Text.Encodings.Web;
using Microsoft.AspNetCore.Authentication;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace app.WebAPI.Services;

internal sealed class InternalApiAuthenticationHandler(
    IOptionsMonitor<AuthenticationSchemeOptions> options,
    ILoggerFactory logger,
    UrlEncoder encoder,
    IConfiguration configuration) : AuthenticationHandler<AuthenticationSchemeOptions>(options, logger, encoder)
{
    public const string SchemeName = "InternalApi";

    protected override Task<AuthenticateResult> HandleAuthenticateAsync()
    {
        var configuredKey = configuration["InternalApi:Key"];
        if (string.IsNullOrWhiteSpace(configuredKey)
            || !Request.Headers.TryGetValue("X-Internal-Api-Key", out var values)
            || values.Count != 1
            || string.IsNullOrWhiteSpace(values[0])
            || !CryptographicOperations.FixedTimeEquals(Hash(configuredKey), Hash(values[0]!)))
        {
            return Task.FromResult(AuthenticateResult.Fail("Invalid internal API credentials."));
        }

        var principal = new ClaimsPrincipal(new ClaimsIdentity(Scheme.Name));
        return Task.FromResult(AuthenticateResult.Success(new AuthenticationTicket(principal, Scheme.Name)));
    }

    private static byte[] Hash(string value) => SHA256.HashData(Encoding.UTF8.GetBytes(value));
}
