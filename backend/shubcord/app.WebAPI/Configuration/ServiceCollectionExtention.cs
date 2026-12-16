using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Security.Claims;
using System.Text.Json.Serialization;
using app.Application.Abstractions;
using app.WebAPI.Services;
using app.WebAPI.Validation;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Mvc;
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
        services.AddMessageIdempotency(configuration);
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

        authBuilder.AddJwtBearer(options =>
        {
            options.MapInboundClaims = false;
            options.Events = new JwtBearerEvents { OnTokenValidated = ValidateAccessTokenAsync };

            if (!string.IsNullOrWhiteSpace(authority))
            {
                options.Authority = authority;
                options.Audience = authSection["Audience"];
                var metadataAddress = authSection["MetadataAddress"];
                if (!string.IsNullOrEmpty(metadataAddress))
                {
                    options.MetadataAddress = metadataAddress;
                }

                options.RequireHttpsMetadata = false;
                options.TokenValidationParameters = new TokenValidationParameters
                {
                    ValidateIssuer = true,
                    ValidIssuer = authority,
                    ValidateAudience = !string.IsNullOrEmpty(authSection["Audience"]),
                    ValidateIssuerSigningKey = true,
                    ValidateLifetime = true,
                    ClockSkew = TimeSpan.FromMinutes(2)
                };
            }
        });

        authBuilder.AddScheme<AuthenticationSchemeOptions, InternalApiAuthenticationHandler>(
            InternalApiAuthenticationHandler.SchemeName, _ => { });
        authBuilder.AddScheme<AuthenticationSchemeOptions, LocalChatAuthenticationHandler>(
            LocalChatAuthenticationHandler.SchemeName, _ => { });

        services.AddAuthorization();

        services.AddRequestValidators();
        // Populate ModelState before ApiController checks it (order -2000) and before message replay.
        services.AddControllers(options => options.Filters.Add<RequestValidationFilter>(-2100))
            .AddApplicationPart(typeof(ServiceCollectionExtensions).Assembly)
            .ConfigureApiBehaviorOptions(options =>
            {
                var original = options.InvalidModelStateResponseFactory;
                options.InvalidModelStateResponseFactory = context =>
                    InternalApiProblems.IsInternalRequest(context.HttpContext)
                        ? original(context)
                        : new BadRequestObjectResult(new
                        {
                            status = 400,
                            code = "validation_error",
                            detail = "Invalid request.",
                            fields = context.ModelState.Where(entry => entry.Value?.Errors.Count > 0)
                                .Select(entry => entry.Key).ToArray()
                        });
            });
        services.AddEndpointsApiExplorer();

        services.AddHealthChecks();

        services.AddSwaggerGen();
    }

    private static Task ValidateAccessTokenAsync(TokenValidatedContext context)
    {
        if (string.IsNullOrWhiteSpace(context.Principal?.FindFirst("jti")?.Value) ||
            string.IsNullOrWhiteSpace(context.Principal?.FindFirst("sub")?.Value))
        {
            context.Fail("An access token with a subject is required.");
            return Task.CompletedTask;
        }

        return AddUserInfoClaimsAsync(context);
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
