using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Net.WebSockets;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.SignalR;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Http;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Tokens;
using NUnit.Framework;
using OpenTelemetry.Trace;
using realtime.Host.State;
using Serilog.Formatting.Compact;

namespace realtime.Host.Tests;

public sealed class TicketConnectionTests
{
    private const string Issuer = "https://oidc.test";
    private const string Audience = "realtime-tests";
    private const string InternalKey = "test-only-internal-key";
    private const string Hub = "/hub?access_token=";
    private readonly Guid userId = Guid.NewGuid();

    [Test]
    public async Task TicketUsesJwksAndOpensARealWebSocket()
    {
        using var key = RSA.Create(2048);
        var builder = WebApplication.CreateBuilder();
        builder.WebHost.UseUrls("http://127.0.0.1:0");
        Configure(builder.Configuration, builder.Services, key, HttpStatusCode.OK);
        var identity = new ConnectionIdentity();
        builder.Services.AddSignalR(options => options.AddFilter(identity));
        await using var app = Program.Build(builder);
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(15));
        await app.StartAsync(timeout.Token);
        var address = new Uri(app.Urls.Single());
        using var client = new HttpClient { BaseAddress = address };

        var expiry = DateTimeOffset.FromUnixTimeSeconds(DateTimeOffset.UtcNow.AddMinutes(2).ToUnixTimeSeconds());
        var ticket = await Issue(client, Token(key, expiry));
        Assert.That(ticket.Ticket, Does.Match("^[0-9A-F]{64}$"));
        Assert.That(ticket.ExpiresAt, Is.EqualTo(ticket.AuthenticationExpiresAt.AddMinutes(-1))
            .Within(TimeSpan.FromSeconds(5)));
        Assert.That(ticket.AuthenticationExpiresAt, Is.EqualTo(expiry));
        Assert.That(ticket.ExpiresIn, Is.EqualTo(60));

        using var socket = new ClientWebSocket();
        var socketAddress = new UriBuilder(address)
        {
            Scheme = "ws",
            Path = "/hub",
            Query = $"access_token={ticket.Ticket}"
        };
        await socket.ConnectAsync(socketAddress.Uri, timeout.Token);
        await Handshake(socket, timeout.Token);
        Assert.That(await identity.UserIdentifier.Task.WaitAsync(timeout.Token), Is.EqualTo(userId.ToString()));
        await socket.CloseAsync(WebSocketCloseStatus.NormalClosure, null, timeout.Token);
    }

    [TestCase("broken")]
    [TestCase("signature")]
    [TestCase("issuer")]
    [TestCase("audience")]
    [TestCase("missing-jti")]
    [TestCase("blank-jti")]
    [TestCase("expired")]
    public async Task InvalidAccessTokenIsRejectedBeforeAppLookup(string scenario)
    {
        using var key = RSA.Create(2048);
        using var differentKey = RSA.Create(2048);
        await using var factory = Factory(key, HttpStatusCode.ServiceUnavailable);
        using var client = factory.CreateClient();
        var expiry = scenario == "expired" ? DateTimeOffset.UtcNow.AddSeconds(-20) : DateTimeOffset.UtcNow.AddMinutes(2);
        var token = scenario == "broken" ? "invalid-jwt-test-marker" : Token(
            scenario == "signature" ? differentKey : key, expiry,
            scenario == "issuer" ? "https://invalid-issuer.test" : Issuer,
            scenario == "audience" ? "other" : Audience,
            scenario == "missing-jti" ? null : scenario == "blank-jti" ? "   " : "token-id");

        using var response = await PostTicket(client, token);
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.Unauthorized));
    }

    [TestCase(HttpStatusCode.ServiceUnavailable, HttpStatusCode.ServiceUnavailable)]
    [TestCase(HttpStatusCode.Unauthorized, HttpStatusCode.ServiceUnavailable)]
    [TestCase(HttpStatusCode.NotFound, HttpStatusCode.Unauthorized)]
    public async Task AppFailurePreventsIssuingTicket(HttpStatusCode appStatus, HttpStatusCode expected)
    {
        using var key = RSA.Create(2048);
        await using var factory = Factory(key, appStatus);
        using var client = factory.CreateClient();

        using var response = await PostTicket(client, Token(key, DateTimeOffset.UtcNow.AddMinutes(2)));
        Assert.That(response.StatusCode, Is.EqualTo(expected));
    }

    [TestCase("application/json", "unsupported-test-charset")]
    [TestCase("text/html", "utf-8")]
    public async Task UnreadableAppResponseReturnsServiceUnavailable(string mediaType, string charset)
    {
        using var key = RSA.Create(2048);
        await using var factory = Factory(key, HttpStatusCode.OK, resolve: _ =>
        {
            var content = new StringContent(JsonSerializer.Serialize(new { userId }), Encoding.UTF8, mediaType);
            content.Headers.ContentType!.CharSet = charset;
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = content });
        });
        using var client = factory.CreateClient();

        using var response = await PostTicket(client, Token(key, DateTimeOffset.UtcNow.AddMinutes(2)));

        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.ServiceUnavailable));
    }

    [Test]
    public async Task AppLookupTimeoutReturnsServiceUnavailable()
    {
        using var key = RSA.Create(2048);
        await using var factory = Factory(key, HttpStatusCode.OK, resolve: async cancellationToken =>
        {
            await Task.Delay(Timeout.InfiniteTimeSpan, cancellationToken);
            throw new AssertionException("The app lookup should time out.");
        });
        using var client = factory.CreateClient();
        using var watchdog = new CancellationTokenSource(TimeSpan.FromSeconds(10));

        using var response = await PostTicket(client, Token(key, DateTimeOffset.UtcNow.AddMinutes(2)), watchdog.Token);

        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.ServiceUnavailable));
    }

    [Test]
    public async Task CancelingTicketRequestCancelsAppLookupAndAllowsRetry()
    {
        using var key = RSA.Create(2048);
        var started = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var canceled = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        await using var factory = Factory(key, HttpStatusCode.OK, resolve: async cancellationToken =>
        {
            if (started.TrySetResult())
            {
                try
                {
                    await Task.Delay(Timeout.InfiniteTimeSpan, cancellationToken);
                }
                catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
                {
                    canceled.TrySetResult();
                    throw;
                }
            }

            return new HttpResponseMessage(HttpStatusCode.OK) { Content = JsonContent.Create(new { userId }) };
        });
        using var client = factory.CreateClient();
        using var stopRequest = new CancellationTokenSource();
        using var watchdog = new CancellationTokenSource(TimeSpan.FromSeconds(10));
        var token = Token(key, DateTimeOffset.UtcNow.AddMinutes(2));
        var pending = PostTicket(client, token, stopRequest.Token);

        await started.Task.WaitAsync(watchdog.Token);
        await stopRequest.CancelAsync();

        Func<Task> waitForRequest = async () =>
        {
            using var response = await pending.WaitAsync(watchdog.Token);
        };
        Assert.CatchAsync<OperationCanceledException>(waitForRequest);
        await canceled.Task.WaitAsync(watchdog.Token);
        await Issue(client, token);
    }

    [Test]
    public async Task OnlyOneOfTwoConcurrentConnectionsConsumesATicket()
    {
        using var key = RSA.Create(2048);
        await using var factory = Factory(key, HttpStatusCode.OK);
        using var client = factory.CreateClient();
        var ticket = await Issue(client, Token(key, DateTimeOffset.UtcNow.AddMinutes(2)));
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(10));

        var results = await Task.WhenAll(TryConnect(factory, ticket.Ticket, timeout.Token),
            TryConnect(factory, ticket.Ticket, timeout.Token));
        Assert.That(results, Is.EquivalentTo(new[] { true, false }));
        Assert.That(await TryConnect(factory, ticket.Ticket, timeout.Token), Is.False);
    }

    [Test]
    public async Task OneUserCannotHoldMoreThanTheLimitOfUnusedTickets()
    {
        using var key = RSA.Create(2048);
        await using var factory = Factory(key, HttpStatusCode.OK);
        using var client = factory.CreateClient();
        var token = Token(key, DateTimeOffset.UtcNow.AddMinutes(2));
        var tickets = new List<TicketResponse>();
        for (var i = 0; i < ConnectionTickets.PerUserLimit; i++)
            tickets.Add(await Issue(client, token));

        using (var limited = await PostTicket(client, token))
            Assert.That(limited.StatusCode, Is.EqualTo(HttpStatusCode.TooManyRequests));

        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(10));
        Assert.That(await TryConnect(factory, tickets[0].Ticket, timeout.Token), Is.True);
        using var afterUse = await PostTicket(client, token);
        Assert.That(afterUse.StatusCode, Is.EqualTo(HttpStatusCode.OK), "A consumed ticket frees its slot.");
    }

    [Test]
    public void TicketLimitOfOneUserDoesNotAffectOthers()
    {
        var clock = new AdjustableClock();
        var tickets = new ConnectionTickets(clock);
        var greedy = Guid.NewGuid();
        var expiry = clock.GetUtcNow().AddMinutes(2);
        for (var i = 0; i < ConnectionTickets.PerUserLimit; i++)
            Assert.That(tickets.Issue(greedy, expiry).Failure, Is.EqualTo(TicketFailure.None));

        Assert.That(tickets.Issue(greedy, expiry).Failure, Is.EqualTo(TicketFailure.Limited));
        Assert.That(tickets.Issue(Guid.NewGuid(), expiry).Failure, Is.EqualTo(TicketFailure.None));

        clock.Offset = TimeSpan.FromSeconds(61);
        Assert.That(tickets.Issue(greedy, expiry.AddMinutes(5)).Failure, Is.EqualTo(TicketFailure.None),
            "Expired tickets no longer count against the limit.");
    }

    [Test]
    public async Task FullStoreRejectsNewTicketsAndRecoversAsSlotsFreeUp()
    {
        using var key = RSA.Create(2048);
        var clock = new AdjustableClock();
        await using var factory = Factory(key, HttpStatusCode.OK, clock);
        using var client = factory.CreateClient();
        var tickets = factory.Services.GetRequiredService<ConnectionTickets>();
        var expiry = clock.GetUtcNow().AddMinutes(3);
        var first = tickets.Issue(Guid.NewGuid(), expiry).Ticket!;
        for (var i = 1; i < ConnectionTickets.Capacity; i++)
            Assert.That(tickets.Issue(Guid.NewGuid(), expiry).Failure, Is.EqualTo(TicketFailure.None));
        var token = Token(key, expiry);

        using (var exhausted = await PostTicket(client, token))
            Assert.That(exhausted.StatusCode, Is.EqualTo(HttpStatusCode.ServiceUnavailable));

        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(10));
        Assert.That(await TryConnect(factory, first.Ticket, timeout.Token), Is.True);
        await Issue(client, token);

        clock.Offset = TimeSpan.FromSeconds(61);
        await Issue(client, token);
    }

    [Test]
    public async Task TicketExpiresWithoutWaitingForJwtExpiry()
    {
        using var key = RSA.Create(2048);
        var clock = new AdjustableClock();
        await using var factory = Factory(key, HttpStatusCode.OK, clock);
        using var client = factory.CreateClient();
        var ticket = await Issue(client, Token(key, DateTimeOffset.UtcNow.AddMinutes(2)));

        clock.Offset = TimeSpan.FromSeconds(61);
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(10));
        Assert.That(await TryConnect(factory, ticket.Ticket, timeout.Token), Is.False);
    }

    [Test]
    public async Task RejectsNegotiationAndNonWebSocketTransportsWithoutConsumingTicket()
    {
        using var key = RSA.Create(2048);
        await using var factory = Factory(key, HttpStatusCode.OK);
        using var client = factory.CreateClient();
        var ticket = await Issue(client, Token(key, DateTimeOffset.UtcNow.AddMinutes(2)));
        using var negotiate = await client.PostAsync($"/hub/negotiate?access_token={ticket.Ticket}", null);
        Assert.That(negotiate.StatusCode, Is.EqualTo(HttpStatusCode.NotFound));

        using var sse = new HttpRequestMessage(HttpMethod.Get, Hub + ticket.Ticket);
        sse.Headers.Accept.ParseAdd("text/event-stream");
        using var sseResponse = await client.SendAsync(sse);
        using var polling = await client.GetAsync(Hub + ticket.Ticket);
        Assert.That(sseResponse.StatusCode, Is.EqualTo(HttpStatusCode.BadRequest));
        Assert.That(polling.StatusCode, Is.EqualTo(HttpStatusCode.BadRequest));
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(10));
        Assert.That(await TryConnect(factory, ticket.Ticket, timeout.Token), Is.True);
    }

    [Test]
    public async Task JwtExpiryCapsTicketAndClosesSocket()
    {
        using var key = RSA.Create(2048);
        await using var factory = Factory(key, HttpStatusCode.OK);
        using var client = factory.CreateClient();
        var expiry = DateTimeOffset.FromUnixTimeSeconds(DateTimeOffset.UtcNow.AddSeconds(12).ToUnixTimeSeconds());
        var ticket = await Issue(client, Token(key, expiry));
        Assert.That(ticket.ExpiresAt, Is.EqualTo(expiry));
        Assert.That(ticket.AuthenticationExpiresAt, Is.EqualTo(expiry));
        Assert.That(ticket.ExpiresIn, Is.InRange(1, 12));
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(20));
        using var socket = await Connect(factory, ticket.Ticket, timeout.Token);
        await Handshake(socket, timeout.Token);

        var buffer = new byte[256];
        WebSocketReceiveResult result;
        do
        {
            result = await socket.ReceiveAsync(new ArraySegment<byte>(buffer), timeout.Token);
        } while (result.MessageType != WebSocketMessageType.Close);
        Assert.That(DateTimeOffset.UtcNow, Is.GreaterThanOrEqualTo(expiry));
    }

    [Test]
    public async Task SuccessfulAndRejectedRequestsKeepSecretsOutOfDiagnostics()
    {
        using var key = RSA.Create(2048);
        await using var capture = new RealtimeWebApplicationFactory();
        await using var factory = capture.WithWebHostBuilder(builder => builder
            .ConfigureAppConfiguration((_, config) => Configure(config))
            .ConfigureServices(services => Configure(services, key, HttpStatusCode.OK)));
        using var client = factory.CreateClient();
        var jwt = Token(key, DateTimeOffset.UtcNow.AddMinutes(2));
        var ticket = await Issue(client, jwt);
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(10));
        Assert.That(await TryConnect(factory, ticket.Ticket, timeout.Token), Is.True);
        Assert.That(await TryConnect(factory, ticket.Ticket, timeout.Token), Is.False);
        const string invalidJwt = "invalid-jwt-diagnostic-marker";
        using var rejected = await PostTicket(client, invalidJwt);
        Assert.That(rejected.StatusCode, Is.EqualTo(HttpStatusCode.Unauthorized));

        Assert.That(factory.Services.GetRequiredService<TracerProvider>().ForceFlush(5000), Is.True);
        Assert.That(capture.ExportedTraces, Is.Not.Empty);
        Assert.That(capture.Logs, Is.Not.Empty);
        using var logs = new StringWriter();
        var formatter = new RenderedCompactJsonFormatter();
        foreach (var entry in capture.Logs)
            formatter.Format(entry, logs);
        var traces = string.Join("\n", capture.ExportedTraces.Select(Encoding.UTF8.GetString));
        foreach (var secret in new[] { jwt, invalidJwt, ticket.Ticket, InternalKey, "access_token=" })
        {
            Assert.That(logs.ToString(), Does.Not.Contain(secret));
            Assert.That(traces, Does.Not.Contain(secret));
        }
    }

    private Microsoft.AspNetCore.Mvc.Testing.WebApplicationFactory<Program> Factory(
        RSA key, HttpStatusCode appStatus, TimeProvider? clock = null,
        Func<CancellationToken, Task<HttpResponseMessage>>? resolve = null)
    {
        var capture = new RealtimeWebApplicationFactory();
        return capture.WithWebHostBuilder(builder => builder
            .ConfigureAppConfiguration((_, config) => Configure(config))
            .ConfigureServices(services =>
            {
                Configure(services, key, appStatus, resolve);
                if (clock is not null)
                    services.AddSingleton(clock);
            }));
    }

    private void Configure(IConfigurationBuilder configuration, IServiceCollection services, RSA key,
        HttpStatusCode appStatus)
    {
        Configure(configuration);
        Configure(services, key, appStatus);
    }

    private static void Configure(IConfigurationBuilder config) => config.AddInMemoryCollection(new Dictionary<string, string?>
    {
        ["Auth:Authority"] = Issuer,
        ["Auth:Audience"] = Audience,
        ["InternalApi:Key"] = InternalKey,
        ["InternalApi:AppUrl"] = "http://app.test"
    });

    private void Configure(IServiceCollection services, RSA key, HttpStatusCode status,
        Func<CancellationToken, Task<HttpResponseMessage>>? resolve = null)
    {
        var publicKey = key.ExportParameters(false);
        services.Configure<JwtBearerOptions>(JwtBearerDefaults.AuthenticationScheme, options =>
        {
            options.BackchannelHttpHandler = new StubHandler((request, _) =>
            {
                object document = request.RequestUri!.AbsolutePath switch
                {
                    "/.well-known/openid-configuration" => new { issuer = Issuer, jwks_uri = $"{Issuer}/jwks" },
                    "/jwks" => new
                    {
                        keys = new[]
                        {
                            new
                            {
                                kty = "RSA",
                                kid = "test-key",
                                alg = "RS256",
                                n = Base64UrlEncoder.Encode(publicKey.Modulus),
                                e = Base64UrlEncoder.Encode(publicKey.Exponent)
                            }
                        }
                    },
                    _ => throw new InvalidOperationException("Unexpected discovery request.")
                };
                return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = JsonContent.Create(document) });
            });
        });
        services.PostConfigure<HttpClientFactoryOptions>("AppUserDirectory", options =>
            options.HttpMessageHandlerBuilderActions.Add(builder => builder.PrimaryHandler =
                new StubHandler(async (request, cancellationToken) =>
                {
                    Assert.That(request.Headers.GetValues("X-Internal-Api-Key"), Is.EqualTo(new[] { InternalKey }));
                    Assert.That(request.Headers.Authorization, Is.Null);
                    if (request.RequestUri!.AbsolutePath == $"/internal/v1/users/{userId}/servers")
                    {
                        Assert.That(request.Method, Is.EqualTo(HttpMethod.Get));
                        return new HttpResponseMessage(HttpStatusCode.OK)
                        {
                            Content = JsonContent.Create(new { serverIds = Array.Empty<Guid>() })
                        };
                    }

                    Assert.That(request.Method, Is.EqualTo(HttpMethod.Post));
                    Assert.That(request.RequestUri.AbsolutePath, Is.EqualTo("/internal/v1/users/resolve"));
                    var body = await request.Content!.ReadFromJsonAsync<JsonElement>(cancellationToken);
                    Assert.That(body.GetProperty("iss").GetString(), Is.EqualTo(Issuer));
                    Assert.That(body.GetProperty("sub").GetString(), Is.EqualTo("test-user"));
                    if (resolve is not null)
                        return await resolve(cancellationToken);
                    return new HttpResponseMessage(status) { Content = JsonContent.Create(new { userId }) };
                })));
    }

    private static string Token(RSA key, DateTimeOffset expiry, string issuer = Issuer, string audience = Audience,
        string? jti = "token-id")
    {
        var payload = new Dictionary<string, object>
        {
            ["iss"] = issuer,
            ["sub"] = "test-user",
            ["aud"] = audience,
            ["exp"] = expiry.ToUnixTimeSeconds()
        };
        if (jti is not null)
            payload.Add("jti", jti);
        return new JsonWebTokenHandler().CreateToken(JsonSerializer.Serialize(payload),
            new SigningCredentials(new RsaSecurityKey(key) { KeyId = "test-key" }, SecurityAlgorithms.RsaSha256));
    }

    private static async Task<HttpResponseMessage> PostTicket(HttpClient client, string token,
        CancellationToken cancellationToken = default)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, "/hub/ticket");
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        return await client.SendAsync(request, cancellationToken);
    }

    private static async Task<TicketResponse> Issue(HttpClient client, string token)
    {
        using var response = await PostTicket(client, token);
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        Assert.That(response.Headers.CacheControl?.NoStore, Is.True);
        return (await response.Content.ReadFromJsonAsync<TicketResponse>())!;
    }

    private static Task<WebSocket> Connect(Microsoft.AspNetCore.Mvc.Testing.WebApplicationFactory<Program> factory,
        string ticket, CancellationToken cancellationToken) =>
        factory.Server.CreateWebSocketClient().ConnectAsync(new Uri($"ws://localhost{Hub}{ticket}"), cancellationToken);

    private static async Task<bool> TryConnect(Microsoft.AspNetCore.Mvc.Testing.WebApplicationFactory<Program> factory,
        string ticket, CancellationToken cancellationToken)
    {
        try
        {
            using var socket = await Connect(factory, ticket, cancellationToken);
            await Handshake(socket, cancellationToken);
            await socket.CloseAsync(WebSocketCloseStatus.NormalClosure, null, cancellationToken);
            return true;
        }
        catch (InvalidOperationException exception) when (exception.Message.Contains("401", StringComparison.Ordinal))
        {
            return false;
        }
    }

    private static async Task Handshake(WebSocket socket, CancellationToken cancellationToken)
    {
        await socket.SendAsync(new ArraySegment<byte>(Encoding.UTF8.GetBytes("{\"protocol\":\"json\",\"version\":1}\u001e")),
            WebSocketMessageType.Text, true, cancellationToken);
        var buffer = new byte[256];
        var response = await socket.ReceiveAsync(new ArraySegment<byte>(buffer), cancellationToken);
        Assert.That(Encoding.UTF8.GetString(buffer, 0, response.Count), Is.EqualTo("{}\u001e"));
    }

    private sealed class AdjustableClock : TimeProvider
    {
        public TimeSpan Offset { get; set; }
        public override DateTimeOffset GetUtcNow() => DateTimeOffset.UtcNow + Offset;
    }

    private sealed class ConnectionIdentity : IHubFilter
    {
        public TaskCompletionSource<string?> UserIdentifier { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public Task OnConnectedAsync(HubLifetimeContext context, Func<HubLifetimeContext, Task> next)
        {
            UserIdentifier.TrySetResult(context.Context.UserIdentifier);
            return next(context);
        }
    }

    private sealed class StubHandler(Func<HttpRequestMessage, CancellationToken, Task<HttpResponseMessage>> respond)
        : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) =>
            respond(request, cancellationToken);
    }
}
