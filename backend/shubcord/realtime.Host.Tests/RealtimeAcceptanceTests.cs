using System.Net;
using System.Net.Http.Json;
using System.Net.WebSockets;
using System.Text.Json;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Http;
using NUnit.Framework;
using realtime.Host.Application;
using realtime.Host.Health;
using realtime.Host.State;

namespace realtime.Host.Tests;

public sealed class RealtimeAcceptanceTests
{
    private readonly Guid author = Guid.NewGuid();
    private readonly Guid observer = Guid.NewGuid();
    private readonly Guid server = Guid.NewGuid();
    private readonly Guid channel = Guid.NewGuid();

    [TestCase(false)]
    [TestCase(true)]
    public async Task UnavailableMembershipPausesDeliveryAndStopsRetryingAfterDisconnect(bool timeOut)
    {
        var denied = false;
        var failures = 0;
        var clock = new AdjustableClock();
        await using var host = new RealtimeWebApplicationFactory();
        await using var configured = WithDirectory(host, async (path, token) =>
        {
            if (path != UserMembership(author) || !denied)
                return Lookup(path);
            Interlocked.Increment(ref failures);
            if (timeOut)
                await Task.Delay(Timeout.InfiniteTimeSpan, token);
            return new HttpResponseMessage(HttpStatusCode.Unauthorized);
        });
        await using var factory = configured.WithWebHostBuilder(builder =>
            builder.ConfigureServices(services => services.AddSingleton<TimeProvider>(clock)));
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(12));
        var token = timeout.Token;
        using var observerSocket = await SubscriptionTests.Connect(factory, observer, token);
        using var authorSocket = await SubscriptionTests.Connect(factory, author, token);
        await Subscribe(observerSocket, token);
        await Subscribe(authorSocket, token);

        denied = true;
        var checks = factory.Services.GetRequiredService<MembershipChecks>();
        await checks.RecheckAsync(author, server, token);
        Assert.That(factory.Services.GetRequiredService<ServerSubscriptions>().GetRecipients(server), Has.Length.EqualTo(1));
        var snapshot = await Send(authorSocket, "SubscribeServer", [server], token);
        Assert.That((await Read(authorSocket, frame => HasInvocation(frame, snapshot), token)).GetProperty("error").GetString(),
            Does.EndWith("service_unavailable"));

        var unsubscribe = await Send(authorSocket, "UnsubscribeServer", [server], token);
        await Read(authorSocket, frame => HasInvocation(frame, unsubscribe), token);
        await authorSocket.CloseAsync(WebSocketCloseStatus.NormalClosure, null, token);
        var subscriptions = factory.Services.GetRequiredService<ServerSubscriptions>();
        while (subscriptions.HasConnections(author))
            await Task.Delay(20, token);

        clock.Offset = TimeSpan.FromMinutes(1);
        await checks.RetryAsync(token);
        Assert.That(failures, Is.EqualTo(1));
    }

    [Test]
    public async Task ACancelledRecheckDoesNotLeaveOtherTabsPaused()
    {
        var hang = false;
        var entered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var clock = new AdjustableClock();
        await using var host = new RealtimeWebApplicationFactory();
        await using var configured = WithDirectory(host, async (path, token) =>
        {
            if (path != UserMembership(author) || !hang)
                return Lookup(path);
            entered.TrySetResult();
            await Task.Delay(Timeout.InfiniteTimeSpan, token);
            return Lookup(path);
        });
        await using var factory = configured.WithWebHostBuilder(builder =>
            builder.ConfigureServices(services => services.AddSingleton<TimeProvider>(clock)));
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(12));
        var token = timeout.Token;
        using var observerSocket = await SubscriptionTests.Connect(factory, observer, token);
        using var firstTab = await SubscriptionTests.Connect(factory, author, token);
        using var secondTab = await SubscriptionTests.Connect(factory, author, token);
        await Subscribe(observerSocket, token);
        await Subscribe(firstTab, token);
        await Subscribe(secondTab, token);
        var subscriptions = factory.Services.GetRequiredService<ServerSubscriptions>();
        Assert.That(subscriptions.GetRecipients(server), Has.Length.EqualTo(3));

        var checks = factory.Services.GetRequiredService<MembershipChecks>();
        hang = true;
        using var caller = CancellationTokenSource.CreateLinkedTokenSource(token);
        var recheck = checks.RecheckAsync(author, server, caller.Token);
        await entered.Task.WaitAsync(token);
        caller.Cancel();
        Assert.CatchAsync<OperationCanceledException>(new AsyncTestDelegate(() => recheck));
        Assert.That(subscriptions.GetRecipients(server), Has.Length.EqualTo(1), "The pair is paused while unchecked.");

        hang = false;
        clock.Offset = TimeSpan.FromMinutes(1);
        await checks.RetryAsync(token);
        Assert.That(subscriptions.GetRecipients(server), Has.Length.EqualTo(3), "The retry resumes both tabs.");
    }

    private async Task Subscribe(WebSocket socket, CancellationToken token)
    {
        var id = await Send(socket, "SubscribeServer", [server], token);
        var completion = await Read(socket, frame => HasInvocation(frame, id), token);
        Assert.That(completion.TryGetProperty("error", out _), Is.False);
    }

    private HttpResponseMessage Lookup(string path)
    {
        if (path == UserServers(author) || path == UserServers(observer))
            return Json(new { serverIds = new[] { server } });
        if (path.StartsWith($"/internal/v1/servers/{server}/members/", StringComparison.Ordinal))
            return Json(new { isMember = true });
        return new HttpResponseMessage(HttpStatusCode.NotFound);
    }

    private static string UserServers(Guid userId) => $"/internal/v1/users/{userId}/servers";

    private string UserMembership(Guid userId) => $"/internal/v1/servers/{server}/members/{userId}";

    private static HttpResponseMessage Json<T>(T payload) => new(HttpStatusCode.OK) { Content = JsonContent.Create(payload) };

    private static IEnumerable<Guid> OnlineUsers(JsonElement completion) =>
        completion.GetProperty("result").GetProperty("onlineUserIds").EnumerateArray().Select(item => item.GetGuid());

    private static bool IsPresenceChange(JsonElement frame, Guid userId, bool online) =>
        HasTarget(frame, "PresenceChanged") && frame.GetProperty("arguments")[0].GetProperty("userId").GetGuid() == userId &&
        frame.GetProperty("arguments")[0].GetProperty("isOnline").GetBoolean() == online;

    private static bool HasTarget(JsonElement frame, string target) =>
        frame.TryGetProperty("target", out var value) && value.GetString() == target;

    private static bool HasInvocation(JsonElement frame, string invocationId) =>
        frame.TryGetProperty("invocationId", out var value) && value.GetString() == invocationId;

    private static async Task<string> Send(WebSocket socket, string target, Guid[] arguments, CancellationToken token)
    {
        var invocationId = Guid.NewGuid().ToString("N");
        await SubscriptionTests.SendFrame(socket, JsonSerializer.Serialize(new { type = 1, invocationId, target, arguments }), token);
        return invocationId;
    }

    private static async Task<JsonElement> Read(WebSocket socket, Func<JsonElement, bool> predicate, CancellationToken token)
    {
        while (true)
        {
            var text = await SubscriptionTests.ReceiveFrame(socket, token);
            foreach (var frame in text.Split('\u001e', StringSplitOptions.RemoveEmptyEntries))
            {
                using var document = JsonDocument.Parse(frame);
                if (predicate(document.RootElement))
                    return document.RootElement.Clone();
            }
        }
    }

    private static WebApplicationFactory<Program> WithDirectory(RealtimeWebApplicationFactory host,
        Func<string, CancellationToken, Task<HttpResponseMessage>> lookup, RealtimeHealth? health = null) =>
        host.WithWebHostBuilder(builder => builder
            .ConfigureAppConfiguration((_, configuration) => configuration.AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["InternalApi:AppUrl"] = "http://app.test",
                ["InternalApi:Key"] = "realtime-acceptance-test"
            }))
            .ConfigureServices(services => services
                .AddSingleton(health ?? new RealtimeHealth(requireDependencies: false))
                .PostConfigure<HttpClientFactoryOptions>("AppUserDirectory", options =>
                    options.HttpMessageHandlerBuilderActions.Add(handler => handler.PrimaryHandler = new Directory(lookup)))));

    private sealed class Directory(Func<string, CancellationToken, Task<HttpResponseMessage>> lookup) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) =>
            lookup(request.RequestUri!.AbsolutePath, cancellationToken);
    }

    private sealed class AdjustableClock : TimeProvider
    {
        private readonly DateTimeOffset now = DateTimeOffset.UtcNow;
        public TimeSpan Offset { get; set; }
        public override DateTimeOffset GetUtcNow() => now + Offset;
    }
}
