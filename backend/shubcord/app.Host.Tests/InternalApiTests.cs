using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using app.Domain.Servers;
using app.Domain.UserProfiles;
using app.Infrastructure.Persistence;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Hosting;
using Testcontainers.PostgreSql;

namespace app.Host.Tests;

[Category("Integration")]
public sealed class InternalApiTests
{
    private const string Issuer = "https://issuer.example";
    private const string Subject = "external-subject";
    private const string Header = "X-Internal-Api-Key";
    private const string Key = "internal-api-test-key";
    private const string ResolvePath = "/internal/v1/users/resolve";
    private static readonly Guid UserId = Guid.NewGuid();
    private static readonly Guid OwnerId = Guid.NewGuid();
    private static readonly Guid MemberId = Guid.NewGuid();
    private static readonly Guid ServerId = Guid.NewGuid();
    private static readonly Guid ChannelId = Guid.NewGuid();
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
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        await db.Database.MigrateAsync();

        var now = DateTimeOffset.UtcNow;
        var server = ServerFactory.Create(ServerId, OwnerId, "Server", ChannelId, now);
        db.UserProfiles.AddRange(
            UserProfile.Create(UserId, Issuer, Subject, "User", now),
            UserProfile.Create(MemberId, Issuer, "member", "Member", now),
            UserProfile.Create(OwnerId, Issuer, "owner", "Owner", now));
        db.Servers.Add(server.Server);
        db.ServerMembers.AddRange(server.OwnerMembership, ServerMember.Create(ServerId, MemberId, now));
        db.Channels.Add(server.DefaultChannel);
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
        using var response = await client.GetAsync($"/internal/v1/servers/{Guid.NewGuid()}/channels/{ChannelId}");

        await AssertNotFound(response);
    }

    [Test]
    public async Task UnknownIdentityAndUnknownUserReturnNotFound()
    {
        using var client = CreateAuthenticatedClient(host!);
        using var resolve = await client.PostAsJsonAsync(ResolvePath, new { iss = Issuer, sub = "unknown" });
        using var servers = await client.GetAsync($"/internal/v1/users/{Guid.NewGuid()}/servers");

        await AssertNotFound(resolve);
        await AssertNotFound(servers);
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
        using var ready = await client.GetAsync("/internal/v1/ready");

        Assert.That(new[] { resolve, servers, membership, channel, ready }.Select(response => response.StatusCode),
            Is.All.EqualTo(HttpStatusCode.Unauthorized));
    }

    [Test]
    public async Task ReadinessSucceedsWithTheInternalKey()
    {
        using var client = CreateAuthenticatedClient(host!);
        using var ready = await client.GetAsync("/internal/v1/ready");
        Assert.That(ready.StatusCode, Is.EqualTo(HttpStatusCode.NoContent));
    }

    [Test]
    public async Task PublicChatRequiresBearerAuthentication()
    {
        using var client = host!.CreateClient();
        using var servers = await client.GetAsync("/api/v1/servers");
        Assert.That(servers.StatusCode, Is.EqualTo(HttpStatusCode.Unauthorized));
    }

    [Test]
    public async Task EmptyKeyConfigurationDeniesRequests()
    {
        using var host = CreateHost(configuredKey: "");
        using var client = CreateAuthenticatedClient(host);
        using var response = await client.GetAsync(UserServersPath);

        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.Unauthorized));
    }

    [Test]
    public async Task DuplicateKeyHeadersAreRejected()
    {
        using var client = host!.CreateClient();
        client.DefaultRequestHeaders.Add(Header, new[] { Key, Key });
        using var response = await client.GetAsync(UserServersPath);

        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.Unauthorized));
    }

    [Test]
    public async Task ResolveRejectsEmptyIdentity()
    {
        using var client = CreateAuthenticatedClient(host!);
        using var response = await client.PostAsJsonAsync(ResolvePath, new { iss = " ", sub = Subject });

        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.BadRequest));
    }

    [Test]
    public async Task InstanceEndpointReturnsReplicaSnapshotWithoutAuthentication()
    {
        using var client = host!.CreateClient();

        using var response = await client.GetAsync("/api/v1/instance");

        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        var body = await response.Content.ReadFromJsonAsync<JsonElement>();
        Assert.That(body.GetProperty("service").GetString(), Is.Not.Empty);
        Assert.That(body.GetProperty("replica").GetString(), Is.Not.Empty);
        Assert.That(body.GetProperty("metrics").GetString(), Does.Contain("/metrics"));
    }

    [Test]
    public async Task InstanceEndpointReturnsHtmlForBrowsers()
    {
        using var client = host!.CreateClient();
        using var request = new HttpRequestMessage(HttpMethod.Get, "/api/v1/instance");
        request.Headers.Accept.ParseAdd("text/html");

        using var response = await client.SendAsync(request);

        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        Assert.That(response.Content.Headers.ContentType?.MediaType, Is.EqualTo("text/html"));
        Assert.That(await response.Content.ReadAsStringAsync(), Does.Contain("Shubcord: реплика приложения"));
    }

    private TestHost CreateHost(string configuredKey = Key) => new(configuredKey, postgres!.GetConnectionString());

    private static string MembershipPath(Guid userId) => $"/internal/v1/servers/{ServerId}/members/{userId}";

    private static HttpClient CreateAuthenticatedClient(WebApplicationFactory<Program> host)
    {
        var client = host.CreateClient();
        client.DefaultRequestHeaders.Add(Header, Key);
        return client;
    }

    private static async Task AssertNotFound(HttpResponseMessage response)
    {
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.NotFound));
        var body = await response.Content.ReadFromJsonAsync<JsonElement>();
        Assert.That(body.GetProperty("code").GetString(), Is.EqualTo("resource.not_found"));
    }

    private sealed class TestHost(string key, string connectionString) : WebApplicationFactory<Program>
    {
        protected override void ConfigureWebHost(IWebHostBuilder builder)
        {
            builder.UseEnvironment(Environments.Production);
            builder.UseSetting("ConnectionStrings:Postgres", connectionString);
            builder.UseSetting("RabbitMq:Host", "localhost");
            builder.UseSetting("RabbitMq:Username", "test");
            builder.UseSetting("RabbitMq:Password", "test");
            builder.UseSetting("InternalApi:Key", key);
            // HTTP queries only use PostgreSQL. The test fixture applies its migrations.
            builder.ConfigureServices(services => services.RemoveAll<IHostedService>());
        }
    }
}
