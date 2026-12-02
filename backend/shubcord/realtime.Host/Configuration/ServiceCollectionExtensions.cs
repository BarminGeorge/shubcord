using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.IdentityModel.Tokens;
using realtime.Host.Application;
using realtime.Host.Health;
using realtime.Host.Integrations;
using realtime.Host.State;
using realtime.Host.Transport;

namespace realtime.Host.Configuration;

public static class ServiceCollectionExtensions
{
    public static IServiceCollection AddRealtime(this IServiceCollection services, IConfiguration configuration)
    {
        services.AddSignalR(options =>
        {
            options.KeepAliveInterval = TimeSpan.FromSeconds(15);
            options.ClientTimeoutInterval = TimeSpan.FromSeconds(30);
            options.MaximumParallelInvocationsPerClient = 2;
            options.EnableDetailedErrors = false;
        });
        services.AddSingleton(TimeProvider.System);
        services.AddSingleton<ConnectionTickets>();
        services.AddSingleton<ServerSubscriptions>();
        services.AddSingleton<MembershipChecks>();
        services.AddSingleton<RealtimeSender>();
        services.AddSingleton<RealtimeHealth>();
        services.AddRealtimeMessaging(configuration);
        services.AddHostedService<MembershipRetryWorker>();
        if (configuration["RabbitMq:Host"] is { Length: > 0 })
            services.AddHostedService<DependencyReadinessWorker>();
        services.AddSingleton<AppUserDirectory>();
        services.AddHttpClient(nameof(AppUserDirectory), client =>
        {
            client.Timeout = TimeSpan.FromSeconds(2);
            if (Uri.TryCreate(configuration["InternalApi:AppUrl"], UriKind.Absolute, out var address) &&
                address.Scheme is "http" or "https")
                client.BaseAddress = address;
        }).ConfigurePrimaryHttpMessageHandler(() => new HttpClientHandler { AllowAutoRedirect = false })
            .RedactLoggedHeaders(_ => true);

        var auth = configuration.GetSection("Auth");
        services.AddAuthentication()
            .AddJwtBearer(options =>
            {
                options.Authority = auth["Authority"];
                options.Audience = auth["Audience"];
                if (auth["MetadataAddress"] is { Length: > 0 } metadataAddress)
                    options.MetadataAddress = metadataAddress;
                options.RequireHttpsMetadata = auth.GetValue("RequireHttpsMetadata", true);
                options.MapInboundClaims = false;
                options.IncludeErrorDetails = false;
                options.TokenValidationParameters = new TokenValidationParameters
                {
                    ValidateIssuer = true,
                    ValidIssuer = options.Authority,
                    ValidateAudience = true,
                    ValidateIssuerSigningKey = true,
                    ValidateLifetime = true,
                    ClockSkew = TimeSpan.FromMinutes(2)
                };
                options.Events = new JwtBearerEvents
                {
                    OnTokenValidated = context =>
                    {
                        var clock = context.HttpContext.RequestServices.GetRequiredService<TimeProvider>();
                        if (context.SecurityToken.ValidTo <= clock.GetUtcNow().UtcDateTime ||
                            new[] { "jti", "iss", "sub" }.Any(type =>
                                string.IsNullOrWhiteSpace(context.Principal?.FindFirst(claim => claim.Type == type)?.Value)))
                        {
                            context.Fail("Invalid access token.");
                        }

                        return Task.CompletedTask;
                    }
                };
            })
            .AddScheme<AuthenticationSchemeOptions, TicketAuthenticationHandler>(
                TicketAuthenticationHandler.SchemeName, _ => { });
        services.AddAuthorizationBuilder()
            .AddPolicy("IssueTicket", policy => policy
                .AddAuthenticationSchemes(JwtBearerDefaults.AuthenticationScheme).RequireAuthenticatedUser())
            .AddPolicy("ConnectRealtime", policy => policy
                .AddAuthenticationSchemes(TicketAuthenticationHandler.SchemeName).RequireAuthenticatedUser());
        services.AddHealthChecks()
            .AddCheck<RealtimeHealth>("background", tags: ["live"])
            .AddCheck<RealtimeHealth>("dependencies", tags: ["ready"]);
        return services;
    }
}
