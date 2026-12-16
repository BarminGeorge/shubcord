using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using app.Application.Contracts.Events;
using app.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using RabbitMQ.Client;
using Testcontainers.RabbitMq;

namespace app.Host.Tests;

[Category("Integration")]
public sealed class PublicApiTests : ApiFixture
{
    private static string MessagesPath => $"/api/v1/servers/{ServerId}/channels/{ChannelId}/messages";

    private static HttpClient PublicClient(TestHost server, string subject = "member")
    {
        var client = server.CreateClient();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", CreateToken(subject: subject));
        return client;
    }

    private static async Task AssertError(HttpResponseMessage response, int status, string code)
    {
        var json = await response.Content.ReadAsStringAsync();
        Assert.That((int)response.StatusCode, Is.EqualTo(status), json);
        Assert.That(JsonSerializer.Deserialize<JsonElement>(json).GetProperty("code").GetString(), Is.EqualTo(code));
    }

    [TestCase("/ready")]
    [TestCase("/readiness")]
    public async Task ReadinessReportsStoppedBusWithoutAuthentication(string path)
    {
        using var client = host!.CreateClient();
        using var response = await client.GetAsync(path);
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.ServiceUnavailable));
    }

    [Test]
    public async Task InvalidInputFailsBeforeWriting()
    {
        using var client = PublicClient(host!);
        await AssertError(await client.PostAsJsonAsync(MessagesPath, new { body = "valid" }), 400, "validation_error");
        client.DefaultRequestHeaders.Add("Idempotency-Key", Guid.NewGuid().ToString());
        await AssertError(await client.PostAsJsonAsync(MessagesPath, new { body = "  " }), 400, "validation_error");
        await AssertError(await client.PostAsJsonAsync(MessagesPath, new { body = new string('a', 4001) }), 400, "validation_error");
        await AssertError(await client.PostAsJsonAsync("/api/v1/servers", new { name = new string('a', 101) }), 400, "validation_error");
        await AssertError(await client.PostAsJsonAsync($"/api/v1/servers/{ServerId}/channels", new { name = " " }), 400, "validation_error");
        await AssertError(await client.PostAsJsonAsync("/api/v1/invites/join", new { code = (string?)null }), 400, "validation_error");
        await AssertError(await client.GetAsync(MessagesPath + "?limit=101"), 400, "validation_error");
    }

    [TestCase("12345678-1234-1234-9234-123456789abc")]
    [TestCase("12345678-1234-4234-1234-123456789abc")]
    public async Task RejectsWrongUuidVersionOrVariant(string key)
    {
        using var client = PublicClient(host!);
        client.DefaultRequestHeaders.Add("Idempotency-Key", key);
        await AssertError(await client.PostAsJsonAsync(MessagesPath, new { body = "valid" }), 400, "validation_error");
    }

    [Test]
    public async Task InvalidRevisionsAndLegacyRequestsUseThePublicErrorContract()
    {
        using var client = PublicClient(host!);
        var path = $"{MessagesPath}/{Guid.NewGuid()}";
        await AssertError(await client.DeleteAsync(path), 400, "validation_error");
        await AssertError(await client.DeleteAsync(path + "?expectedRevision=-1"), 400, "validation_error");
        await AssertError(await client.PatchAsJsonAsync(path, new { body = "ok", expectedRevision = 0 }), 400, "validation_error");
        await AssertError(await client.PatchAsJsonAsync(path, new { body = " ", expectedRevision = 1 }), 400, "validation_error");
        await AssertError(await client.PostAsJsonAsync("/api/servers", new { name = " " }), 400, "validation_error");
        await AssertError(await client.GetAsync($"/api/v1/servers/{ServerId}/journal?limit=0"), 400, "validation_error");
        await AssertError(await client.GetAsync($"/api/servers/{ServerId}/messages?limit=101"), 400, "validation_error");

        client.DefaultRequestHeaders.Add("Idempotency-Key", Guid.NewGuid().ToString());
        var legacy = $"/api/servers/{ServerId}/channels/{ChannelId}/messages";
        await AssertError(await client.PostAsJsonAsync(legacy, new { body = " " }), 400, "validation_error");
        using var corrected = await client.PostAsJsonAsync(legacy, new { body = new string('a', 4000) });
        Assert.That(corrected.StatusCode, Is.EqualTo(HttpStatusCode.OK));
    }

    [TestCase("")]
    [TestCase("?limit=1")]
    [TestCase("?limit=100")]
    public async Task HistoryAcceptsDefaultAndBoundaryPageSizes(string query)
    {
        using var client = PublicClient(host!);
        using var response = await client.GetAsync(MessagesPath + query);
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK));
    }

    [TestCase("/api/servers/{0}/channels/{1}/messages")]
    [TestCase("/api/servers/{0}/messages")]
    [TestCase("/api/v1/servers/{0}/channels/{1}/messages")]
    public async Task AllSendRoutesValidateKeysAndReplaySuccessfulResponses(string template)
    {
        using var client = PublicClient(host!);
        var path = string.Format(template, ServerId, ChannelId);
        var payload = new { body = "Привет!", channelId = ChannelId };
        client.DefaultRequestHeaders.Add("Idempotency-Key", "invalid");
        await AssertError(await client.PostAsJsonAsync(path, payload), 400, "validation_error");
        client.DefaultRequestHeaders.Remove("Idempotency-Key");
        client.DefaultRequestHeaders.Add("Idempotency-Key", Guid.NewGuid().ToString());
        using var first = await client.PostAsJsonAsync(path, payload);
        using var repeat = await client.PostAsJsonAsync(path, payload);
        Assert.That(first.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        Assert.That(repeat.StatusCode, Is.EqualTo(first.StatusCode));
        Assert.That(await repeat.Content.ReadAsStringAsync(), Is.EqualTo(await first.Content.ReadAsStringAsync()));
    }

    [Test]
    public async Task DatabaseOutageReturnsSafePublicError()
    {
        var connection = new Npgsql.NpgsqlConnectionStringBuilder(postgres!.GetConnectionString())
        {
            Database = "nonexistent_database"
        };
        using var broken = new TestHost(Key, connection.ConnectionString, Environments.Production);
        using var client = PublicClient(broken);
        client.DefaultRequestHeaders.Add("Idempotency-Key", Guid.NewGuid().ToString());
        using var response = await client.PostAsJsonAsync(MessagesPath, new { body = "test" });
        await AssertError(response, 500, "internal_error");
        Assert.That(await response.Content.ReadAsStringAsync(), Does.Not.Contain(connection.Database));
    }

    [Test]
    public async Task ConcurrentSendAcrossHostsCreatesOneMessageAndReplaysResponse()
    {
        using var replica = CreateHost();
        using var client = PublicClient(host!);
        using var second = PublicClient(replica);
        var key = Guid.NewGuid().ToString();
        client.DefaultRequestHeaders.Add("Idempotency-Key", key);
        second.DefaultRequestHeaders.Add("Idempotency-Key", key);
        var payload = new { body = Guid.NewGuid().ToString() };
        var results = await Task.WhenAll(client.PostAsJsonAsync(MessagesPath, payload),
            second.PostAsJsonAsync(MessagesPath, payload));
        Assert.That(results.Any(r => r.IsSuccessStatusCode), Is.True,
            string.Join(" / ", await Task.WhenAll(results.Select(r => r.Content.ReadAsStringAsync()))));
        var original = await results.First(r => r.IsSuccessStatusCode).Content.ReadAsStringAsync();
        foreach (var response in results.Where(r => !r.IsSuccessStatusCode))
            await AssertError(response, 409, "message.idempotency_conflict");
        using var replay = await client.PostAsJsonAsync(MessagesPath, payload);
        Assert.That(replay.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        Assert.That(await replay.Content.ReadAsStringAsync(), Is.EqualTo(original));
        await AssertError(await client.PostAsJsonAsync(MessagesPath, new { body = "changed" }), 409, "message.idempotency_conflict");
        using var outsider = PublicClient(host!, Subject);
        outsider.DefaultRequestHeaders.Add("Idempotency-Key", key);
        Assert.That((await outsider.PostAsJsonAsync(MessagesPath, payload)).IsSuccessStatusCode, Is.False);
        await using var scope = host!.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        Assert.That(await db.Messages.CountAsync(m => m.Body == payload.body), Is.EqualTo(1));
    }

    [Test]
    public async Task ChatLifecyclePublishesCommittedMessageToRabbitMq()
    {
        await using var broker = new RabbitMqBuilder("rabbitmq:3.13-alpine").Build();
        await broker.StartAsync();
        var factory = new ConnectionFactory { Uri = new Uri(broker.GetConnectionString()) };
        await using var connection = await factory.CreateConnectionAsync();
        await using var channel = await connection.CreateChannelAsync();
        await channel.ExchangeDeclareAsync(MessagingTopology.MessageCreatedExchange, ExchangeType.Fanout, durable: true);
        var queue = await channel.QueueDeclareAsync();
        await channel.QueueBindAsync(queue.QueueName, MessagingTopology.MessageCreatedExchange, "");
        using var app = new TestHost(Key, postgres!.GetConnectionString(), Environments.Production, broker: broker);
        using var owner = PublicClient(app, "owner");
        using var member = PublicClient(app);

        static async Task<JsonElement> Post(HttpClient client, string path, object payload)
        {
            using var response = await client.PostAsJsonAsync(path, payload);
            var json = await response.Content.ReadAsStringAsync();
            Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK), json);
            return JsonSerializer.Deserialize<JsonElement>(json);
        }

        var server = await Post(owner, "/api/v1/servers", new { name = "Team" });
        var root = $"/api/v1/servers/{server.GetProperty("id").GetGuid()}";
        var room = await Post(owner, root + "/channels", new { name = "Topic" });
        var invite = await Post(owner, root + "/invites", new { });
        await Post(member, "/api/v1/invites/join", new { code = invite.GetProperty("code").GetString() });
        var path = $"{root}/channels/{room.GetProperty("id").GetGuid()}/messages";
        member.DefaultRequestHeaders.Add("Idempotency-Key", Guid.NewGuid().ToString());
        var message = await Post(member, path, new { body = "first" });
        var id = message.GetProperty("id").GetGuid();
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(30));
        while (true)
        {
            var delivery = await channel.BasicGetAsync(queue.QueueName, true, timeout.Token);
            if (delivery != null)
            {
                var data = JsonSerializer.Deserialize<JsonElement>(delivery.Body.Span).GetProperty("message");
                if (data.GetProperty("messageId").GetGuid() == id)
                {
                    Assert.That(data.GetProperty("body").GetString(), Is.EqualTo("first"));
                    break;
                }
            }
            await Task.Delay(100, timeout.Token);
        }
        using var readiness = await owner.GetAsync("/readiness");
        Assert.That(readiness.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        using var edited = await member.PatchAsJsonAsync($"{path}/{id}", new { body = "edited", expectedRevision = 1 });
        Assert.That(edited.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        using var deleted = await member.DeleteAsync($"{path}/{id}?expectedRevision=2");
        Assert.That(deleted.StatusCode, Is.EqualTo(HttpStatusCode.NoContent));
    }
}
