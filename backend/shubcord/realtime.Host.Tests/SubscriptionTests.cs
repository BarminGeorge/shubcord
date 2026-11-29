using System.Net;
using System.Net.Http.Json;
using System.Net.WebSockets;
using System.Text;
using System.Text.Json;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.SignalR;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Http;
using NUnit.Framework;
using realtime.Host.State;

namespace realtime.Host.Tests;

public sealed class SubscriptionTests
{
    private const string InternalKey = "subscription-test-key";
    private readonly Guid serverId = Guid.NewGuid();
    private readonly Guid userId = Guid.NewGuid();

    [Test]
    public async Task EachTabSubscribesAndUnsubscribesIndependently()
    {
        var checks = 0;
        await using var host = new RealtimeWebApplicationFactory();
        await using var factory = WithMembership(host, (id, _) =>
        {
            Assert.That(id, Is.EqualTo(userId));
            Interlocked.Increment(ref checks);
            return Task.FromResult(Member(true));
        });
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(10));
        using var first = await Connect(factory, userId, timeout.Token);
        using var second = await Connect(factory, userId, timeout.Token);

        await Send(first, "SubscribeServer", timeout.Token);
        await ExpectCompletion(first, timeout.Token);
        var firstRecipient = Recipients(factory).Single();
        await Send(first, "SubscribeServer", timeout.Token);
        await ExpectCompletion(first, timeout.Token);
        await Send(second, "SubscribeServer", timeout.Token);
        await ExpectCompletion(second, timeout.Token);
        var both = Recipients(factory);
        Assert.That(both, Has.Length.EqualTo(2));

        await Send(first, "UnsubscribeServer", timeout.Token);
        await ExpectCompletion(first, timeout.Token);
        await Send(first, "UnsubscribeServer", timeout.Token);
        await ExpectCompletion(first, timeout.Token);
        var remaining = Recipients(factory);
        Assert.That(remaining, Has.Length.EqualTo(1));
        Assert.That(remaining, Is.EquivalentTo(both.Where(id => id != firstRecipient)));
        Assert.That(checks, Is.EqualTo(3));
    }

    [TestCase(HttpStatusCode.OK, false, "server.membership_required")]
    [TestCase(HttpStatusCode.Unauthorized, false, "service_unavailable")]
    [TestCase(HttpStatusCode.Forbidden, false, "service_unavailable")]
    [TestCase(HttpStatusCode.NotFound, false, "service_unavailable")]
    [TestCase(HttpStatusCode.ServiceUnavailable, false, "service_unavailable")]
    [TestCase(HttpStatusCode.OK, null, "service_unavailable")]
    public async Task OnlyConfirmedMembershipCreatesSubscription(HttpStatusCode status, bool? isMember, string error)
    {
        await using var host = new RealtimeWebApplicationFactory();
        await using var factory = WithMembership(host, (_, _) => Task.FromResult(new HttpResponseMessage(status)
        {
            Content = isMember is { } member ? JsonContent.Create(new { isMember = member }) : JsonContent.Create(new { })
        }));
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(10));
        using var socket = await Connect(factory, userId, timeout.Token);

        await Send(socket, "SubscribeServer", timeout.Token);
        await ExpectCompletion(socket, timeout.Token, error);
        Assert.That(Recipients(factory), Is.Empty);
    }

    [Test]
    public async Task InvalidMembershipCharsetReturnsServiceUnavailable()
    {
        await using var host = new RealtimeWebApplicationFactory();
        await using var factory = WithMembership(host, (_, _) =>
        {
            var response = new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent("""{"isMember":true,"isOwner":false}""", Encoding.UTF8, "application/json")
            };
            response.Content.Headers.ContentType!.CharSet = "unknown-encoding";
            return Task.FromResult(response);
        });
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(10));
        using var socket = await Connect(factory, userId, timeout.Token);

        await Send(socket, "SubscribeServer", timeout.Token);
        await ExpectCompletion(socket, timeout.Token, "service_unavailable");
        Assert.That(Recipients(factory), Is.Empty);
    }

    [Test]
    public async Task MembershipTimeoutAllowsAnExplicitRetryOnTheSameSocket()
    {
        var checks = 0;
        await using var host = new RealtimeWebApplicationFactory();
        await using var factory = WithMembership(host, async (_, cancellationToken) =>
        {
            if (Interlocked.Increment(ref checks) == 1)
                await Task.Delay(Timeout.InfiniteTimeSpan, cancellationToken);

            return Member(true);
        });
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(10));
        using var socket = await Connect(factory, userId, timeout.Token);

        await Send(socket, "SubscribeServer", timeout.Token);
        await ExpectCompletion(socket, timeout.Token, "service_unavailable");
        Assert.That(Recipients(factory), Is.Empty);
        await Send(socket, "SubscribeServer", timeout.Token);
        await ExpectCompletion(socket, timeout.Token);
        Assert.That(Recipients(factory), Has.Length.EqualTo(1));
    }

    [Test]
    public async Task InvalidServerIdReturnsValidationErrorWithoutCheckingMembership()
    {
        var calls = 0;
        await using var host = new RealtimeWebApplicationFactory();
        await using var factory = WithMembership(host, (_, _) =>
        {
            Interlocked.Increment(ref calls);
            return Task.FromResult(Member(true));
        });
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(10));
        using var socket = await Connect(factory, userId, timeout.Token);

        foreach (var method in new[] { "SubscribeServer", "UnsubscribeServer" })
        {
            foreach (var id in new[] { "malformed", Guid.Empty.ToString(), null })
            {
                await SendFrame(socket, JsonSerializer.Serialize(new { type = 1, invocationId = "1", target = method, arguments = new[] { id } }), timeout.Token);
                await ExpectCompletion(socket, timeout.Token, "validation_error");
            }
        }

        Assert.That(calls, Is.Zero);
    }

    [Test]
    public async Task PendingCheckSerializesTabsOfOneUserAndAllowsAnotherUser()
    {
        var otherUser = Guid.NewGuid();
        var entered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var checks = 0;
        await using var host = new RealtimeWebApplicationFactory();
        await using var factory = WithMembership(host, async (id, cancellationToken) =>
        {
            if (id == userId && Interlocked.Increment(ref checks) == 1)
            {
                entered.SetResult();
                await release.Task.WaitAsync(cancellationToken);
            }

            return Member(true);
        });
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(10));
        using var first = await Connect(factory, userId, timeout.Token);
        using var second = await Connect(factory, userId, timeout.Token);
        using var other = await Connect(factory, otherUser, timeout.Token);

        await Send(first, "SubscribeServer", timeout.Token);
        await entered.Task.WaitAsync(timeout.Token);
        await Send(second, "SubscribeServer", timeout.Token);
        await Send(other, "SubscribeServer", timeout.Token);
        await ExpectCompletion(other, timeout.Token);
        Assert.That(Recipients(factory), Has.Length.EqualTo(1));
        Assert.That(checks, Is.EqualTo(1));

        release.SetResult();
        await ExpectCompletion(first, timeout.Token);
        await ExpectCompletion(second, timeout.Token);
        Assert.That(Recipients(factory), Has.Length.EqualTo(3));
        Assert.That(checks, Is.EqualTo(2));
    }

    [Test]
    public async Task DisconnectCleanupWaitsForAnotherTabOfTheSameUser()
    {
        var entered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var cleanup = new DisconnectObserver();
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(10));
        await using var host = new RealtimeWebApplicationFactory();
        await using var factory = WithMembership(host, async (_, cancellationToken) =>
        {
            entered.SetResult();
            await release.Task.WaitAsync(cancellationToken);
            return Member(true);
        }, cleanup);
        using var first = await Connect(factory, userId, timeout.Token);
        using var second = await Connect(factory, userId, timeout.Token);

        await Send(first, "SubscribeServer", timeout.Token);
        await entered.Task.WaitAsync(timeout.Token);
        await second.CloseAsync(WebSocketCloseStatus.NormalClosure, null, timeout.Token);
        var cleanupCompleted = await cleanup.CompletedImmediately.Task.WaitAsync(timeout.Token);
        release.SetResult();

        Assert.That(cleanupCompleted, Is.False);
        await ExpectCompletion(first, timeout.Token);
        await cleanup.Finished.Task.WaitAsync(timeout.Token);
        Assert.That(factory.Services.GetRequiredService<ServerSubscriptions>().ConnectionCount, Is.EqualTo(1));
        Assert.That(Recipients(factory), Has.Length.EqualTo(1));
    }

    [Test]
    public async Task DisconnectDuringMembershipCheckDiscardsLateSuccess()
    {
        var entered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var aborted = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var cleanup = new DisconnectObserver();
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(10));
        await using var host = new RealtimeWebApplicationFactory();
        await using var factory = WithMembership(host, async (_, cancellationToken) =>
        {
            using var registration = cancellationToken.Register(() => aborted.TrySetResult());
            entered.SetResult();
            await aborted.Task.WaitAsync(timeout.Token);
            return Member(true);
        }, cleanup);
        using var socket = await Connect(factory, userId, timeout.Token);

        await Send(socket, "SubscribeServer", timeout.Token);
        await entered.Task.WaitAsync(timeout.Token);
        await socket.CloseAsync(WebSocketCloseStatus.NormalClosure, null, timeout.Token);
        await aborted.Task.WaitAsync(timeout.Token);
        await cleanup.Finished.Task.WaitAsync(timeout.Token);
        Assert.That(Recipients(factory), Is.Empty);
        Assert.That(factory.Services.GetRequiredService<ServerSubscriptions>().ConnectionCount, Is.Zero);
    }

    private string[] Recipients(WebApplicationFactory<Program> factory) =>
        factory.Services.GetRequiredService<ServerSubscriptions>().GetRecipients(serverId);

    private WebApplicationFactory<Program> WithMembership(RealtimeWebApplicationFactory factory,
        Func<Guid, CancellationToken, Task<HttpResponseMessage>> check, IHubFilter? filter = null) => factory.WithWebHostBuilder(builder => builder
            .ConfigureAppConfiguration((_, configuration) => configuration.AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["InternalApi:AppUrl"] = "http://app.test",
                ["InternalApi:Key"] = InternalKey
            }))
            .ConfigureServices(services =>
            {
                services.PostConfigure<HttpClientFactoryOptions>("AppUserDirectory", options =>
                    options.HttpMessageHandlerBuilderActions.Add(builder =>
                        builder.PrimaryHandler = new MembershipHandler(serverId, check)));
                if (filter is not null)
                    services.Configure<HubOptions>(options => options.AddFilter(filter));
            }));

    internal static async Task<WebSocket> Connect(WebApplicationFactory<Program> factory, Guid user,
        CancellationToken cancellationToken)
    {
        var ticket = factory.Services.GetRequiredService<ConnectionTickets>().Issue(user, DateTimeOffset.UtcNow.AddMinutes(2)).Ticket!;
        var socket = await factory.Server.CreateWebSocketClient()
            .ConnectAsync(new Uri($"ws://localhost/hub?access_token={ticket.Ticket}"), cancellationToken);
        await SendFrame(socket, """{"protocol":"json","version":1}""", cancellationToken);
        Assert.That(await ReceiveFrame(socket, cancellationToken), Is.EqualTo("{}"));
        return socket;
    }

    private Task Send(WebSocket socket, string method, CancellationToken cancellationToken) =>
        SendFrame(socket, JsonSerializer.Serialize(new { type = 1, invocationId = "1", target = method, arguments = new[] { serverId } }),
            cancellationToken);

    internal static Task SendFrame(WebSocket socket, string frame, CancellationToken cancellationToken) =>
        socket.SendAsync(new ArraySegment<byte>(Encoding.UTF8.GetBytes(frame + '\u001e')),
            WebSocketMessageType.Text, true, cancellationToken);

    internal static async Task<string> ReceiveFrame(WebSocket socket, CancellationToken cancellationToken)
    {
        var buffer = new byte[1024];
        using var frame = new MemoryStream();
        WebSocketReceiveResult result;
        do
        {
            result = await socket.ReceiveAsync(new ArraySegment<byte>(buffer), cancellationToken);
            Assert.That(result.MessageType, Is.EqualTo(WebSocketMessageType.Text));
            frame.Write(buffer, 0, result.Count);
        } while (!result.EndOfMessage);

        return Encoding.UTF8.GetString(frame.ToArray()).TrimEnd('\u001e');
    }

    private static async Task ExpectCompletion(WebSocket socket, CancellationToken cancellationToken, string? error = null)
    {
        using var document = JsonDocument.Parse(await ReceiveFrame(socket, cancellationToken));
        var completion = document.RootElement;
        Assert.That(completion.GetProperty("type").GetInt32(), Is.EqualTo(3));
        Assert.That(completion.GetProperty("invocationId").GetString(), Is.EqualTo("1"));
        var message = completion.TryGetProperty("error", out var property) ? property.GetString() : null;
        if (error is null)
            Assert.That(message, Is.Null);
        else
            Assert.That(message, Does.EndWith($"HubException: {error}"));
    }

    private static HttpResponseMessage Member(bool isMember) =>
        new(HttpStatusCode.OK) { Content = JsonContent.Create(new { isMember, isOwner = false }) };

    private sealed class DisconnectObserver : IHubFilter
    {
        public TaskCompletionSource<bool> CompletedImmediately { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public TaskCompletionSource Finished { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public async Task OnDisconnectedAsync(HubLifetimeContext context, Exception? exception,
            Func<HubLifetimeContext, Exception?, Task> next)
        {
            var cleanup = next(context, exception);
            CompletedImmediately.TrySetResult(cleanup.IsCompleted);
            await cleanup;
            Finished.TrySetResult();
        }
    }

    private sealed class MembershipHandler(Guid serverId, Func<Guid, CancellationToken, Task<HttpResponseMessage>> check)
        : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            var path = request.RequestUri!.AbsolutePath;
            Assert.That(request.Method, Is.EqualTo(HttpMethod.Get));
            Assert.That(request.Headers.GetValues("X-Internal-Api-Key"), Is.EqualTo(new[] { InternalKey }));
            if (path.StartsWith("/internal/v1/users/", StringComparison.Ordinal) && path.EndsWith("/servers", StringComparison.Ordinal))
                return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
                {
                    Content = JsonContent.Create(new { serverIds = Array.Empty<Guid>() })
                });

            Assert.That(path, Does.StartWith($"/internal/v1/servers/{serverId}/members/"));
            return check(Guid.Parse(path[(path.LastIndexOf('/') + 1)..]), cancellationToken);
        }
    }
}
