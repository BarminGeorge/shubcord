using System.Net;
using Microsoft.Extensions.DependencyInjection;
using NUnit.Framework;
using OpenTelemetry;
using OpenTelemetry.Metrics;
using OpenTelemetry.Resources;
using OpenTelemetry.Trace;

namespace realtime.Host.Tests;

public sealed class HostTests
{
    [TestCase(null, null, "shubcord-realtime")]
    [TestCase("configured-service", null, "configured-service")]
    [TestCase(null, "service.name=resource-service,deployment.environment=review", "resource-service")]
    [TestCase("configured-service", "service.name=resource-service,deployment.environment=review", "configured-service")]
    [NonParallelizable]
    public async Task TelemetryResourceRespectsEnvironment(string? serviceName, string? attributes, string expectedName)
    {
        var previousName = Environment.GetEnvironmentVariable("OTEL_SERVICE_NAME");
        var previousAttributes = Environment.GetEnvironmentVariable("OTEL_RESOURCE_ATTRIBUTES");
        try
        {
            Environment.SetEnvironmentVariable("OTEL_SERVICE_NAME", serviceName);
            Environment.SetEnvironmentVariable("OTEL_RESOURCE_ATTRIBUTES", attributes);
            await using var factory = new RealtimeWebApplicationFactory();
            var resources = new[]
            {
                factory.Services.GetRequiredService<TracerProvider>().GetResource(),
                factory.Services.GetRequiredService<MeterProvider>().GetResource()
            };

            foreach (var resource in resources)
            {
                Assert.That(resource.Attributes.Single(attribute => attribute.Key == "service.name").Value,
                    Is.EqualTo(expectedName));
                if (attributes is not null)
                {
                    Assert.That(resource.Attributes.Single(attribute => attribute.Key == "deployment.environment").Value,
                        Is.EqualTo("review"));
                }
            }
        }
        finally
        {
            Environment.SetEnvironmentVariable("OTEL_SERVICE_NAME", previousName);
            Environment.SetEnvironmentVariable("OTEL_RESOURCE_ATTRIBUTES", previousAttributes);
        }
    }

    [TestCase("/health", HttpStatusCode.OK)]
    [TestCase("/ready", HttpStatusCode.ServiceUnavailable)]
    [TestCase("/hub", HttpStatusCode.NotFound)]
    [TestCase("/hub/negotiate", HttpStatusCode.NotFound)]
    [TestCase("/hub/ticket", HttpStatusCode.NotFound)]
    public async Task SkeletonExposesOnlyOperationalEndpoints(string path, HttpStatusCode expected)
    {
        await using var factory = new RealtimeWebApplicationFactory();
        using var client = factory.CreateClient();

        using var response = await client.GetAsync(path);

        Assert.That(response.StatusCode, Is.EqualTo(expected));
    }

    [Test]
    public async Task MetricsContainObservedHttpRequests()
    {
        await using var factory = new RealtimeWebApplicationFactory();
        using var client = factory.CreateClient();
        using var health = await client.GetAsync("/health");

        using var response = await client.GetAsync("/metrics");
        var metrics = await response.Content.ReadAsStringAsync();

        using (Assert.EnterMultipleScope())
        {
            Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK));
            Assert.That(metrics, Does.Contain("http_server_request_duration_seconds"));
            Assert.That(metrics, Does.Contain("http_route=\"/health\""));
        }
    }

    [Test]
    public async Task ServerTracesOmitTicketQuery()
    {
        await using var factory = new RealtimeWebApplicationFactory();
        using var client = factory.CreateClient();

        using var response = await client.GetAsync("/health?access_token=not-a-real-ticket");

        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        await factory.FirstActivity;
        Assert.That(factory.Activities, Is.Not.Empty);
        foreach (var activity in factory.Activities)
        {
            Assert.That(activity.GetTagItem("url.query"), Is.Null);
            Assert.That(activity.TagObjects.Select(tag => tag.Value?.ToString()),
                Has.None.Contains("not-a-real-ticket"));
        }
    }
}
