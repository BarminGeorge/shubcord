using System.Net;
using System.Text;
using Microsoft.AspNetCore.Hosting;
using Microsoft.Extensions.DependencyInjection;
using NUnit.Framework;
using OpenTelemetry.Trace;
using Serilog.Events;
using Serilog.Formatting.Compact;

namespace realtime.Host.Tests;

public sealed class DiagnosticsTests
{
    [TestCase("/health", HttpStatusCode.OK)]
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
        var activity = await factory.FirstActivity;
        Assert.That(activity.TraceId.ToString(), Is.EqualTo(traceId));
        Assert.That(activity.GetTagItem("url.query"), Is.Null);
        Assert.That(configured.Services.GetRequiredService<TracerProvider>().ForceFlush(5000), Is.True);
        Assert.That(factory.ExportedTraces, Is.Not.Empty);
        Assert.That(factory.Logs, Is.Not.Empty);

        using var output = new StringWriter();
        var formatter = new CompactJsonFormatter();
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
        Assert.That(requestLog.Properties["traceId"], Is.EqualTo(new ScalarValue(traceId)));
        Assert.That(requestLog.Properties["correlationId"], Is.EqualTo(new ScalarValue(traceId)));
        if (expectedStatus == HttpStatusCode.ServiceUnavailable)
        {
            Assert.That(factory.Logs.Any(log => log.Exception is InvalidOperationException), Is.True,
                "The error scenario must exercise actual exception logging.");
        }
    }
}
