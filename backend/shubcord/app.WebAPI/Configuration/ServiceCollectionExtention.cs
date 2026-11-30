using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Security.Claims;
using System.Text.Json.Serialization;
using app.Application.Abstractions;
using app.WebAPI.Services;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.IdentityModel.Tokens;

namespace app.WebAPI.Configuration;

public static class ServiceCollectionExtensions
{
    public static void AddWeb(this IServiceCollection services, IConfiguration configuration)
    {
        services.AddHttpContextAccessor();
        services.AddMemoryCache();
        services.AddScoped<ICurrentUser, CurrentUser>();

        services.AddCors(options =>
        {
            options.AddPolicy("AllowAll", policy =>
            {
                policy.AllowAnyOrigin()
                      .AllowAnyMethod()
                      .AllowAnyHeader();
            });
        });

        var authSection = configuration.GetSection("Auth");
        var authority = authSection["Authority"];

        var authBuilder = services.AddAuthentication(options =>
        {
            options.DefaultAuthenticateScheme = JwtBearerDefaults.AuthenticationScheme;
            options.DefaultChallengeScheme = JwtBearerDefaults.AuthenticationScheme;
        });

        if (!string.IsNullOrEmpty(authority))
        {
            authBuilder.AddJwtBearer(options =>
            {
                options.Authority = authority;
                options.Audience = authSection["Audience"];
                var metadataAddress = authSection["MetadataAddress"];
                if (!string.IsNullOrEmpty(metadataAddress))
                {
                    options.MetadataAddress = metadataAddress;
                }

                options.RequireHttpsMetadata = false;
                options.MapInboundClaims = false;
                options.TokenValidationParameters = new TokenValidationParameters
                {
                    ValidateIssuer = true,
                    ValidIssuer = authority,
                    ValidateAudience = !string.IsNullOrEmpty(authSection["Audience"]),
                    ValidateIssuerSigningKey = true,
                    ValidateLifetime = true,
                    ClockSkew = TimeSpan.FromMinutes(2)
                };
                options.Events = new JwtBearerEvents
                {
                    OnTokenValidated = AddUserInfoClaimsAsync
                };
            });
        }
        else
        {
            authBuilder.AddJwtBearer();
        }

        authBuilder.AddScheme<AuthenticationSchemeOptions, InternalApiAuthenticationHandler>(
            InternalApiAuthenticationHandler.SchemeName, _ => { });

        services.AddAuthorization();

        services.AddControllers().AddApplicationPart(typeof(ServiceCollectionExtensions).Assembly);
        services.AddEndpointsApiExplorer();

        services.AddHealthChecks();

        services.AddSwaggerGen();
    }

    private static async Task AddUserInfoClaimsAsync(TokenValidatedContext context)
    {
        if (context.Principal?.Identity is not ClaimsIdentity identity ||
            identity.HasClaim(claim => claim.Type == "name"))
            return;

        var authorization = context.Request.Headers.Authorization.ToString();
        if (!authorization.StartsWith("Bearer ", StringComparison.OrdinalIgnoreCase))
            return;

        var accessToken = authorization["Bearer ".Length..].Trim();
        var issuer = context.Principal.FindFirst("iss")?.Value;
        var subject = context.Principal.FindFirst("sub")?.Value;

        if (string.IsNullOrEmpty(accessToken) ||
            string.IsNullOrEmpty(issuer) ||
            string.IsNullOrEmpty(subject))
            return;

        var cache = context.HttpContext.RequestServices.GetRequiredService<IMemoryCache>();
        var cacheKey = $"oidc-userinfo:{issuer}:{subject}";

        if (!cache.TryGetValue(cacheKey, out UserInfo? userInfo))
        {
            try
            {
                if (context.Options.ConfigurationManager is null)
                    return;

                var configuration = await context.Options.ConfigurationManager
                    .GetConfigurationAsync(context.HttpContext.RequestAborted);

                if (string.IsNullOrEmpty(configuration.UserInfoEndpoint))
                    return;

                using var request = new HttpRequestMessage(HttpMethod.Get, configuration.UserInfoEndpoint);
                request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", accessToken);

                using var response = await context.Options.Backchannel
                    .SendAsync(request, context.HttpContext.RequestAborted);

                if (!response.IsSuccessStatusCode)
                    return;

                userInfo = await response.Content.ReadFromJsonAsync<UserInfo>(
                    cancellationToken: context.HttpContext.RequestAborted);

                if (userInfo is null)
                    return;

                cache.Set(cacheKey, userInfo, TimeSpan.FromMinutes(10));
            }
            catch (Exception) when (!context.HttpContext.RequestAborted.IsCancellationRequested)
            {
                return;
            }
        }

        if (userInfo is null)
            return;

        if (!string.IsNullOrWhiteSpace(userInfo.Name))
            identity.AddClaim(new Claim("name", userInfo.Name));

        if (!string.IsNullOrWhiteSpace(userInfo.PreferredUsername))
            identity.AddClaim(new Claim("preferred_username", userInfo.PreferredUsername));
    }

    private sealed class UserInfo
    {
        [JsonPropertyName("name")]
        public string? Name { get; init; }

        [JsonPropertyName("preferred_username")]
        public string? PreferredUsername { get; init; }
    }
}
