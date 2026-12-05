using System.Net;
using System.Net.Http.Json;
using System.Net.WebSockets;
using System.Runtime.CompilerServices;
using System.Text.Json;
using app.Application.Contracts.Events;
using DotNet.Testcontainers.Builders;
using MassTransit;
using Microsoft.AspNetCore.Hosting;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Http;
using NUnit.Framework;
using realtime.Host.State;

namespace realtime.Host.Tests;

[Category("Integration")]
[NonParallelizable]
public sealed class BrokerDeliveryTests
{
    private static readonly ConditionalWeakTable<WebSocket, Queue<JsonElement>> PendingFrames = new();

    [Test]
    public async Task BrokerEventsReachSubscribedSocketsAndMembershipRecoversAfterAppFailure()
    {
        var (alice, bob, server, channel, message) = (Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid());
        var app = new AppDirectory(alice, bob, server, channel);
        const ushort amqpPort = 5672;
        await using var rabbit = new ContainerBuilder("rabbitmq:3-management-alpine")
            .WithPortBinding(amqpPort, true)
            .WithWaitStrategy(Wait.ForUnixContainer().UntilInternalTcpPortIsAvailable(amqpPort))
            .Build();
        await rabbit.StartAsync();

        using var configuration = new TestEnvironment(new Dictionary<string, string?>
        {
            ["RabbitMq__Host"] = rabbit.Hostname,
            ["RabbitMq__Port"] = rabbit.GetMappedPublicPort(amqpPort).ToString(),
            ["RabbitMq__Username"] = "guest",
            ["RabbitMq__Password"] = "guest"
        });

        await using var host = new RealtimeWebApplicationFactory();
        await using var factory = host.WithWebHostBuilder(builder => builder
            .ConfigureAppConfiguration((_, configuration) => configuration.AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["InternalApi:AppUrl"] = "http://app.test",
                ["InternalApi:Key"] = "broker-test-key"
            }))
            .ConfigureServices(services => services.PostConfigure<HttpClientFactoryOptions>("AppUserDirectory", options =>
                options.HttpMessageHandlerBuilderActions.Add(handler => handler.PrimaryHandler = app))));
        using var client = factory.CreateClient();
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(90));
        var token = timeout.Token;
        while (true)
        {
            using var ready = await client.GetAsync("/ready", token);
            if (ready.IsSuccessStatusCode)
                break;
            await Task.Delay(150, token);
        }

        using var aliceFirst = await SubscriptionTests.Connect(factory, alice, token);
        using var aliceSecond = await SubscriptionTests.Connect(factory, alice, token);
        using var bobSocket = await SubscriptionTests.Connect(factory, bob, token);
        using var aliceWithoutSubscription = await SubscriptionTests.Connect(factory, alice, token);

        var args = new[] { server };
        await Invoke(aliceFirst, "SubscribeServer", args, token);
        await Invoke(aliceSecond, "SubscribeServer", args, token);
        var snapshot = await Invoke(bobSocket, "SubscribeServer", args, token);
        Assert.That(snapshot.GetProperty("result").GetProperty("onlineUserIds")
            .EnumerateArray().Select(id => id.GetGuid()), Is.EquivalentTo(new[] { alice, bob }));

        await Invoke(aliceFirst, "StartTyping", [server, channel], token);
        await Invoke(aliceSecond, "StartTyping", [server, channel], token);
        var typing = await ReadUntil(bobSocket, frame => HasTarget(frame, "TypingStarted"), token);
        Assert.That(typing.GetProperty("arguments")[0].GetProperty("userId").GetGuid(), Is.EqualTo(alice));

        var now = DateTimeOffset.UtcNow;
        var bus = factory.Services.GetRequiredService<IBus>();
        var events = new IntegrationEvent[]
        {
            new ChannelCreated(Guid.NewGuid(), 1, now, alice, channel, server, "general", now),
            new MessageCreated(Guid.NewGuid(), 1, now, alice, message, server, channel, alice, "hello", now, null, null, 1),
            new MessageEdited(Guid.NewGuid(), 1, now, alice, message, server, channel, "edited", now, now, 2)
            { AuthorDisplayName = "Alice", ChannelName = "general" },
            new MessageDeleted(Guid.NewGuid(), 1, now, alice, message, server, channel, now, now, now, 3),
            new MemberJoined(Guid.NewGuid(), 1, now, alice, server, null, now),
            new MemberLeft(Guid.NewGuid(), 1, now, alice, server)
        };
        foreach (var integrationEvent in events)
        {
            if (integrationEvent is MemberJoined)
                app.TransientFailures = 1;
            if (integrationEvent is MemberLeft)
                app.AliceMember = false;
            await Send(bus, integrationEvent, token);
            var delivery = await ReadUntil(bobSocket, frame =>
            {
                Assert.That(HasTarget(frame, "TypingStarted"), Is.False, "A second tab must not bypass the typing limit.");
                return HasTarget(frame, integrationEvent.GetType().Name);
            }, token);
            var payload = delivery.GetProperty("arguments")[0];
            Assert.That(payload.GetProperty("eventId").GetGuid(), Is.EqualTo(integrationEvent.EventId));
            if (integrationEvent is MessageEdited)
            {
                Assert.That(payload.GetProperty("authorDisplayName").GetString(), Is.EqualTo("Alice"));
                Assert.That(payload.GetProperty("channelName").GetString(), Is.EqualTo("general"));
            }
        }
        await ReadUntil(aliceWithoutSubscription, frame =>
        {
            Assert.That(events.Any(message => HasTarget(frame, message.GetType().Name)), Is.False);
            return HasTarget(frame, "ServerMembershipChanged");
        }, token);
        Assert.That(app.TransientFailures, Is.Zero);

        await ReadUntilAll(aliceSecond, token, "ServerAccessRevoked", "ServerMembershipChanged");
        var afterLeave = await Invoke(bobSocket, "GetPresence", args, token);
        Assert.That(afterLeave.GetProperty("result").GetProperty("onlineUserIds")
            .EnumerateArray().Select(id => id.GetGuid()), Is.EqualTo(new[] { bob }));

        app.AliceMember = true;
        await Invoke(aliceFirst, "SubscribeServer", args, token);
        await Invoke(aliceSecond, "SubscribeServer", args, token);

        app.FailAliceCheck = true;
        await Send(bus, new MemberLeft(Guid.NewGuid(), 1, now, alice, server), token);
        await ReadUntil(aliceFirst, frame => HasTarget(frame, "ServerMembershipChanged") &&
            factory.Services.GetRequiredService<ServerSubscriptions>().GetRecipients(server).Length == 1, token);
        var paused = await Invoke(aliceSecond, "GetPresence", args, token);
        Assert.That(paused.GetProperty("error").GetString(), Does.EndWith("service_unavailable"));
        await Invoke(aliceSecond, "UnsubscribeServer", args, token);
        app.FailAliceCheck = false;
        await ReadUntil(aliceFirst, frame => HasTarget(frame, "ServerResyncRequired"), token);
        Assert.That(factory.Services.GetRequiredService<ServerSubscriptions>().GetRecipients(server), Has.Length.EqualTo(2));
        var unsubscribed = await Invoke(aliceSecond, "GetPresence", args, token);
        Assert.That(unsubscribed.GetProperty("error").GetString(), Does.EndWith("subscription.required"));

        app.FailReadiness = true;
        await AssertUnavailable(client, bobSocket, server, channel, token);
        app.FailReadiness = false;
        await AssertRecovered(client, bobSocket, server, token);

        Assert.That((await rabbit.ExecAsync(["rabbitmqctl", "stop_app"], token)).ExitCode, Is.Zero);
        await AssertUnavailable(client, bobSocket, server, channel, token);
        Assert.That((await rabbit.ExecAsync(["rabbitmqctl", "start_app"], token)).ExitCode, Is.Zero);
        await AssertRecovered(client, bobSocket, server, token);

        await Send(bus, new MemberLeft(Guid.NewGuid(), 2, now, alice, server), token);
        await Send(bus, new MemberLeft(Guid.Empty, 1, now, alice, server), token);
        var queue = await bus.GetSendEndpoint(new Uri($"exchange:{MessagingTopology.RealtimeQueue}"));
        await queue.Send(new ServerCreated(Guid.NewGuid(), 1, now, alice, server, "unknown to realtime", now), token);
        while (true)
        {
            var queues = await rabbit.ExecAsync(["rabbitmqctl", "list_queues", "name", "messages_ready", "--quiet"], token);
            var counts = queues.Stdout.Split('\n').Select(line => line.Trim()).ToArray();
            if (counts.Contains("shubcord-realtime_error\t2") && counts.Contains("shubcord-realtime_skipped\t1"))
                break;
            await Task.Delay(150, token);
        }

        var traces = host.Activities;
        Assert.That(traces.Any(activity => activity.OperationName == "signalr.send" &&
            activity.GetTagItem("messaging.operation.name") is nameof(MessageCreated)), Is.True);
        using var metrics = await client.GetAsync("/metrics", token);
        var scrape = await metrics.Content.ReadAsStringAsync(token);
        using (Assert.EnterMultipleScope())
        {
            Assert.That(scrape, Does.Contain("shubcord_realtime_sends_total"));
            Assert.That(scrape, Does.Contain("shubcord_realtime_consume_delivered_total"));
            Assert.That(scrape, Does.Match(@"(?m)^shubcord_realtime_consume_errors_total(?:\{[^}]*\})? 2 \d+$"));
            Assert.That(scrape, Does.Match(@"(?m)^shubcord_realtime_consume_skipped_total(?:\{[^}]*\})? 1 \d+$"));
            Assert.That(scrape, Does.Match(@"(?m)^shubcord_realtime_message_delay_seconds_count(?:\{[^}]*\})? 1 \d+$"));
            Assert.That(scrape, Does.Match(@"(?m)^shubcord_realtime_connections(?:\{[^}]*\})? 4 \d+$"));
        }

        app.ThrowOnReadiness = true;
        await ReadUntil(bobSocket, frame => Availability(frame, false), token);
        using var failedHealth = await client.GetAsync("/health", token);
        using var failedReadiness = await client.GetAsync("/ready", token);
        Assert.That(failedHealth.StatusCode, Is.EqualTo(HttpStatusCode.ServiceUnavailable));
        Assert.That(failedReadiness.StatusCode, Is.EqualTo(HttpStatusCode.ServiceUnavailable));
    }

    private static async Task AssertUnavailable(HttpClient client, WebSocket socket, Guid server, Guid channel,
        CancellationToken token)
    {
        await ReadUntil(socket, frame => Availability(frame, false), token);
        using var ready = await client.GetAsync("/ready", token);
        using var live = await client.GetAsync("/health", token);
        Assert.That(ready.StatusCode, Is.EqualTo(HttpStatusCode.ServiceUnavailable));
        Assert.That(live.StatusCode, Is.EqualTo(HttpStatusCode.OK));

        foreach (var method in new[] { "GetPresence", "SubscribeServer", "StartTyping" })
        {
            var args = method == "StartTyping" ? new[] { server, channel } : [server];
            var result = await Invoke(socket, method, args, token);
            Assert.That(result.GetProperty("error").GetString(), Does.EndWith("service_unavailable"), method);
        }
    }

    private static async Task AssertRecovered(HttpClient client, WebSocket socket, Guid server, CancellationToken token)
    {
        await ReadUntil(socket, frame => Availability(frame, true), token);
        using var ready = await client.GetAsync("/ready", token);
        Assert.That(ready.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        var result = await Invoke(socket, "GetPresence", [server], token);
        Assert.That(result.TryGetProperty("result", out _), Is.True);
    }

    private static async Task Send(IBus bus, IntegrationEvent message, CancellationToken token)
    {
        var binding = MessagingTopology.Events.Single(binding => binding.MessageType == message.GetType());
        var endpoint = await bus.GetSendEndpoint(new Uri($"exchange:{binding.ExchangeName}"));
        await endpoint.Send(message, message.GetType(), token);
    }

    private static async Task<JsonElement> Invoke(WebSocket socket, string method, Guid[] arguments, CancellationToken token)
    {
        var invocationId = Guid.NewGuid().ToString("N");
        await SubscriptionTests.SendFrame(socket, JsonSerializer.Serialize(new { type = 1, invocationId, target = method, arguments }), token);
        return await ReadUntil(socket, frame => frame.TryGetProperty("invocationId", out var value) &&
            value.GetString() == invocationId, token);
    }

    private static bool HasTarget(JsonElement frame, string target) =>
        frame.TryGetProperty("target", out var value) && value.GetString() == target;

    private static bool Availability(JsonElement frame, bool available) => HasTarget(frame, "ServiceStateChanged") &&
        frame.GetProperty("arguments")[0].GetProperty("isAvailable").GetBoolean() == available;

    private static async Task<JsonElement> ReadUntil(WebSocket socket, Func<JsonElement, bool> predicate, CancellationToken token)
    {
        var pending = PendingFrames.GetOrCreateValue(socket);
        while (true)
        {
            while (pending.TryDequeue(out var next))
            {
                if (predicate(next))
                    return next;
            }

            var text = await SubscriptionTests.ReceiveFrame(socket, token);
            foreach (var frame in text.Split('\u001e', StringSplitOptions.RemoveEmptyEntries))
            {
                using var document = JsonDocument.Parse(frame);
                pending.Enqueue(document.RootElement.Clone());
            }
        }
    }

    private static async Task ReadUntilAll(WebSocket socket, CancellationToken token, params string[] targets)
    {
        var remaining = new HashSet<string>(targets, StringComparer.Ordinal);
        while (remaining.Count > 0)
        {
            await ReadUntil(socket, frame =>
                frame.TryGetProperty("target", out var value) && value.GetString() is { } target && remaining.Remove(target),
                token);
        }
    }

    private sealed class AppDirectory(Guid alice, Guid bob, Guid server, Guid channel) : HttpMessageHandler
    {
        public volatile bool AliceMember = true;
        public volatile bool FailAliceCheck;
        public volatile bool FailReadiness;
        public volatile bool ThrowOnReadiness;
        public int TransientFailures;

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            var path = request.RequestUri!.AbsolutePath;
            if (path.EndsWith($"/members/{alice}", StringComparison.Ordinal) &&
                Interlocked.Exchange(ref TransientFailures, 0) > 0)
                throw new InvalidOperationException("Synthetic transient failure.");
            var reply = path switch
            {
                "/internal/v1/ready" when ThrowOnReadiness => throw new InvalidOperationException("Synthetic probe failure."),
                "/internal/v1/ready" => new HttpResponseMessage(FailReadiness
                    ? HttpStatusCode.ServiceUnavailable
                    : HttpStatusCode.NoContent),
                var value when value == $"/internal/v1/users/{alice}/servers" =>
                    Json(new { serverIds = AliceMember ? new[] { server } : Array.Empty<Guid>() }),
                var value when value == $"/internal/v1/users/{bob}/servers" => Json(new { serverIds = new[] { server } }),
                var value when value.EndsWith($"/members/{alice}", StringComparison.Ordinal) => FailAliceCheck
                    ? new HttpResponseMessage(HttpStatusCode.ServiceUnavailable)
                    : Json(new { isMember = AliceMember }),
                var value when value.EndsWith($"/members/{bob}", StringComparison.Ordinal) => Json(new { isMember = true }),
                var value when value.EndsWith($"/channels/{channel}", StringComparison.Ordinal) =>
                    Json(new { serverId = server, channelId = channel }),
                _ => new HttpResponseMessage(HttpStatusCode.NotFound)
            };
            return Task.FromResult(reply);
        }

        private static HttpResponseMessage Json<T>(T payload) => new(HttpStatusCode.OK) { Content = JsonContent.Create(payload) };
    }
}
