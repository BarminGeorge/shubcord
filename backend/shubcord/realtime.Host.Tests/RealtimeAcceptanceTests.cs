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

    [TestCase(false)]
    [TestCase(true)]
    public async Task PresenceRetriesTheFirstLoadAndRemovesTheUserOnlyAfterTheLastTab(bool malformed)
    {
        var attempts = 0;
        var disconnected = new ObserveDisconnect();
        var retry = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        await using var host = new RealtimeWebApplicationFactory();
        await using var configured = WithDirectory(host, async (path, token) =>
        {
            if (path != UserServers(author))
                return Lookup(path);
            if (Interlocked.Increment(ref attempts) == 1)
            {
                if (!malformed)
                    return new HttpResponseMessage(HttpStatusCode.ServiceUnavailable);

                var response = new HttpResponseMessage(HttpStatusCode.OK)
                {
                    Content = new StringContent(JsonSerializer.Serialize(new { serverIds = new[] { server } }),
                        System.Text.Encoding.UTF8, "application/json")
                };
                response.Content.Headers.ContentType!.CharSet = "invalid-charset";
                return response;
            }
            await retry.Task.WaitAsync(token);
            return Lookup(path);
        });

        await using var factory = configured.WithWebHostBuilder(builder => builder.ConfigureServices(services =>
            services.Configure<HubOptions>(options => options.AddFilter(disconnected))));
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(12));
        var token = timeout.Token;
        using var subscribedTab = await SubscriptionTests.Connect(factory, observer, token);
        await Subscribe(subscribedTab, token);
        using var firstTab = await SubscriptionTests.Connect(factory, author, token);
        var before = await Send(subscribedTab, "GetPresence", [server], token);
        Assert.That(OnlineUsers(await Read(subscribedTab, frame => HasInvocation(frame, before), token)), Is.EqualTo(new[] { observer }));

        var authorPresence = await Send(firstTab, "GetPresence", [server], token);
        Assert.That((await Read(firstTab, frame => HasInvocation(frame, authorPresence), token))
            .GetProperty("error").GetString(), Does.EndWith("subscription.required"));

        retry.SetResult();
        await Read(subscribedTab, frame => IsPresenceChange(frame, author, true), token);
        using var secondTab = await SubscriptionTests.Connect(factory, author, token);
        await firstTab.CloseAsync(WebSocketCloseStatus.NormalClosure, null, token);
        await disconnected.Finished.Task.WaitAsync(token);
        var whileConnected = await Send(subscribedTab, "GetPresence", [server], token);
        var completed = await Read(subscribedTab,
            frame => IsPresenceChange(frame, author, false) || HasInvocation(frame, whileConnected), token);
        Assert.That(HasInvocation(completed, whileConnected), Is.True, "Closing one of two tabs must not send an offline event.");
        Assert.That(OnlineUsers(completed), Is.EquivalentTo(new[] { observer, author }));
        Assert.That(attempts, Is.EqualTo(2));

        await secondTab.CloseAsync(WebSocketCloseStatus.NormalClosure, null, token);
        await Read(subscribedTab, frame => IsPresenceChange(frame, author, false), token);
    }

    [Test]
    public async Task AReconnectionDoesNotPublishOldMembershipsWhenTheNewLoadFails()
    {
        var loads = 0;
        var delayDisconnect = new DelayDisconnect();
        await using var host = new RealtimeWebApplicationFactory();
        await using var configured = WithDirectory(host, (path, _) =>
            Task.FromResult(path == UserServers(author) && Interlocked.Increment(ref loads) > 1
                ? new HttpResponseMessage(HttpStatusCode.ServiceUnavailable)
                : Lookup(path)));
        await using var factory = configured.WithWebHostBuilder(builder => builder.ConfigureServices(services =>
            services.Configure<HubOptions>(options => options.AddFilter(delayDisconnect))));
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(10));
        var token = timeout.Token;
        using var observerSocket = await SubscriptionTests.Connect(factory, observer, token);
        await Subscribe(observerSocket, token);
        using var first = await SubscriptionTests.Connect(factory, author, token);
        await Read(observerSocket, frame => IsPresenceChange(frame, author, true), token);

        try
        {
            await first.CloseAsync(WebSocketCloseStatus.NormalClosure, null, token);
            await delayDisconnect.Entered.Task.WaitAsync(token);
            using var second = await SubscriptionTests.Connect(factory, author, token);
            await Subscribe(second, token);

            var snapshot = await Send(observerSocket, "GetPresence", [server], token);
            Assert.That(OnlineUsers(await Read(observerSocket, frame => HasInvocation(frame, snapshot), token)),
                Is.EqualTo(new[] { observer }));
        }
        finally
        {
            delayDisconnect.Release.TrySetResult();
        }
    }

    [Test]
    public async Task MembershipRetryUpdatesPresenceForAUserWhoNeverSubscribed()
    {
        var clock = new AdjustableClock();
        var appStatus = 0;
        await using var host = new RealtimeWebApplicationFactory();
        await using var configured = WithDirectory(host, (path, _) => Task.FromResult(
            path == UserServers(author) ? Json(new { serverIds = Array.Empty<Guid>() }) :
            path == UserMembership(author) ? Volatile.Read(ref appStatus) switch
            {
                0 => new HttpResponseMessage(HttpStatusCode.ServiceUnavailable),
                1 => Json(new { isMember = true }),
                _ => Json(new { isMember = false })
            } : Lookup(path)));
        await using var factory = configured.WithWebHostBuilder(builder =>
            builder.ConfigureServices(services => services.AddSingleton<TimeProvider>(clock)));
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(8));
        var token = timeout.Token;
        using var observerSocket = await SubscriptionTests.Connect(factory, observer, token);
        await Subscribe(observerSocket, token);
        using var authorSocket = await SubscriptionTests.Connect(factory, author, token);

        var presence = await Send(authorSocket, "GetPresence", [server], token);
        var denied = await Read(authorSocket, frame => HasInvocation(frame, presence), token);
        Assert.That(denied.GetProperty("error").GetString(), Does.EndWith("subscription.required"));

        var checks = factory.Services.GetRequiredService<MembershipChecks>();
        await checks.RecheckAsync(author, server, token);
        Volatile.Write(ref appStatus, 1);
        clock.Offset = TimeSpan.FromMinutes(1);
        await checks.RetryAsync(token);
        await Read(observerSocket, frame => IsPresenceChange(frame, author, true), token);
        var joined = await Send(observerSocket, "GetPresence", [server], token);
        Assert.That(OnlineUsers(await Read(observerSocket, frame => HasInvocation(frame, joined), token)),
            Is.EquivalentTo(new[] { observer, author }));

        Volatile.Write(ref appStatus, 2);
        await checks.RecheckAsync(author, server, token);
        await Read(observerSocket, frame => IsPresenceChange(frame, author, false), token);
    }

    [TestCase("presence")]
    [TestCase("subscription")]
    public async Task AnOlderAppResponseCannotOverwriteARevocation(string scenario)
    {
        var pending = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var membershipChecks = 0;
        await using var host = new RealtimeWebApplicationFactory();
        await using var factory = WithDirectory(host, async (path, token) =>
        {
            if (path == UserServers(author) && scenario == "presence")
            {
                pending.TrySetResult();
                await release.Task.WaitAsync(token);
                return Lookup(path);
            }
            if (path == UserMembership(author))
            {
                if (scenario == "subscription" && Interlocked.Increment(ref membershipChecks) == 1)
                {
                    pending.TrySetResult();
                    await release.Task.WaitAsync(token);
                    return Lookup(path);
                }
                return Json(new { isMember = false });
            }
            return Lookup(path);
        });

        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(12));
        var token = timeout.Token;
        using var observerSocket = await SubscriptionTests.Connect(factory, observer, token);
        await Subscribe(observerSocket, token);
        using var authorSocket = await SubscriptionTests.Connect(factory, author, token);
        if (scenario == "subscription")
            await Send(authorSocket, "SubscribeServer", [server], token);
        await pending.Task.WaitAsync(token);

        var revocation = factory.Services.GetRequiredService<MembershipChecks>().RecheckAsync(author, server, token);
        release.SetResult();
        await revocation;
        await Read(authorSocket, frame => HasTarget(frame, "ServerAccessRevoked"), token);

        var authorPresence = await Send(authorSocket, "GetPresence", [server], token);
        var denied = await Read(authorSocket, frame => HasInvocation(frame, authorPresence), token);
        Assert.That(denied.GetProperty("error").GetString(), Does.EndWith("subscription.required"));
        var observerPresence = await Send(observerSocket, "GetPresence", [server], token);
        Assert.That(OnlineUsers(await Read(observerSocket, frame => HasInvocation(frame, observerPresence), token)),
            Is.EqualTo(new[] { observer }));
    }

    [TestCase(HttpStatusCode.Unauthorized)]
    [TestCase(HttpStatusCode.Forbidden)]
    [TestCase(null)]
    public async Task UnavailableMembershipPausesDeliveryAndStopsRetryingAfterDisconnect(HttpStatusCode? failureStatus)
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
        var snapshot = await Send(authorSocket, "GetPresence", [server], token);
        Assert.That((await Read(authorSocket, frame => HasInvocation(frame, snapshot), token)).GetProperty("error").GetString(),
            Does.EndWith("service_unavailable"));

        var unsubscribe = await Send(authorSocket, "UnsubscribeServer", [server], token);
        var completion = await Read(authorSocket, frame => HasInvocation(frame, unsubscribe), token);
        Assert.That(completion.TryGetProperty("error", out _), Is.False, completion.GetRawText());

        await authorSocket.CloseAsync(WebSocketCloseStatus.NormalClosure, null, token);
        await Read(observerSocket, frame => IsPresenceChange(frame, author, false), token);
        clock.Offset = TimeSpan.FromMinutes(1);
        await checks.RetryAsync(token);
        Assert.That(failures, Is.EqualTo(1));
        Assert.That(authorChecks, Is.EqualTo(2), "No retry is needed when the user has disconnected.");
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
            if (path == UserMembership(author))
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

    [Test]
    public async Task AFailedConnectLeavesNoGhostConnection()
    {
        await using var host = new RealtimeWebApplicationFactory();
        await using var factory = WithDirectory(host, (path, _) => path == UserServers(author)
            ? throw new NotSupportedException("Synthetic unexpected response.")
            : Task.FromResult(Lookup(path)));
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(12));
        var token = timeout.Token;
        using var observerSocket = await SubscriptionTests.Connect(factory, observer, token);
        await Subscribe(observerSocket, token);
        var subscriptions = factory.Services.GetRequiredService<ServerSubscriptions>();

        try
        {
            using var failed = await SubscriptionTests.Connect(factory, author, token);
            await SubscriptionTests.ReceiveFrame(failed, token);
        }
        catch (Exception exception) when (exception is WebSocketException or AssertionException)
        {
        }

        while (subscriptions.ConnectionCount != 1)
            await Task.Delay(20, token);
        Assert.That(subscriptions.HasConnections(author), Is.False);
        var presence = await Send(observerSocket, "GetPresence", [server], token);
        Assert.That(OnlineUsers(await Read(observerSocket, frame => HasInvocation(frame, presence), token)),
            Is.EqualTo(new[] { observer }));
    }

    private async Task Subscribe(WebSocket socket, CancellationToken token)
    {
        var id = await Send(socket, "SubscribeServer", [server], token);
        var completion = await Read(socket, frame => HasInvocation(frame, id), token);
        Assert.That(completion.TryGetProperty("result", out var result), Is.True, completion.GetRawText());
        Assert.That(result.GetProperty("serverId").GetGuid(), Is.EqualTo(server));
        Assert.That(result.GetProperty("onlineUserIds").ValueKind, Is.EqualTo(JsonValueKind.Array));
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

    private sealed class ObserveDisconnect : IHubFilter
    {
        public TaskCompletionSource Finished { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public async Task OnDisconnectedAsync(HubLifetimeContext context, Exception? exception,
            Func<HubLifetimeContext, Exception?, Task> next)
        {
            await next(context, exception);
            Finished.TrySetResult();
        }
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
