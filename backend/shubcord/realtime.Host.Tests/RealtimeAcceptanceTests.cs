using System.Net;
using System.Net.Http.Json;
using System.Net.WebSockets;
using System.Text.Json;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.SignalR;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Http;
using NUnit.Framework;
using realtime.Host.Application;
using realtime.Host.State;

namespace realtime.Host.Tests;

public sealed class RealtimeAcceptanceTests
{
    private readonly Guid author = Guid.NewGuid();
    private readonly Guid observer = Guid.NewGuid();
    private readonly Guid server = Guid.NewGuid();

    [TestCase(HttpStatusCode.Unauthorized)]
    [TestCase(HttpStatusCode.Forbidden)]
    [TestCase(null)]
    public async Task UnavailableMembershipPausesDeliveryAndStopsRetryingAfterUnsubscribe(HttpStatusCode? failureStatus)
    {
        var denied = false;
        var failures = 0;
        var authorChecks = 0;
        var clock = new AdjustableClock();
        await using var host = new RealtimeWebApplicationFactory();
        await using var configured = WithDirectory(host, async (path, token) =>
        {
            if (path != UserMembership(author))
                return Lookup(path);

            Interlocked.Increment(ref authorChecks);
            if (!denied)
                return Lookup(path);

            Interlocked.Increment(ref failures);
            if (failureStatus is null)
                await Task.Delay(Timeout.InfiniteTimeSpan, token);
            return new HttpResponseMessage(failureStatus!.Value);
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
        var completion = await Read(authorSocket, frame => HasInvocation(frame, unsubscribe), token);
        Assert.That(completion.TryGetProperty("error", out _), Is.False, completion.GetRawText());

        denied = false;
        clock.Offset = TimeSpan.FromMinutes(1);
        await checks.RetryAsync(token);
        Assert.That(failures, Is.EqualTo(1));
        Assert.That(authorChecks, Is.EqualTo(2), "No retry is needed when the last subscription is removed.");
        await Subscribe(authorSocket, token);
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
        Assert.CatchAsync<OperationCanceledException>(new Func<Task>(() => recheck));
        Assert.That(subscriptions.GetRecipients(server), Has.Length.EqualTo(1), "The pair is paused while unchecked.");

        hang = false;
        clock.Offset = TimeSpan.FromMinutes(1);
        await checks.RetryAsync(token);
        Assert.That(subscriptions.GetRecipients(server), Has.Length.EqualTo(3), "The retry resumes both tabs.");
    }

    [Test]
    public async Task ANewTabChecksMembershipAfterRetryFindsOnlyAbortedConnections()
    {
        var delayDisconnect = new DelayDisconnect();
        var clock = new AdjustableClock();
        var unavailable = false;
        await using var host = new RealtimeWebApplicationFactory();
        await using var configured = WithDirectory(host, (path, _) => Task.FromResult(
            unavailable && path == UserMembership(author)
                ? new HttpResponseMessage(HttpStatusCode.ServiceUnavailable)
                : Lookup(path)));
        await using var factory = configured.WithWebHostBuilder(builder => builder.ConfigureServices(services =>
        {
            services.AddSingleton<TimeProvider>(clock);
            services.Configure<HubOptions>(options => options.AddFilter(delayDisconnect));
        }));
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(12));
        var token = timeout.Token;
        using var oldTab = await SubscriptionTests.Connect(factory, author, token);
        await Subscribe(oldTab, token);

        var checks = factory.Services.GetRequiredService<MembershipChecks>();
        unavailable = true;
        await checks.RecheckAsync(author, server, token);
        try
        {
            await oldTab.CloseAsync(WebSocketCloseStatus.NormalClosure, null, token);
            await delayDisconnect.Entered.Task.WaitAsync(token);
            clock.Offset = TimeSpan.FromSeconds(2);
            await checks.RetryAsync(token);

            unavailable = false;
            using var newTab = await SubscriptionTests.Connect(factory, author, token);
            await Subscribe(newTab, token);
        }
        finally
        {
            delayDisconnect.Release.TrySetResult();
        }
    }

    [Test]
    public async Task AnOlderSubscribeCheckCannotRestoreRevokedAccess()
    {
        var lookupStarted = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var releaseLookup = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var recheckStarted = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var releaseRecheck = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var calls = 0;
        await using var host = new RealtimeWebApplicationFactory();
        await using var factory = WithDirectory(host, async (path, token) =>
        {
            if (path != UserMembership(author))
                return Lookup(path);

            switch (Interlocked.Increment(ref calls))
            {
                case 1:
                    lookupStarted.SetResult();
                    await releaseLookup.Task.WaitAsync(token);
                    return Json(new { isMember = true });
                case 2:
                    recheckStarted.SetResult();
                    await releaseRecheck.Task.WaitAsync(token);
                    break;
            }

            return Json(new { isMember = false });
        });
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(12));
        var token = timeout.Token;
        using var firstTab = await SubscriptionTests.Connect(factory, author, token);
        using var otherTab = await SubscriptionTests.Connect(factory, author, token);
        var subscribe = await Send(firstTab, "SubscribeServer", [server], token);
        await lookupStarted.Task.WaitAsync(token);

        var checks = factory.Services.GetRequiredService<MembershipChecks>();
        var recheck = checks.RecheckAsync(author, server, token);
        Assert.That(recheck.IsCompleted, Is.False);
        releaseLookup.SetResult();
        await recheckStarted.Task.WaitAsync(token);
        var subscriptions = factory.Services.GetRequiredService<ServerSubscriptions>();
        Assert.That(subscriptions.GetRecipients(server), Is.Empty, "The stale success is already paused.");
        Assert.That((await Read(firstTab, frame => HasInvocation(frame, subscribe), token))
            .TryGetProperty("error", out _), Is.False);

        releaseRecheck.SetResult();
        await recheck;
        foreach (var tab in new[] { firstTab, otherTab })
        {
            var revoked = await Read(tab, frame => HasTarget(frame, "ServerAccessRevoked"), token);
            var payload = revoked.GetProperty("arguments")[0];
            Assert.That(payload.GetProperty("serverId").GetGuid(), Is.EqualTo(server));
            Assert.That(payload.GetProperty("code").GetString(), Is.EqualTo("server.membership_required"));
        }
        Assert.That(subscriptions.GetRecipients(server), Is.Empty);
        var next = await Send(firstTab, "SubscribeServer", [server], token);
        Assert.That((await Read(firstTab, frame => HasInvocation(frame, next), token)).GetProperty("error").GetString(),
            Does.EndWith("server.membership_required"));
    }

    [Test]
    public async Task ADelayedLeaveAfterRejoiningResumesTheTab()
    {
        await using var host = new RealtimeWebApplicationFactory();
        await using var factory = WithDirectory(host, (path, _) => Task.FromResult(Lookup(path)));
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(12));
        var token = timeout.Token;
        using var tab = await SubscriptionTests.Connect(factory, author, token);
        await Subscribe(tab, token);

        // A delayed leave triggers a fresh read; app already reports the rejoined membership.
        await factory.Services.GetRequiredService<MembershipChecks>().RecheckAsync(author, server, token);

        await ExpectResync(tab, token);
        Assert.That(factory.Services.GetRequiredService<ServerSubscriptions>().GetRecipients(server), Has.Length.EqualTo(1));
    }

    [Test]
    public async Task TheRetryWorkerResumesOnlySubscriptionsStillWantedByLiveTabs()
    {
        var unavailable = false;
        var attempts = 0;
        var clock = new AdjustableClock();
        await using var host = new RealtimeWebApplicationFactory();
        await using var configured = WithDirectory(host, (path, _) =>
        {
            Interlocked.Increment(ref attempts);
            return Task.FromResult(unavailable ? new HttpResponseMessage(HttpStatusCode.ServiceUnavailable) : Lookup(path));
        });
        await using var factory = configured.WithWebHostBuilder(builder =>
            builder.ConfigureServices(services => services.AddSingleton<TimeProvider>(clock)));
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(12));
        var token = timeout.Token;
        using var staying = await SubscriptionTests.Connect(factory, author, token);
        using var leaving = await SubscriptionTests.Connect(factory, author, token);
        using var closing = await SubscriptionTests.Connect(factory, author, token);
        await Subscribe(staying, token);
        await Subscribe(leaving, token);
        await Subscribe(closing, token);

        var checks = factory.Services.GetRequiredService<MembershipChecks>();
        unavailable = true;
        await checks.RecheckAsync(author, server, token);
        await checks.RecheckAsync(author, server, token);
        var subscriptions = factory.Services.GetRequiredService<ServerSubscriptions>();
        Assert.That(subscriptions.GetRecipients(server), Is.Empty);

        var unsubscribe = await Send(leaving, "UnsubscribeServer", [server], token);
        Assert.That((await Read(leaving, frame => HasInvocation(frame, unsubscribe), token))
            .TryGetProperty("error", out _), Is.False);
        await closing.CloseAsync(WebSocketCloseStatus.NormalClosure, null, token);

        unavailable = false;
        clock.Offset = TimeSpan.FromMilliseconds(800);
        await checks.RetryAsync(token);
        Assert.That(attempts, Is.EqualTo(5), "The first retry must wait for its due time.");
        clock.Offset = TimeSpan.FromSeconds(2);

        await ExpectResync(staying, token);
        Assert.That(attempts, Is.EqualTo(6), "Only one retry remained for the pair.");
        Assert.That(subscriptions.GetRecipients(server), Has.Length.EqualTo(1));

        var marker = await Send(leaving, "UnsubscribeServer", [server], token);
        await Read(leaving, frame =>
        {
            Assert.That(HasTarget(frame, "ServerResyncRequired"), Is.False);
            return HasInvocation(frame, marker);
        }, token);
    }

    private async Task ExpectResync(WebSocket tab, CancellationToken token)
    {
        var resync = await Read(tab, frame => HasTarget(frame, "ServerResyncRequired") || HasTarget(frame, "ServerAccessRevoked"), token);
        Assert.That(HasTarget(resync, "ServerResyncRequired"), Is.True, resync.GetRawText());
        Assert.That(resync.GetProperty("arguments")[0].GetProperty("serverId").GetGuid(), Is.EqualTo(server));
    }

    private async Task Subscribe(WebSocket socket, CancellationToken token)
    {
        var id = await Send(socket, "SubscribeServer", [server], token);
        var completion = await Read(socket, frame => HasInvocation(frame, id), token);
        Assert.That(completion.TryGetProperty("error", out _), Is.False, completion.GetRawText());
    }

    private HttpResponseMessage Lookup(string path)
    {
        if (path.StartsWith($"/internal/v1/servers/{server}/members/", StringComparison.Ordinal))
            return Json(new { isMember = true });
        return new HttpResponseMessage(HttpStatusCode.NotFound);
    }

    private string UserMembership(Guid userId) => $"/internal/v1/servers/{server}/members/{userId}";

    private static HttpResponseMessage Json<T>(T payload) => new(HttpStatusCode.OK) { Content = JsonContent.Create(payload) };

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
        Func<string, CancellationToken, Task<HttpResponseMessage>> lookup) =>
        host.WithWebHostBuilder(builder => builder
            .ConfigureAppConfiguration((_, configuration) => configuration.AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["InternalApi:AppUrl"] = "http://app.test",
                ["InternalApi:Key"] = "realtime-acceptance-test"
            }))
            .ConfigureServices(services => services
                .PostConfigure<HttpClientFactoryOptions>("AppUserDirectory", options =>
                    options.HttpMessageHandlerBuilderActions.Add(handler => handler.PrimaryHandler = new Directory(lookup)))));

    private sealed class Directory(Func<string, CancellationToken, Task<HttpResponseMessage>> lookup) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) =>
            lookup(request.RequestUri!.AbsolutePath, cancellationToken);
    }

    private sealed class DelayDisconnect : IHubFilter
    {
        public TaskCompletionSource Entered { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public TaskCompletionSource Release { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public async Task OnDisconnectedAsync(HubLifetimeContext context, Exception? exception,
            Func<HubLifetimeContext, Exception?, Task> next)
        {
            Entered.TrySetResult();
            await Release.Task;
            await next(context, exception);
        }
    }

    private sealed class AdjustableClock : TimeProvider
    {
        private readonly DateTimeOffset now = DateTimeOffset.UtcNow;
        public TimeSpan Offset { get; set; }
        public override DateTimeOffset GetUtcNow() => now + Offset;
    }
}
