using System.Collections.Concurrent;
using System.Diagnostics;
using System.Net;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;
using OpenTelemetry;
using OpenTelemetry.Exporter;
using OpenTelemetry.Trace;
using Serilog.Core;
using Serilog.Events;

namespace realtime.Host.Tests;

public sealed class RealtimeWebApplicationFactory(bool exportOverNetwork = false) : WebApplicationFactory<Program>
{
    private readonly TaskCompletionSource<Activity> firstActivity = new(TaskCreationOptions.RunContinuationsAsynchronously);

    public ConcurrentQueue<Activity> Activities { get; } = new();
    public ConcurrentQueue<byte[]> ExportedTraces { get; } = new();
    public ConcurrentQueue<LogEvent> Logs { get; } = new();
    public Task<Activity> FirstActivity => firstActivity.Task.WaitAsync(TimeSpan.FromSeconds(5));

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.ConfigureServices(services =>
        {
            services.AddSingleton<ILogEventSink>(new CapturingSink(Logs));
            if (!exportOverNetwork)
            {
                services.PostConfigure<OtlpExporterOptions>(options =>
                    options.HttpClientFactory = () => new HttpClient(new InMemoryOtlpHandler(ExportedTraces)));
            }
            services.ConfigureOpenTelemetryTracerProvider(tracing =>
                tracing.AddProcessor(new CapturingProcessor(Activities, firstActivity)));
        });
    }

    private sealed class CapturingSink(ConcurrentQueue<LogEvent> logs) : ILogEventSink
    {
        public void Emit(LogEvent logEvent) => logs.Enqueue(logEvent);
    }

    private sealed class CapturingProcessor(ConcurrentQueue<Activity> activities, TaskCompletionSource<Activity> firstActivity) : BaseProcessor<Activity>
    {
        public override void OnEnd(Activity activity)
        {
            activities.Enqueue(activity);
            firstActivity.TrySetResult(activity);
        }
    }

    // Replace only the transport: keep the application's instrumentation and resource configuration.
    private sealed class InMemoryOtlpHandler(ConcurrentQueue<byte[]> exportedTraces) : HttpMessageHandler
    {
        protected override HttpResponseMessage Send(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            exportedTraces.Enqueue(request.Content!.ReadAsByteArrayAsync(cancellationToken).GetAwaiter().GetResult());
            var grpc = request.Content?.Headers.ContentType?.MediaType == "application/grpc";
            var response = new HttpResponseMessage(HttpStatusCode.OK)
            {
                Version = request.Version,
                Content = new ByteArrayContent(grpc ? [0, 0, 0, 0, 0] : [])
            };
            response.Content.Headers.ContentType = new(grpc ? "application/grpc" : "application/x-protobuf");
            if (grpc)
            {
                response.TrailingHeaders.Add("grpc-status", "0");
            }

            return response;
        }

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) =>
            Task.FromResult(Send(request, cancellationToken));
    }
}
