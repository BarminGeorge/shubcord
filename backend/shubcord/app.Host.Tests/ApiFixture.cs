using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text.Json;
using app.Application.Abstractions;
using app.Application.Errors;
using app.Domain.Servers;
using app.Domain.UserProfiles;
using app.Infrastructure.Configuration;
using app.Infrastructure.Persistence;
using app.Infrastructure.Tests;
using FluentResults;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Hosting;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Protocols.OpenIdConnect;
using Microsoft.IdentityModel.Tokens;
using Testcontainers.PostgreSql;
using Testcontainers.RabbitMq;

namespace app.Host.Tests;

[Category("Integration")]
public abstract class ApiFixture
{
    private protected const string Issuer = "https://issuer.example";
    private protected const string Subject = "external-subject";
    private protected const string Audience = "app-host-tests";
    private protected const string Header = "X-Internal-Api-Key";
    private protected const string Key = "internal-api-test-key";
    private protected const string ResolvePath = "/internal/v1/users/resolve";
    private protected static readonly Guid UserId = Guid.NewGuid();
    private protected static readonly Guid OwnerId = Guid.NewGuid();
    private protected static readonly Guid MemberId = Guid.NewGuid();
    private protected static readonly Guid ServerId = Guid.NewGuid();
    private protected static readonly Guid ChannelId = Guid.NewGuid();
    private protected static readonly Guid OtherServerId = Guid.NewGuid();
    private protected static readonly Guid LocalSubject = Guid.NewGuid();
    private protected static readonly Guid LocalProfileId = Guid.NewGuid();
    private protected static readonly SymmetricSecurityKey SigningKey = new(RandomNumberGenerator.GetBytes(32));
    private protected static string UserServersPath => $"/internal/v1/users/{UserId}/servers";
    private protected static string ChannelPath => $"/internal/v1/servers/{ServerId}/channels/{ChannelId}";
    private protected PostgreSqlContainer? postgres;
    private protected TestHost? host;

    [OneTimeSetUp]
    public async Task StartApp()
    {
        postgres = new PostgreSqlBuilder("postgres:16-alpine").Build();
        await postgres.StartAsync();
        host = CreateHost();
        await using var scope = host.Services.CreateAsyncScope();
        await scope.ServiceProvider.MigrateDatabasesAsync(CancellationToken.None);
        await ReadModelTestSchema.CreateAsync(postgres.GetConnectionString());
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();

        var now = DateTimeOffset.UtcNow;
        var server = ServerFactory.Create(ServerId, OwnerId, "Server", ChannelId, now);
        var other = ServerFactory.Create(OtherServerId, MemberId, "Other", Guid.NewGuid(), now);
        db.UserProfiles.AddRange(
            UserProfile.Create(UserId, Issuer, Subject, "User", now),
            UserProfile.Create(MemberId, Issuer, "member", "Member", now),
            UserProfile.Create(OwnerId, Issuer, "owner", "Owner", now),
            UserProfile.Create(LocalProfileId, "local", LocalSubject.ToString(), "Local user", now));
        db.Servers.AddRange(server.Server, other.Server);
        db.ServerMembers.AddRange(server.OwnerMembership, other.OwnerMembership,
            ServerMember.Create(ServerId, MemberId, now), ServerMember.Create(ServerId, LocalProfileId, now));
        db.Channels.AddRange(server.DefaultChannel, other.DefaultChannel);
        await db.SaveChangesAsync();
    }

    [OneTimeTearDown]
    public async Task StopApp()
    {
        if (host is not null)
            await host.DisposeAsync();
        if (postgres is not null)
            await postgres.DisposeAsync();
    }

    private protected TestHost CreateHost(string configuredKey = Key, string? environment = null, string? authority = null) =>
        new(configuredKey, postgres!.GetConnectionString(), environment ?? Environments.Production, authority);

    private protected static string MembershipPath(Guid userId) => $"/internal/v1/servers/{ServerId}/members/{userId}";

    private protected static HttpClient CreateAuthenticatedClient(WebApplicationFactory<Program> host)
    {
        var client = host.CreateClient();
        client.DefaultRequestHeaders.Add(Header, Key);
        return client;
    }

    private protected static Task AssertNotFound(HttpResponseMessage response) =>
        AssertProblem(response, HttpStatusCode.NotFound, "resource.not_found");

    private protected static async Task AssertProblem(HttpResponseMessage response, HttpStatusCode status, string code)
    {
        Assert.That(response.StatusCode, Is.EqualTo(status));
        Assert.That(response.Content.Headers.ContentType?.MediaType, Is.EqualTo("application/problem+json"));
        var body = await response.Content.ReadFromJsonAsync<JsonElement>();
        Assert.That(body.GetProperty("status").GetInt32(), Is.EqualTo((int)status));
        Assert.That(body.GetProperty("code").GetString(), Is.EqualTo(code));
    }

    private protected static string CreateToken(bool includeJti = true, bool includeSubject = true, bool includeName = true, string subject = Subject)
    {
        var claims = new Dictionary<string, object>();
        if (includeJti)
            claims.Add("jti", Guid.NewGuid().ToString());
        if (includeSubject)
            claims.Add("sub", subject);
        if (includeName)
            claims.Add("name", "Name in JWT");

        return new JsonWebTokenHandler().CreateToken(new SecurityTokenDescriptor
        {
            Issuer = Issuer,
            Audience = Audience,
            Claims = claims,
            Expires = DateTime.UtcNow.AddMinutes(5),
            SigningCredentials = new SigningCredentials(SigningKey, SecurityAlgorithms.HmacSha256)
        });
    }

    private protected sealed class UnavailableUserProfile : ICurrentUserProfile
    {
        public Task<Result<Guid>> GetUserIdAsync(CancellationToken ct) =>
            Task.FromResult(Result.Fail<Guid>(ApplicationErrors.PersistenceConflict));
    }

    private protected sealed class UserInfoHandler : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Assert.That(request.RequestUri, Is.EqualTo(new Uri($"{Issuer}/oidc/v1/userinfo")));
            Assert.That(request.Headers.Authorization?.Scheme, Is.EqualTo("Bearer"));

            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = JsonContent.Create(new { name = "Name in userinfo" })
            });
        }
    }

    private protected sealed class TestHost(string key, string connectionString, string environment, string? authority = null,
        RabbitMqContainer? broker = null) :
        WebApplicationFactory<Program>
    {
        protected override void ConfigureWebHost(IWebHostBuilder builder)
        {
            builder.UseEnvironment(environment);
            builder.UseSetting("Auth:Authority", authority ?? string.Empty);
            builder.UseSetting("ConnectionStrings:Postgres", connectionString);
            builder.UseSetting("RabbitMq:Host", broker?.Hostname ?? "localhost");
            if (broker != null)
                builder.UseSetting("RabbitMq:Port", broker.GetMappedPublicPort(5672).ToString());
            builder.UseSetting("RabbitMq:Username", "rabbitmq");
            builder.UseSetting("RabbitMq:Password", "rabbitmq");
            builder.UseSetting("InternalApi:Key", key);
            // HTTP queries only use PostgreSQL. The test fixture applies its migrations.
            builder.ConfigureServices(services =>
            {
                if (broker is null)
                    services.RemoveAll<IHostedService>();
                services.Configure<JwtBearerOptions>(JwtBearerDefaults.AuthenticationScheme, options =>
                {
                    if (authority is null)
                        options.TokenValidationParameters.ValidIssuer = Issuer;
                    options.TokenValidationParameters.ValidAudience = Audience;
                    options.TokenValidationParameters.IssuerSigningKey = SigningKey;
                });
            });
        }
    }
}
