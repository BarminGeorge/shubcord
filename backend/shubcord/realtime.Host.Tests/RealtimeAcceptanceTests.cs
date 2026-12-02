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
using realtime.Host.Health;
using realtime.Host.Integrations;
using realtime.Host.State;

namespace realtime.Host.Tests;

public sealed class RealtimeAcceptanceTests
{
    private readonly Guid author = Guid.NewGuid();
    private readonly Guid observer = Guid.NewGuid();
    private readonly Guid server = Guid.NewGuid();
    private readonly Guid channel = Guid.NewGuid();

    [TestCase("unsubscribe", null)]
    [TestCase("resubscribe", null)]
    [TestCase("revoke", null)]
    [TestCase("recheck", null)]
    [TestCase("pause", "service_unavailable")]
    public async Task TypingRequiresTheSameActiveSubscriptionAfterTheChannelCheck(string transition, string? error)
    {
        var entered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        bool? authorIsMember = true;
        await using var host = new RealtimeWebApplicationFactory();
        await using var factory = WithDirectory(host, async (path, token) =>
        {
            if (path == UserMembership(author))
                return authorIsMember is { } member
                    ? Json(new { isMember = member })
                    : new HttpResponseMessage(HttpStatusCode.ServiceUnavailable);
            if (path != TypedChannel(channel))
                return Lookup(path);
            entered.TrySetResult();
            await release.Task.WaitAsync(token);
            return Json(new { serverId = server, channelId = channel });
        });
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(10));
        var token = timeout.Token;
        using var authorSocket = await SubscriptionTests.Connect(factory, author, token);
        using var observerSocket = await SubscriptionTests.Connect(factory, observer, token);
        await Subscribe(authorSocket, token);
        await Subscribe(observerSocket, token);

        var typing = await Send(authorSocket, "StartTyping", [server, channel], token);
        await entered.Task.WaitAsync(token);
        if (transition is "unsubscribe" or "resubscribe")
        {
            var unsub = await Send(authorSocket, "UnsubscribeServer", [server], token);
            var firstResult = await Read(authorSocket, frame => HasInvocation(frame, typing) || HasInvocation(frame, unsub), token);
            Assert.That(HasInvocation(firstResult, unsub), Is.True, "The tab must unsubscribe while app's response is pending.");
            if (transition == "resubscribe")
                await Subscribe(authorSocket, token);
        }
        else
        {
            authorIsMember = transition switch { "pause" => null, "recheck" => true, _ => false };
            await factory.Services.GetRequiredService<MembershipChecks>().RecheckAsync(author, server, token);
        }

        release.SetResult();
        await ExpectTypingCompletion(authorSocket, typing, error, token);
        await ExpectNoTyping(observerSocket, token);
    }

    [Test]
    public async Task StaleTypingDenialDoesNotPauseARefreshedSubscription()
    {
        var entered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var checks = 0;
        await using var host = new RealtimeWebApplicationFactory();
        await using var factory = WithDirectory(host, async (path, token) =>
        {
            if (path != UserMembership(author) || Interlocked.Increment(ref checks) != 2)
                return Lookup(path);

            entered.SetResult();
            await release.Task.WaitAsync(token);
            return Json(new { isMember = false });
        });
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(8));
        var token = timeout.Token;
        using var authorSocket = await SubscriptionTests.Connect(factory, author, token);
        await Subscribe(authorSocket, token);

        var typing = await Send(authorSocket, "StartTyping", [server, channel], token);
        await entered.Task.WaitAsync(token);
        await factory.Services.GetRequiredService<MembershipChecks>().RecheckAsync(author, server, token);
        await Read(authorSocket, frame => HasTarget(frame, "ServerResyncRequired"), token);

        release.SetResult();
        await ExpectTypingCompletion(authorSocket, typing, null, token);
        Assert.That(checks, Is.EqualTo(3), "The stale denial must not start another recheck.");
    }

    [Test]
    public async Task DisconnectCancelsTheChannelCheckWithoutPublishingTyping()
    {
        var entered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var cancelled = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        await using var host = new RealtimeWebApplicationFactory();
        await using var factory = WithDirectory(host, async (path, token) =>
        {
            if (path != TypedChannel(channel))
                return Lookup(path);
            entered.SetResult();
            try
            {
                await Task.Delay(Timeout.InfiniteTimeSpan, token);
            }
            finally
            {
                cancelled.TrySetResult();
            }
            return Json(new { serverId = server, channelId = channel });
        });
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(8));
        var token = timeout.Token;
        using var authorSocket = await SubscriptionTests.Connect(factory, author, token);
        using var observerSocket = await SubscriptionTests.Connect(factory, observer, token);
        await Subscribe(authorSocket, token);
        await Subscribe(observerSocket, token);

        await Send(authorSocket, "StartTyping", [server, channel], token);
        await entered.Task.WaitAsync(token);
        await authorSocket.CloseAsync(WebSocketCloseStatus.NormalClosure, null, token);
        await cancelled.Task.WaitAsync(token);
        await ExpectNoTyping(observerSocket, token);
    }

    [TestCase("missing", "resource.not_found")]
    [TestCase("unavailable", "service_unavailable")]
    [TestCase("unauthorized", "service_unavailable")]
    [TestCase("malformed", "service_unavailable")]
    [TestCase("mismatched", "service_unavailable")]
    [TestCase("invalid_charset", "service_unavailable")]
    public async Task TypingRejectsAnUnconfirmedChannel(string problem, string expected)
    {
        await using var host = new RealtimeWebApplicationFactory();
        await using var factory = WithDirectory(host, (path, _) => Task.FromResult(path != TypedChannel(channel)
            ? Lookup(path)
            : problem switch
            {
                "missing" => new(HttpStatusCode.NotFound),
                "unavailable" => new(HttpStatusCode.ServiceUnavailable),
                "unauthorized" => new(HttpStatusCode.Unauthorized),
                "malformed" => Json(new { }),
                "mismatched" => Json(new { serverId = Guid.NewGuid(), channelId = channel }),
                _ => InvalidCharsetResponse()
            }));
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(8));
        var token = timeout.Token;
        using var authorSocket = await SubscriptionTests.Connect(factory, author, token);
        using var observerSocket = await SubscriptionTests.Connect(factory, observer, token);
        await Subscribe(authorSocket, token);
        await Subscribe(observerSocket, token);

        var typing = await Send(authorSocket, "StartTyping", [server, channel], token);
        await ExpectTypingCompletion(authorSocket, typing, expected, token);
        await ExpectNoTyping(observerSocket, token);
    }

    [Test]
    public async Task TypingLimitIsSharedByTabsAndSurvivesReconnecting()
    {
        var clock = new AdjustableClock();
        var channelEntered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var releaseChannel = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var channelChecks = 0;
        var membershipChecks = 0;
        await using var host = new RealtimeWebApplicationFactory();
        await using var configured = WithDirectory(host, async (path, token) =>
        {
            if (path == UserMembership(author))
                Interlocked.Increment(ref membershipChecks);
            if (path != TypedChannel(channel))
                return Lookup(path);
            if (Interlocked.Increment(ref channelChecks) == 1)
            {
                channelEntered.SetResult();
                await releaseChannel.Task.WaitAsync(token);
            }
            return Json(new { serverId = server, channelId = channel });
        });
        await using var factory = configured.WithWebHostBuilder(builder =>
            builder.ConfigureServices(services => services.AddSingleton<TimeProvider>(clock)));
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(10));
        var token = timeout.Token;
        using var recipient = await SubscriptionTests.Connect(factory, observer, token);
        using var first = await SubscriptionTests.Connect(factory, author, token);
        using var second = await SubscriptionTests.Connect(factory, author, token);
        await Subscribe(recipient, token);
        await Subscribe(first, token);
        await Subscribe(second, token);

        var firstSignal = await Send(first, "StartTyping", [server, channel], token);
        await channelEntered.Task.WaitAsync(token);
        var firstMembershipChecks = membershipChecks;
        var secondSignal = await Send(second, "StartTyping", [server, channel], token);
        await ExpectTypingCompletion(second, secondSignal, null, token);
        releaseChannel.SetResult();
        await ExpectTypingCompletion(first, firstSignal, null, token);
        Assert.That(channelChecks, Is.EqualTo(1));
        Assert.That(membershipChecks, Is.EqualTo(firstMembershipChecks));
        var signal = (await Read(recipient, frame => HasTarget(frame, "TypingStarted"), token)).GetProperty("arguments")[0];
        Assert.That(signal.GetProperty("serverId").GetGuid(), Is.EqualTo(server));
        Assert.That(signal.GetProperty("channelId").GetGuid(), Is.EqualTo(channel));
        Assert.That(signal.GetProperty("userId").GetGuid(), Is.EqualTo(author));
        Assert.That(signal.GetProperty("expiresAt").GetDateTimeOffset(), Is.EqualTo(clock.GetUtcNow().AddSeconds(5)));
        await ExpectNoTyping(recipient, token);
        await ExpectNoTyping(first, token);
        await ExpectNoTyping(second, token);

        await first.CloseAsync(WebSocketCloseStatus.NormalClosure, null, token);
        await second.CloseAsync(WebSocketCloseStatus.NormalClosure, null, token);
        await Read(recipient, frame => IsPresenceChange(frame, author, false), token);
        using var reconnected = await SubscriptionTests.Connect(factory, author, token);
        await Subscribe(reconnected, token);

        clock.Offset = TimeSpan.FromMilliseconds(2999);
        var reconnectMembershipChecks = membershipChecks;
        var suppressed = await Send(reconnected, "StartTyping", [server, channel], token);
        await ExpectTypingCompletion(reconnected, suppressed, null, token);
        Assert.That(channelChecks, Is.EqualTo(1));
        Assert.That(membershipChecks, Is.EqualTo(reconnectMembershipChecks));
        await ExpectNoTyping(recipient, token);

        clock.Offset = TimeSpan.FromSeconds(3);
        var accepted = await Send(reconnected, "StartTyping", [server, channel], token);
        await ExpectTypingCompletion(reconnected, accepted, null, token);
        await Read(recipient, frame => HasTarget(frame, "TypingStarted"), token);
        Assert.That(channelChecks, Is.EqualTo(2));
    }

    [TestCase(true, null)]
    [TestCase(false, "server.membership_required")]
    [TestCase(null, "service_unavailable")]
    public async Task TypingDenialUsesTheMembershipRecheckResult(bool? isMember, string? expected)
    {
        var checks = 0;
        await using var host = new RealtimeWebApplicationFactory();
        await using var factory = WithDirectory(host, (path, _) => Task.FromResult(
            path != UserMembership(author) ? Lookup(path) : Interlocked.Increment(ref checks) switch
            {
                1 => Json(new { isMember = true }),
                2 => Json(new { isMember = false }),
                _ => isMember is { } member ? Json(new { isMember = member }) : new(HttpStatusCode.ServiceUnavailable)
            }));
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(8));
        var token = timeout.Token;
        using var socket = await SubscriptionTests.Connect(factory, author, token);
        await Subscribe(socket, token);

        var invocation = await Send(socket, "StartTyping", [server, channel], token);
        await ExpectTypingCompletion(socket, invocation, expected, token);
    }

    [Test]
    public async Task TypingLimitIsPerChannelAndClearsOnMembershipPause()
    {
        var clock = new AdjustableClock();
        var otherChannel = Guid.NewGuid();
        await using var host = new RealtimeWebApplicationFactory();
        await using var configured = WithDirectory(host, (path, _) =>
        {
            if (path == TypedChannel(channel))
                return Task.FromResult(Json(new { serverId = server, channelId = channel }));
            if (path == TypedChannel(otherChannel))
                return Task.FromResult(Json(new { serverId = server, channelId = otherChannel }));
            return Task.FromResult(Lookup(path));
        });
        await using var factory = configured.WithWebHostBuilder(builder =>
            builder.ConfigureServices(services => services.AddSingleton<TimeProvider>(clock)));
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(8));
        var token = timeout.Token;
        using var sender = await SubscriptionTests.Connect(factory, author, token);
        using var recipient = await SubscriptionTests.Connect(factory, observer, token);
        await Subscribe(sender, token);
        await Subscribe(recipient, token);

        await ExpectSignal(channel);
        await ExpectSignal(otherChannel);
        await factory.Services.GetRequiredService<MembershipChecks>().RecheckAsync(author, server, token);
        await Read(sender, frame => HasTarget(frame, "ServerResyncRequired"), token);
        await ExpectSignal(channel);

        async Task ExpectSignal(Guid channelId)
        {
            var invocation = await Send(sender, "StartTyping", [server, channelId], token);
            await ExpectTypingCompletion(sender, invocation, null, token);
            var signal = await Read(recipient, frame => HasTarget(frame, "TypingStarted"), token);
            Assert.That(signal.GetProperty("arguments")[0].GetProperty("channelId").GetGuid(), Is.EqualTo(channelId));
        }
    }

    [TestCase(false, "subscription.required")]
    [TestCase(true, "server.membership_required")]
    public async Task TypingRequiresSubscriptionAndFreshMembership(bool subscribe, string expected)
    {
        var isMember = true;
        var channelChecks = 0;
        await using var host = new RealtimeWebApplicationFactory();
        await using var factory = WithDirectory(host, (path, _) =>
        {
            if (path == UserMembership(author))
                return Task.FromResult(Json(new { isMember }));
            if (path == TypedChannel(channel))
                Interlocked.Increment(ref channelChecks);
            return Task.FromResult(Lookup(path));
        });
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(8));
        var token = timeout.Token;
        using var socket = await SubscriptionTests.Connect(factory, author, token);
        if (subscribe)
            await Subscribe(socket, token);

        isMember = false;
        var invocation = await Send(socket, "StartTyping", [server, channel], token);
        await ExpectTypingCompletion(socket, invocation, expected, token);
        Assert.That(channelChecks, Is.Zero);
    }

    private string TypedChannel(Guid channelId) => $"/internal/v1/servers/{server}/channels/{channelId}";

    private static HttpResponseMessage InvalidCharsetResponse()
    {
        var response = new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = new StringContent("{}", System.Text.Encoding.UTF8, "application/json")
        };
        response.Content.Headers.ContentType!.CharSet = "invalid-charset";
        return response;
    }

    private async Task ExpectNoTyping(WebSocket socket, CancellationToken token)
    {
        var marker = await Send(socket, "GetPresence", [server], token);
        await Read(socket, frame =>
        {
            Assert.That(HasTarget(frame, "TypingStarted"), Is.False);
            return HasInvocation(frame, marker);
        }, token);
    }

    private static Task ExpectTypingCompletion(WebSocket socket, string invocation, string? expected, CancellationToken token) =>
        Read(socket, frame =>
        {
            Assert.That(HasTarget(frame, "TypingStarted"), Is.False, "The tabs of the author must not receive typing.");
            if (!HasInvocation(frame, invocation))
                return false;
            if (expected is null)
                Assert.That(frame.TryGetProperty("error", out _), Is.False, frame.GetRawText());
            else
                Assert.That(frame.GetProperty("error").GetString(), Does.EndWith($"HubException: {expected}"));
            return true;
        }, token);

    [Test]
    public async Task PresenceRetriesTheFirstLoadAndRemovesTheUserOnlyAfterTheLastTab()
    {
        var attempts = 0;
        var retry = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        await using var host = new RealtimeWebApplicationFactory();
        await using var factory = WithDirectory(host, async (path, token) =>
        {
            if (path != UserServers(author))
                return Lookup(path);
            if (Interlocked.Increment(ref attempts) == 1)
                return new HttpResponseMessage(HttpStatusCode.ServiceUnavailable);
            await retry.Task.WaitAsync(token);
            return Lookup(path);
        });

        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(12));
        var token = timeout.Token;
        using var subscribedTab = await SubscriptionTests.Connect(factory, observer, token);
        await Subscribe(subscribedTab, token);
        using var firstTab = await SubscriptionTests.Connect(factory, author, token);
        var before = await Send(subscribedTab, "GetPresence", [server], token);
        Assert.That(OnlineUsers(await Read(subscribedTab, frame => HasInvocation(frame, before), token)), Is.EqualTo(new[] { observer }));

        retry.SetResult();
        await Read(subscribedTab, frame => IsPresenceChange(frame, author, true), token);
        using var secondTab = await SubscriptionTests.Connect(factory, author, token);
        await firstTab.CloseAsync(WebSocketCloseStatus.NormalClosure, null, token);
        var whileConnected = await Send(subscribedTab, "GetPresence", [server], token);
        Assert.That(OnlineUsers(await Read(subscribedTab, frame => HasInvocation(frame, whileConnected), token)),
            Is.EquivalentTo(new[] { observer, author }));
        Assert.That(attempts, Is.EqualTo(2));

        await secondTab.CloseAsync(WebSocketCloseStatus.NormalClosure, null, token);
        await Read(subscribedTab, frame => IsPresenceChange(frame, author, false), token);
    }

    [Test]
    public async Task BackgroundRetriesContinueAfterAnUnexpectedFailure()
    {
        var attempts = 0;
        await using var host = new RealtimeWebApplicationFactory();
        await using var factory = WithDirectory(host, (path, _) =>
        {
            if (path != UserServers(author))
                return Task.FromResult(Lookup(path));
            var attempt = Interlocked.Increment(ref attempts);
            if (attempt == 2)
                throw new InvalidOperationException("Synthetic background failure.");
            return Task.FromResult(attempt == 1
                ? new HttpResponseMessage(HttpStatusCode.ServiceUnavailable)
                : Lookup(path));
        }, new RealtimeHealth { Ready = true });

        using var client = factory.CreateClient();
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(12));
        var token = timeout.Token;
        using var socket = await SubscriptionTests.Connect(factory, observer, token);
        await Subscribe(socket, token);
        using var failingUser = await SubscriptionTests.Connect(factory, author, token);
        await Read(socket, frame => IsPresenceChange(frame, author, true), token);
        Assert.That(attempts, Is.EqualTo(3));

        using var live = await client.GetAsync("/health", token);
        using var ready = await client.GetAsync("/ready", token);
        Assert.That(live.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        Assert.That(ready.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        var presence = await Send(socket, "GetPresence", [server], token);
        Assert.That(OnlineUsers(await Read(socket, frame => HasInvocation(frame, presence), token)),
            Is.EquivalentTo(new[] { observer, author }));
    }

    [TestCase(HttpStatusCode.Unauthorized)]
    [TestCase(HttpStatusCode.Forbidden)]
    public async Task InternalApiAuthorizationFailureBlocksReadinessUntilAFreshProbeSucceeds(HttpStatusCode status)
    {
        var deny = false;
        var probeStatus = HttpStatusCode.NoContent;
        var probeStarted = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var completeProbe = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        await using var host = new RealtimeWebApplicationFactory();
        await using var factory = WithDirectory(host, async (path, token) =>
        {
            if (path == "/internal/v1/ready")
            {
                if (probeStarted.TrySetResult())
                    await completeProbe.Task.WaitAsync(token);
                return new HttpResponseMessage(probeStatus);
            }
            return deny && path == UserMembership(author) ? new HttpResponseMessage(status) : Lookup(path);
        }, new RealtimeHealth { Ready = true }, manualClock: new AdjustableClock());
        using var client = factory.CreateClient();
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(12));
        var token = timeout.Token;
        using var authorSocket = await SubscriptionTests.Connect(factory, author, token);
        using var observerSocket = await SubscriptionTests.Connect(factory, observer, token);
        await Subscribe(authorSocket, token);
        await Subscribe(observerSocket, token);

        var directory = factory.Services.GetRequiredService<AppUserDirectory>();
        var oldProbe = directory.CheckAsync(token);
        await probeStarted.Task.WaitAsync(token);
        deny = true;
        await factory.Services.GetRequiredService<MembershipChecks>().RecheckAsync(author, server, token);
        completeProbe.SetResult();
        await oldProbe;

        using var ready = await client.GetAsync("/ready", token);
        using var live = await client.GetAsync("/health", token);
        Assert.That(ready.StatusCode, Is.EqualTo(HttpStatusCode.ServiceUnavailable));
        Assert.That(live.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        Assert.That(factory.Services.GetRequiredService<ServerSubscriptions>().GetRecipients(server), Has.Length.EqualTo(1));
        var presence = await Send(observerSocket, "GetPresence", [server], token);
        Assert.That((await Read(observerSocket, frame => HasInvocation(frame, presence), token)).GetProperty("error").GetString(),
            Does.EndWith("service_unavailable"));
        Assert.That(host.Logs.Any(log => log.MessageTemplate.Text.StartsWith("Internal app API rejected", StringComparison.Ordinal)),
            Is.True);

        deny = false;
        probeStatus = HttpStatusCode.OK;
        Func<Task> probe = () => directory.CheckAsync(token);
        await Assert.ThatAsync(probe, Throws.TypeOf<HttpRequestException>());
        using var stillUnavailable = await client.GetAsync("/ready", token);
        Assert.That(stillUnavailable.StatusCode, Is.EqualTo(HttpStatusCode.ServiceUnavailable));

        probeStatus = HttpStatusCode.NoContent;
        await directory.CheckAsync(token);
        using var recovered = await client.GetAsync("/ready", token);
        Assert.That(recovered.StatusCode, Is.EqualTo(HttpStatusCode.OK));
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

    [TestCase(false)]
    [TestCase(true)]
    public async Task UnavailableMembershipPausesDeliveryAndStopsRetryingAfterDisconnect(bool timeOut)
    {
        var denied = false;
        var failures = 0;
        var clock = new AdjustableClock();
        await using var host = new RealtimeWebApplicationFactory();
        await using var factory = WithDirectory(host, async (path, token) =>
        {
            if (path != UserMembership(author) || !denied)
                return Lookup(path);
            Interlocked.Increment(ref failures);
            if (timeOut)
                await Task.Delay(Timeout.InfiniteTimeSpan, token);
            return new HttpResponseMessage(HttpStatusCode.ServiceUnavailable);
        }, manualClock: clock);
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
        await Read(authorSocket, frame => HasInvocation(frame, unsubscribe), token);
        await authorSocket.CloseAsync(WebSocketCloseStatus.NormalClosure, null, token);
        await Read(observerSocket, frame => IsPresenceChange(frame, author, false), token);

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
        await using var factory = WithDirectory(host, async (path, token) =>
        {
            if (path != UserMembership(author) || !hang)
                return Lookup(path);
            entered.TrySetResult();
            await Task.Delay(Timeout.InfiniteTimeSpan, token);
            return Lookup(path);
        }, manualClock: clock);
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
        Func<Task> waitForRecheck = () => recheck;
        Assert.CatchAsync<OperationCanceledException>(waitForRecheck);
        Assert.That(subscriptions.GetRecipients(server), Has.Length.EqualTo(1), "The pair is paused while unchecked.");

        hang = false;
        clock.Offset = TimeSpan.FromMinutes(1);
        await checks.RetryAsync(token);
        Assert.That(subscriptions.GetRecipients(server), Has.Length.EqualTo(3), "The retry resumes both tabs.");
    }

    [Test]
    public async Task ADelayedLeaveAfterRejoiningResumesOnlySubscribedTabs()
    {
        await using var host = new RealtimeWebApplicationFactory();
        await using var factory = WithDirectory(host, (path, _) => Task.FromResult(Lookup(path)));
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(12));
        var token = timeout.Token;
        using var staying = await SubscriptionTests.Connect(factory, author, token);
        using var leaving = await SubscriptionTests.Connect(factory, author, token);
        await Subscribe(staying, token);
        await Subscribe(leaving, token);
        var unsubscribe = await Send(leaving, "UnsubscribeServer", [server], token);
        await Read(leaving, frame => HasInvocation(frame, unsubscribe), token);

        // The leave arrived late, and app already reports the rejoined membership.
        await factory.Services.GetRequiredService<MembershipChecks>().RecheckAsync(author, server, token);

        await Read(staying, frame => HasTarget(frame, "ServerResyncRequired"), token);
        Assert.That(factory.Services.GetRequiredService<ServerSubscriptions>().GetRecipients(server), Has.Length.EqualTo(1));
        var presence = await Send(leaving, "GetPresence", [server], token);
        Assert.That((await Read(leaving, frame => HasInvocation(frame, presence), token)).GetProperty("error").GetString(),
            Does.EndWith("subscription.required"));
    }

    [Test]
    public async Task ANewTabCanSubscribeBeforeTheLastAbortedTabFinishesCleanup()
    {
        var unavailable = false;
        var serversUnavailable = false;
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(12));
        var token = timeout.Token;
        var delayed = new DelayFirstDisconnect(token);
        var clock = new AdjustableClock();
        await using var host = new RealtimeWebApplicationFactory();
        await using var configured = WithDirectory(host, (path, _) => Task.FromResult(
            (unavailable && path == UserMembership(author)) || (serversUnavailable && path == UserServers(author))
                ? new HttpResponseMessage(HttpStatusCode.ServiceUnavailable)
                : Lookup(path)), manualClock: clock);
        await using var factory = configured.WithWebHostBuilder(builder => builder.ConfigureServices(services =>
            services.Configure<HubOptions>(options => options.AddFilter(delayed))));
        using var oldTab = await SubscriptionTests.Connect(factory, author, token);
        await Subscribe(oldTab, token);
        using var observerSocket = await SubscriptionTests.Connect(factory, observer, token);
        await Subscribe(observerSocket, token);
        var checks = factory.Services.GetRequiredService<MembershipChecks>();
        unavailable = true;
        await checks.RecheckAsync(author, server, token);

        try
        {
            await oldTab.CloseAsync(WebSocketCloseStatus.NormalClosure, null, token);
            await delayed.Entered.Task.WaitAsync(token);
            unavailable = false;
            serversUnavailable = true;
            using var newTab = await SubscriptionTests.Connect(factory, author, token);
            await Subscribe(newTab, token);
            var beforeRetry = await Send(observerSocket, "GetPresence", [server], token);
            Assert.That(OnlineUsers(await Read(observerSocket, frame => HasInvocation(frame, beforeRetry), token)),
                Is.EqualTo(new[] { observer }));

            serversUnavailable = false;
            clock.Offset = TimeSpan.FromMinutes(1);
            await checks.RetryAsync(token);
            var afterRetry = await Send(observerSocket, "GetPresence", [server], token);
            Assert.That(OnlineUsers(await Read(observerSocket, frame => HasInvocation(frame, afterRetry), token)),
                Is.EquivalentTo(new[] { observer, author }));
            Assert.That(factory.Services.GetRequiredService<ServerSubscriptions>().GetRecipients(server), Has.Length.EqualTo(2));
        }
        finally
        {
            delayed.Release.TrySetResult();
        }
    }

    [Test]
    public async Task CancellingTheFirstTabCancelsItsMembershipLoad()
    {
        var entered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var cancelled = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        await using var host = new RealtimeWebApplicationFactory();
        await using var factory = WithDirectory(host, async (path, token) =>
        {
            if (path == UserServers(author) && entered.TrySetResult())
            {
                try
                {
                    await Task.Delay(Timeout.InfiniteTimeSpan, token);
                }
                catch (OperationCanceledException) when (token.IsCancellationRequested)
                {
                    cancelled.TrySetResult();
                    throw;
                }
            }

            return Lookup(path);
        });
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(10));
        using var aborted = new CancellationTokenSource();
        var checks = factory.Services.GetRequiredService<MembershipChecks>();
        var connecting = checks.ConnectAsync(author, "first", aborted.Token);
        await entered.Task.WaitAsync(timeout.Token);

        aborted.Cancel();

        Func<Task> complete = () => connecting.WaitAsync(timeout.Token);
        Assert.CatchAsync<OperationCanceledException>(complete);
        Assert.That(cancelled.Task.IsCompletedSuccessfully, Is.True);
        Assert.That(factory.Services.GetRequiredService<ServerSubscriptions>().ConnectionCount, Is.Zero);
        await checks.ConnectAsync(author, "second", timeout.Token);
        Assert.That(factory.Services.GetRequiredService<ServerSubscriptions>().HasConnections(author), Is.True);
        await checks.DisconnectAsync(author, "second");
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

        using var failed = await SubscriptionTests.StartHandshake(factory, author, token);
        var close = await Read(failed, frame => frame.TryGetProperty("type", out var type) && type.GetInt32() == 7, token);
        Assert.That(close.GetProperty("error").GetString(), Is.Not.Empty);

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
        Assert.That(completion.TryGetProperty("result", out _), Is.True);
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
        Func<string, CancellationToken, Task<HttpResponseMessage>> lookup, RealtimeHealth? health = null,
        TimeProvider? manualClock = null) =>
        host.WithWebHostBuilder(builder => builder
            .ConfigureAppConfiguration((_, configuration) => configuration.AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["InternalApi:AppUrl"] = "http://app.test",
                ["InternalApi:Key"] = "realtime-acceptance-test"
            }))
            .ConfigureServices(services =>
            {
                services.AddSingleton(health ?? new RealtimeHealth(requireDependencies: false))
                    .PostConfigure<HttpClientFactoryOptions>("AppUserDirectory", options =>
                        options.HttpMessageHandlerBuilderActions.Add(handler => handler.PrimaryHandler = new Directory(lookup)));
                if (manualClock is not null)
                {
                    services.AddSingleton(manualClock);
                    services.Remove(services.Single(service => service.ImplementationType == typeof(MembershipRetryWorker)));
                }
            }));

    private sealed class Directory(Func<string, CancellationToken, Task<HttpResponseMessage>> lookup) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) =>
            lookup(request.RequestUri!.AbsolutePath, cancellationToken);
    }

    private sealed class DelayFirstDisconnect(CancellationToken cancellationToken) : IHubFilter
    {
        public TaskCompletionSource Entered { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public TaskCompletionSource Release { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public async Task OnDisconnectedAsync(HubLifetimeContext context, Exception? exception,
            Func<HubLifetimeContext, Exception?, Task> next)
        {
            if (Entered.TrySetResult())
                await Release.Task.WaitAsync(cancellationToken);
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
