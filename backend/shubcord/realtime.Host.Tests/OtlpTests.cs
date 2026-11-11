using System.Collections.Concurrent;
using System.Net;
using System.Text;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Server.Kestrel.Core;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using NUnit.Framework;
using OpenTelemetry.Trace;

namespace realtime.Host.Tests;

[NonParallelizable]
public sealed class OtlpTests
{
    [TestCase("http/protobuf")]
    [TestCase("grpc")]
    public async Task OrdinaryHttpTestsKeepTracesLocalEvenWithAnOtlpEndpoint(string protocol)
    {
        await using var receiver = await OtlpReceiver.StartAsync(protocol);
        using var environment = receiver.ConfigureEnvironment(protocol);
        await using var factory = new RealtimeWebApplicationFactory();
        using var client = factory.CreateClient();

        using var response = await client.GetAsync("/health");
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        await factory.FirstActivity;
        Assert.That(factory.Activities, Is.Not.Empty);
        Assert.That(factory.Services.GetRequiredService<TracerProvider>().ForceFlush(5000), Is.True);

        Assert.That(receiver.Requests.Count, Is.Zero, "Ordinary HTTP tests must not send traces to the configured OTLP endpoint.");
        Assert.That(factory.ExportedTraces, Is.Not.Empty, "Traces must reach the in-memory transport, rather than silently failing to export.");
    }

    [TestCase("http/protobuf")]
    [TestCase("grpc")]
    public async Task ProductionHostDeliversOtlpTraces(string protocol)
    {
        await using var receiver = await OtlpReceiver.StartAsync(protocol);
        using var environment = receiver.ConfigureEnvironment(protocol);
        using var resource = new TestEnvironment(new Dictionary<string, string?>
        {
            ["OTEL_SERVICE_NAME"] = "realtime-otlp-test",
            ["OTEL_RESOURCE_ATTRIBUTES"] = null
        });
        await using var factory = new RealtimeWebApplicationFactory(exportOverNetwork: true);
        using var client = factory.CreateClient();
        const string traceId = "1234567890abcdef1234567890abcdef";
        client.DefaultRequestHeaders.Add("traceparent", $"00-{traceId}-1234567890abcdef-01");

        using var response = await client.GetAsync("/health");
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        await factory.FirstActivity;
        Assert.That(factory.Services.GetRequiredService<TracerProvider>().ForceFlush(5000), Is.True);

        Assert.That(receiver.Requests.Count, Is.EqualTo(1));
        var received = receiver.Requests.Single();
        Assert.That(received.Path, Is.EqualTo(protocol == "grpc"
            ? "/opentelemetry.proto.collector.trace.v1.TraceService/Export"
            : "/v1/traces"));
        Assert.That(received.ContentType, Is.EqualTo(protocol == "grpc" ? "application/grpc" : "application/x-protobuf"));
        Assert.That(received.Body.AsSpan().IndexOf(Convert.FromHexString(traceId)), Is.GreaterThanOrEqualTo(0));
        var text = Encoding.UTF8.GetString(received.Body);
        Assert.That(text, Does.Contain("realtime-otlp-test"));
        Assert.That(text, Does.Contain("/health"));
    }

    private sealed class OtlpReceiver(WebApplication app) : IAsyncDisposable
    {
        public ConcurrentQueue<(string Path, string? ContentType, byte[] Body)> Requests { get; } = new();

        public static async Task<OtlpReceiver> StartAsync(string protocol)
        {
            var builder = WebApplication.CreateSlimBuilder();
            builder.Logging.ClearProviders();
            builder.WebHost.ConfigureKestrel(options => options.Listen(IPAddress.Loopback, 0, listen =>
                listen.Protocols = protocol == "grpc" ? HttpProtocols.Http2 : HttpProtocols.Http1));
            var app = builder.Build();
            var receiver = new OtlpReceiver(app);
            app.Run(async context =>
            {
                using var body = new MemoryStream();
                await context.Request.Body.CopyToAsync(body);
                receiver.Requests.Enqueue((context.Request.Path.Value!, context.Request.ContentType, body.ToArray()));
                context.Response.ContentType = protocol == "grpc" ? "application/grpc" : "application/x-protobuf";
                if (protocol == "grpc")
                {
                    context.Response.DeclareTrailer("grpc-status");
                    await context.Response.Body.WriteAsync(new byte[] { 0, 0, 0, 0, 0 });
                    context.Response.AppendTrailer("grpc-status", "0");
                }
            });
            await app.StartAsync();
            return receiver;
        }

        public IDisposable ConfigureEnvironment(string protocol) => new TestEnvironment(new Dictionary<string, string?>
        {
            ["OTEL_EXPORTER_OTLP_ENDPOINT"] = app.Urls.Single(),
            ["OTEL_EXPORTER_OTLP_TRACES_ENDPOINT"] = null,
            ["OTEL_EXPORTER_OTLP_PROTOCOL"] = protocol,
            ["OTEL_EXPORTER_OTLP_TRACES_PROTOCOL"] = null,
            ["OTEL_EXPORTER_OTLP_HEADERS"] = null,
            ["OTEL_EXPORTER_OTLP_TRACES_HEADERS"] = null,
            ["OTEL_TRACES_SAMPLER"] = "always_on"
        });

        public ValueTask DisposeAsync() => app.DisposeAsync();
    }
}
