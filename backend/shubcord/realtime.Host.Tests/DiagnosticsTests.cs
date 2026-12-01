using System.Net;
using System.Text;
using System.Text.Json;
using Microsoft.AspNetCore.Hosting;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using NUnit.Framework;
using OpenTelemetry.Trace;
using Serilog.Events;
using Serilog.Formatting.Compact;

namespace realtime.Host.Tests;

public sealed class DiagnosticsTests
{
    [Test]
    [NonParallelizable]
    public async Task ConsoleRequestLogContainsRenderedMessageAndCorrelation()
    {
        const string traceId = "abcdef1234567890abcdef1234567890";
        var originalOutput = Console.Out;
        using var output = new StringWriter();
        Console.SetOut(TextWriter.Synchronized(output));
        try
        {
            await using var factory = new RealtimeWebApplicationFactory();
            using var client = factory.CreateClient();
            using var request = new HttpRequestMessage(HttpMethod.Get, "/missing");
            request.Headers.Add("traceparent", $"00-{traceId}-1234567890abcdef-01");
            request.Headers.Add("X-Correlation-ID", "test-request");

            using var response = await client.SendAsync(request);

            Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.NotFound));
            Assert.That((await factory.FirstActivity).TraceId.ToString(), Is.EqualTo(traceId));
            var requestLog = output.ToString().Split('\n', StringSplitOptions.RemoveEmptyEntries)
                .Select(line => JsonSerializer.Deserialize<JsonElement>(line))
                .Single(log => log.TryGetProperty("RequestPath", out var path) && path.GetString() == "/missing" &&
                    log.TryGetProperty("StatusCode", out _));
            Assert.That(requestLog.TryGetProperty("@m", out var message), Is.True,
                "The host's console formatter must emit rendered text for Vector's message field.");
            Assert.That(message.GetString(), Does.Match("^HTTP \"GET\" \"/missing\" responded 404 in [0-9.,]+ ms$"));
            Assert.That(requestLog.GetProperty("@tr").GetString(), Is.EqualTo(traceId));
            Assert.That(requestLog.GetProperty("traceId").GetString(), Is.EqualTo(traceId));
            Assert.That(requestLog.GetProperty("correlationId").GetString(), Is.EqualTo("test-request"));
        }
        finally
        {
            Console.SetOut(originalOutput);
        }
    }

    [Test]
    public async Task ProductionRequestDiagnosticsExcludeProbes()
    {
        await using var factory = new RealtimeWebApplicationFactory();
        await using var production = factory.WithWebHostBuilder(builder => builder.UseEnvironment(Environments.Production));
        using var client = production.CreateClient();

        foreach (var path in new[] { "/health", "/ready", "/metrics", "/missing" })
        {
            using var response = await client.GetAsync(path);
        }

        var requestPaths = factory.Logs
            .Where(log => log.Properties.ContainsKey("StatusCode"))
            .Select(log => log.Properties.GetValueOrDefault("RequestPath"))
            .OfType<ScalarValue>()
            .Select(path => path.Value);
        Assert.That(requestPaths, Is.EqualTo(new[] { "/missing" }));
        Assert.That(factory.Activities.Select(activity => activity.GetTagItem("url.path")),
            Is.EqualTo(new[] { "/missing" }));
    }

    [TestCase("/hub", HttpStatusCode.BadRequest)]
    [TestCase("/missing", HttpStatusCode.NotFound)]
    [TestCase("/ready", HttpStatusCode.ServiceUnavailable)]
    public async Task RequestDiagnosticsExcludeSecretsAndKeepCorrelation(string path, HttpStatusCode expectedStatus)
    {
        await using var factory = new RealtimeWebApplicationFactory();
        await using var configured = factory.WithWebHostBuilder(builder => builder.ConfigureServices(services =>
            services.AddHealthChecks().AddCheck("test-error", () =>
                throw new InvalidOperationException("Synthetic health check failure"), tags: ["ready"])));
        using var client = configured.CreateClient();
        const string ticket = "dummy-ticket-secret";
        const string jwt = "dummy-jwt-secret";
        const string key = "dummy-internal-key-secret";
        const string bodySecret = "dummy-body-secret";
        const string traceId = "abcdef1234567890abcdef1234567890";
        using var request = new HttpRequestMessage(HttpMethod.Get, $"{path}?access_token={ticket}")
        {
            Content = new StringContent(bodySecret)
        };
        request.Headers.Add("Authorization", $"Bearer {jwt}");
        request.Headers.Add("X-Internal-Key", key);
        request.Headers.Add("traceparent", $"00-{traceId}-1234567890abcdef-01");

        using var response = await client.SendAsync(request);

        Assert.That(response.StatusCode, Is.EqualTo(expectedStatus));
        if (path != "/ready")
        {
            var activity = await factory.FirstActivity;
            Assert.That(activity.TraceId.ToString(), Is.EqualTo(traceId));
            Assert.That(activity.GetTagItem("url.query"), Is.Null);
        }
        Assert.That(configured.Services.GetRequiredService<TracerProvider>().ForceFlush(5000), Is.True);
        Assert.That(factory.ExportedTraces.Count, path == "/ready" ? Is.Zero : Is.Positive);
        Assert.That(factory.Logs, Is.Not.Empty);

        using var output = new StringWriter();
        var formatter = new RenderedCompactJsonFormatter();
        foreach (var log in factory.Logs)
        {
            formatter.Format(log, output);
        }
        var logs = output.ToString();
        var traces = string.Join("\n", factory.ExportedTraces.Select(payload => Encoding.UTF8.GetString(payload)));
        foreach (var secret in new[] { ticket, jwt, key, bodySecret })
        {
            Assert.That(logs, Does.Not.Contain(secret), "Secret appeared in emitted logs.");
            Assert.That(traces, Does.Not.Contain(secret), "Secret appeared in exported traces.");
        }

        var requestLog = factory.Logs.Single(log =>
            log.Properties.TryGetValue("RequestPath", out var value) &&
            value is ScalarValue { Value: string requestPath } && requestPath == path &&
            log.Properties.ContainsKey("StatusCode"));
        Assert.That(requestLog.Properties["StatusCode"], Is.EqualTo(new ScalarValue((int)expectedStatus)));
        if (path != "/ready")
            Assert.That(requestLog.TraceId?.ToString(), Is.EqualTo(traceId));
        if (expectedStatus == HttpStatusCode.ServiceUnavailable)
        {
            Assert.That(factory.Logs.Any(log => log.Exception is InvalidOperationException), Is.True,
                "The error scenario must exercise actual exception logging.");
        }
    }
}
