using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text.Json;
using app.Domain.Servers;
using app.Domain.UserProfiles;
using app.Infrastructure.Configuration;
using app.Infrastructure.Persistence;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Hosting;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Tokens;
using Testcontainers.PostgreSql;

namespace app.Host.Tests;

[Category("Integration")]
public sealed class InternalApiTests
{
    private const string Issuer = "https://issuer.example";
    private const string Subject = "external-subject";
    private const string Audience = "app-host-tests";
    private const string Header = "X-Internal-Api-Key";
    private const string Key = "internal-api-test-key";
    private const string ResolvePath = "/internal/v1/users/resolve";
    private static readonly Guid UserId = Guid.NewGuid();
    private static readonly Guid OwnerId = Guid.NewGuid();
    private static readonly Guid MemberId = Guid.NewGuid();
    private static readonly Guid ServerId = Guid.NewGuid();
    private static readonly Guid ChannelId = Guid.NewGuid();
    private static readonly Guid OtherServerId = Guid.NewGuid();
    private static readonly Guid LocalSubject = Guid.NewGuid();
    private static readonly Guid LocalProfileId = Guid.NewGuid();
    private static readonly SymmetricSecurityKey SigningKey = new(RandomNumberGenerator.GetBytes(32));
    private static readonly TestCaseData[] MembershipCases =
    [
        new(UserId, false, false),
        new(MemberId, true, false),
        new(OwnerId, true, true)
    ];
    private static string UserServersPath => $"/internal/v1/users/{UserId}/servers";
    private static string ChannelPath => $"/internal/v1/servers/{ServerId}/channels/{ChannelId}";
    private PostgreSqlContainer? postgres;
    private TestHost? host;

    [OneTimeSetUp]
    public async Task StartApp()
    {
        postgres = new PostgreSqlBuilder("postgres:16-alpine").Build();
        await postgres.StartAsync();
        host = CreateHost();
        await using var scope = host.Services.CreateAsyncScope();
        await scope.ServiceProvider.MigrateDatabasesAsync(CancellationToken.None);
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

    [Test]
    public async Task ResolveReturnsInternalUserId()
    {
        using var client = CreateAuthenticatedClient(host!);
        using var response = await client.PostAsJsonAsync(ResolvePath, new { iss = Issuer, sub = Subject });

        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        var body = await response.Content.ReadFromJsonAsync<JsonElement>();
        Assert.That(body.GetProperty("userId").GetGuid(), Is.EqualTo(UserId));
    }

    [Test]
    public async Task ExistingUserWithoutMembershipsReturnsEmptyList()
    {
        using var client = CreateAuthenticatedClient(host!);

        var body = await client.GetFromJsonAsync<JsonElement>(UserServersPath);

        Assert.That(body.GetProperty("serverIds").GetArrayLength(), Is.Zero);
    }

    [Test]
    public async Task OwnerServerAppearsInMembershipList()
    {
        using var client = CreateAuthenticatedClient(host!);
        var body = await client.GetFromJsonAsync<JsonElement>($"/internal/v1/users/{OwnerId}/servers");

        Assert.That(body.GetProperty("serverIds").EnumerateArray().Select(item => item.GetGuid()),
            Is.EqualTo(new[] { ServerId }));
    }

    [TestCaseSource(nameof(MembershipCases))]
    public async Task MembershipReturnsBothFlags(Guid userId, bool isMember, bool isOwner)
    {
        using var client = CreateAuthenticatedClient(host!);

        var body = await client.GetFromJsonAsync<JsonElement>(MembershipPath(userId));

        Assert.That(body.GetProperty("isMember").GetBoolean(), Is.EqualTo(isMember));
        Assert.That(body.GetProperty("isOwner").GetBoolean(), Is.EqualTo(isOwner));
    }

    [Test]
    public async Task MissingServerReturnsBothMembershipFlagsFalse()
    {
        using var client = CreateAuthenticatedClient(host!);
        var body = await client.GetFromJsonAsync<JsonElement>($"/internal/v1/servers/{Guid.NewGuid()}/members/{OwnerId}");

        Assert.That(body.GetProperty("isMember").GetBoolean(), Is.False);
        Assert.That(body.GetProperty("isOwner").GetBoolean(), Is.False);
    }

    [Test]
    public async Task ChannelLookupReturnsIdsForMatchingServer()
    {
        using var client = CreateAuthenticatedClient(host!);
        var body = await client.GetFromJsonAsync<JsonElement>(ChannelPath);

        Assert.That(body.GetProperty("channelId").GetGuid(), Is.EqualTo(ChannelId));
        Assert.That(body.GetProperty("serverId").GetGuid(), Is.EqualTo(ServerId));
    }

    [Test]
    public async Task ChannelFromAnotherServerReturnsNotFound()
    {
        using var client = CreateAuthenticatedClient(host!);
        using var response = await client.GetAsync($"/internal/v1/servers/{OtherServerId}/channels/{ChannelId}");

        await AssertNotFound(response);
    }

    [TestCase(Issuer, "unknown")]
    [TestCase("https://other-issuer.example", Subject)]
    public async Task UnknownIdentityReturnsNotFound(string issuer, string subject)
    {
        using var client = CreateAuthenticatedClient(host!);
        using var response = await client.PostAsJsonAsync(ResolvePath, new { iss = issuer, sub = subject });

        await AssertNotFound(response);
    }

    [Test]
    public async Task UnknownUserReturnsNotFound()
    {
        using var client = CreateAuthenticatedClient(host!);
        using var response = await client.GetAsync($"/internal/v1/users/{Guid.NewGuid()}/servers");

        await AssertNotFound(response);
    }

    [TestCase(null)]
    [TestCase("wrong-key")]
    public async Task AllInternalRoutesRequireTheInternalKey(string? key)
    {
        using var client = host!.CreateClient();
        if (key is not null)
            client.DefaultRequestHeaders.Add(Header, key);

        using var resolve = await client.PostAsJsonAsync(ResolvePath, new { iss = Issuer, sub = Subject });
        using var servers = await client.GetAsync(UserServersPath);
        using var membership = await client.GetAsync(MembershipPath(UserId));
        using var channel = await client.GetAsync(ChannelPath);
        foreach (var response in new[] { resolve, servers, membership, channel })
            await AssertProblem(response, HttpStatusCode.Unauthorized, "unauthenticated");
    }

    [Test]
    public async Task PublicChatAcceptsAnAccessTokenWithoutChangingTheProfileName()
    {
        using var client = host!.CreateClient();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", CreateToken());
        using var servers = await client.GetAsync("/api/servers");
        var profile = await client.GetFromJsonAsync<JsonElement>("/api/v1/me");

        Assert.That(servers.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        Assert.That(profile.GetProperty("id").GetGuid(), Is.EqualTo(UserId));
        Assert.That(profile.GetProperty("displayName").GetString(), Is.EqualTo("User"));
    }

    [TestCase("/api/servers")]
    [TestCase("/api/v1/servers")]
    public async Task PublicChatRejectsRequestsWithoutAnAccessToken(string path)
    {
        using var client = host!.CreateClient();
        client.DefaultRequestHeaders.Add("X-User-Id", LocalSubject.ToString());
        using var local = await client.GetAsync(path);
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", CreateToken(includeJti: false));
        using var missingJti = await client.GetAsync(path);
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", "invalid-token");
        using var invalid = await client.GetAsync(path);

        Assert.That(new[] { local, missingJti, invalid }.Select(response => response.StatusCode),
            Is.All.EqualTo(HttpStatusCode.Unauthorized));
    }

    [Test]
    public async Task DevelopmentSpaCanUseItsExistingLocalProfile()
    {
        using var developmentHost = CreateHost(environment: Environments.Development);
        using var client = developmentHost.CreateClient();
        client.DefaultRequestHeaders.Add("X-User-Id", LocalSubject.ToString());

        var servers = await client.GetFromJsonAsync<JsonElement>("/api/servers");
        using var v1 = await client.GetAsync("/api/v1/servers");

        Assert.That(servers.EnumerateArray().Select(server => server.GetProperty("id").GetGuid()),
            Is.EqualTo(new[] { ServerId }));
        Assert.That(v1.StatusCode, Is.EqualTo(HttpStatusCode.Unauthorized));
    }

    [Test]
    public async Task DevelopmentWithAnIdentityProviderRequiresBearer()
    {
        using var developmentHost = CreateHost(environment: Environments.Development, authority: Issuer);
        using var client = developmentHost.CreateClient();
        client.DefaultRequestHeaders.Add("X-User-Id", LocalSubject.ToString());
        using var response = await client.GetAsync("/api/servers");

        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.Unauthorized));
    }

    [Test]
    public async Task EmptyKeyConfigurationDeniesRequests()
    {
        using var host = CreateHost(configuredKey: "");
        using var client = CreateAuthenticatedClient(host);
        using var response = await client.GetAsync(UserServersPath);

        await AssertProblem(response, HttpStatusCode.Unauthorized, "unauthenticated");
    }

    [Test]
    public async Task DuplicateKeyHeadersAreRejected()
    {
        using var client = host!.CreateClient();
        client.DefaultRequestHeaders.Add(Header, new[] { Key, Key });
        using var response = await client.GetAsync(UserServersPath);

        await AssertProblem(response, HttpStatusCode.Unauthorized, "unauthenticated");
    }

    [Test]
    public async Task ResolveRejectsEmptyIdentity()
    {
        using var client = CreateAuthenticatedClient(host!);
        using var response = await client.PostAsJsonAsync(ResolvePath, new { iss = " ", sub = Subject });

        await AssertProblem(response, HttpStatusCode.BadRequest, "validation_error");
    }

    [Test]
    public async Task DatabaseFailureReturnsAnInternalProblem()
    {
        var connection = new Npgsql.NpgsqlConnectionStringBuilder(postgres!.GetConnectionString())
        {
            Database = "nonexistent_database"
        };
        using var failingHost = new TestHost(Key, connection.ConnectionString, Environments.Production);
        using var client = CreateAuthenticatedClient(failingHost);
        using var response = await client.GetAsync(UserServersPath);

        await AssertProblem(response, HttpStatusCode.InternalServerError, "internal_error");
    }

    private TestHost CreateHost(string configuredKey = Key, string? environment = null, string? authority = null) =>
        new(configuredKey, postgres!.GetConnectionString(), environment ?? Environments.Production, authority);

    private static string MembershipPath(Guid userId) => $"/internal/v1/servers/{ServerId}/members/{userId}";

    private static HttpClient CreateAuthenticatedClient(WebApplicationFactory<Program> host)
    {
        var client = host.CreateClient();
        client.DefaultRequestHeaders.Add(Header, Key);
        return client;
    }

    private static Task AssertNotFound(HttpResponseMessage response) =>
        AssertProblem(response, HttpStatusCode.NotFound, "resource.not_found");

    private static async Task AssertProblem(HttpResponseMessage response, HttpStatusCode status, string code)
    {
        Assert.That(response.StatusCode, Is.EqualTo(status));
        Assert.That(response.Content.Headers.ContentType?.MediaType, Is.EqualTo("application/problem+json"));
        var body = await response.Content.ReadFromJsonAsync<JsonElement>();
        Assert.That(body.GetProperty("status").GetInt32(), Is.EqualTo((int)status));
        Assert.That(body.GetProperty("code").GetString(), Is.EqualTo(code));
    }

    private static string CreateToken(bool includeJti = true)
    {
        var claims = new Dictionary<string, object> { ["sub"] = Subject, ["name"] = "Name in JWT" };
        if (includeJti)
            claims.Add("jti", Guid.NewGuid().ToString());

        return new JsonWebTokenHandler().CreateToken(new SecurityTokenDescriptor
        {
            Issuer = Issuer,
            Audience = Audience,
            Claims = claims,
            Expires = DateTime.UtcNow.AddMinutes(5),
            SigningCredentials = new SigningCredentials(SigningKey, SecurityAlgorithms.HmacSha256)
        });
    }

    private sealed class TestHost(string key, string connectionString, string environment, string? authority = null) :
        WebApplicationFactory<Program>
    {
        protected override void ConfigureWebHost(IWebHostBuilder builder)
        {
            builder.UseEnvironment(environment);
            builder.UseSetting("Auth:Authority", authority ?? string.Empty);
            builder.UseSetting("ConnectionStrings:Postgres", connectionString);
            builder.UseSetting("RabbitMq:Host", "localhost");
            builder.UseSetting("RabbitMq:Username", "test");
            builder.UseSetting("RabbitMq:Password", "test");
            builder.UseSetting("InternalApi:Key", key);
            // HTTP queries only use PostgreSQL. The test fixture applies its migrations.
            builder.ConfigureServices(services =>
            {
                services.RemoveAll<IHostedService>();
                services.Configure<JwtBearerOptions>(JwtBearerDefaults.AuthenticationScheme, options =>
                {
                    options.TokenValidationParameters.ValidIssuer = Issuer;
                    options.TokenValidationParameters.ValidAudience = Audience;
                    options.TokenValidationParameters.IssuerSigningKey = SigningKey;
                });
            });
        }
    }
}
