using System.Net;
using DotNet.Testcontainers.Builders;
using Microsoft.Extensions.DependencyInjection;
using NUnit.Framework;
using OpenTelemetry.Trace;

namespace realtime.Host.Tests;

[Category("Integration")]
[NonParallelizable]
public sealed class OtlpTests
{
    [TestCase("grpc", (ushort)4317)]
    [TestCase("http/protobuf", (ushort)4318)]
    public async Task ProductionHostDeliversOtlpTraces(string protocol, ushort otlpPort)
    {
        const ushort queryPort = 16686;
        await using var jaeger = new ContainerBuilder("cr.jaegertracing.io/jaegertracing/jaeger:2.23.0")
            .WithPortBinding(otlpPort, true)
            .WithPortBinding(queryPort, true)
            .WithWaitStrategy(Wait.ForUnixContainer().UntilHttpRequestIsSucceeded(
                request => request.ForPort(queryPort).ForPath("/api/v3/services"),
                wait => wait.WithTimeout(TimeSpan.FromSeconds(30))))
            .Build();
        await jaeger.StartAsync();

        var endpoint = new UriBuilder("http", jaeger.Hostname, jaeger.GetMappedPublicPort(otlpPort));
        using var environment = new TestEnvironment(new Dictionary<string, string?>
        {
            ["OTEL_EXPORTER_OTLP_ENDPOINT"] = endpoint.Uri.AbsoluteUri,
            ["OTEL_EXPORTER_OTLP_TRACES_ENDPOINT"] = null,
            ["OTEL_EXPORTER_OTLP_PROTOCOL"] = protocol,
            ["OTEL_EXPORTER_OTLP_TRACES_PROTOCOL"] = null,
            ["OTEL_EXPORTER_OTLP_HEADERS"] = null,
            ["OTEL_EXPORTER_OTLP_TRACES_HEADERS"] = null,
            ["OTEL_SERVICE_NAME"] = "realtime-otlp-test",
            ["OTEL_RESOURCE_ATTRIBUTES"] = null,
            ["OTEL_TRACES_SAMPLER"] = "always_on"
        });

        await using var factory = new RealtimeWebApplicationFactory(exportOverNetwork: true);
        using var client = factory.CreateClient();
        var traceId = Guid.NewGuid().ToString("N");
        client.DefaultRequestHeaders.Add("traceparent", $"00-{traceId}-1234567890abcdef-01");

        using var response = await client.GetAsync("/hub");
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.BadRequest));
        await factory.FirstActivity;
        Assert.That(factory.Services.GetRequiredService<TracerProvider>().ForceFlush(5000), Is.True);

        var traceUri = new UriBuilder("http", jaeger.Hostname, jaeger.GetMappedPublicPort(queryPort),
            $"/api/v3/traces/{traceId}").Uri;
        using var jaegerClient = new HttpClient();
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(10));
        while (true)
        {
            using var trace = await jaegerClient.GetAsync(traceUri, timeout.Token);
            if (trace.StatusCode == HttpStatusCode.NotFound)
            {
                await Task.Delay(TimeSpan.FromMilliseconds(100), timeout.Token);
                continue;
            }

            trace.EnsureSuccessStatusCode();
            var payload = await trace.Content.ReadAsStringAsync(timeout.Token);
            using (Assert.EnterMultipleScope())
            {
                Assert.That(payload, Does.Contain("realtime-otlp-test"));
                Assert.That(payload, Does.Contain("/hub"));
            }

            break;
        }
    }
}
