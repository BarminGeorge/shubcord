using System.Diagnostics;
using Microsoft.AspNetCore.Http;
using Serilog;
using Serilog.Core;
using Serilog.Events;

namespace shubcord.Logging.Tests;

public sealed class CorrelationIdMiddlewareTests
{
    [Test]
    public async Task UsesIncomingHeaderAndEchoesIt()
    {
        var context = new DefaultHttpContext();
        context.Request.Headers["X-Correlation-ID"] = "client-request";

        await new CorrelationIdMiddleware(_ => Task.CompletedTask).InvokeAsync(context);

        Assert.That(context.Response.Headers["X-Correlation-ID"].ToString(), Is.EqualTo("client-request"));
    }

    [Test]
    [NonParallelizable]
    public async Task FallsBackToTraceId()
    {
        using var activity = new Activity("request").Start();
        var context = new DefaultHttpContext();

        await new CorrelationIdMiddleware(_ => Task.CompletedTask).InvokeAsync(context);

        Assert.That(context.Response.Headers["X-Correlation-ID"].ToString(),
            Is.EqualTo(activity.TraceId.ToHexString()));
    }

    [Test]
    public async Task IgnoresInvalidHeader()
    {
        var context = new DefaultHttpContext();
        context.Request.Headers["X-Correlation-ID"] = "invalid\nvalue";

        await new CorrelationIdMiddleware(_ => Task.CompletedTask).InvokeAsync(context);

        Assert.That(context.Response.Headers["X-Correlation-ID"].ToString(), Is.Not.EqualTo("invalid\nvalue"));
    }

    [Test]
    [NonParallelizable]
    public async Task AddsCorrelationIdToLogContext()
    {
        var events = new List<LogEvent>();
        using var logger = new LoggerConfiguration()
            .Enrich.FromLogContext()
            .WriteTo.Sink(new CapturingSink(events))
            .CreateLogger();
        var previousLogger = Log.Logger;
        Log.Logger = logger;
        try
        {
            var context = new DefaultHttpContext();
            context.Request.Headers["X-Correlation-ID"] = "log-context";
            var middleware = new CorrelationIdMiddleware(_ =>
            {
                Log.Information("request");
                return Task.CompletedTask;
            });

            await middleware.InvokeAsync(context);
        }
        finally
        {
            Log.Logger = previousLogger;
        }

        Assert.That(((ScalarValue)events.Single().Properties["correlationId"]).Value, Is.EqualTo("log-context"));
    }

    private sealed class CapturingSink(List<LogEvent> events) : ILogEventSink
    {
        public void Emit(LogEvent logEvent) => events.Add(logEvent);
    }
}
