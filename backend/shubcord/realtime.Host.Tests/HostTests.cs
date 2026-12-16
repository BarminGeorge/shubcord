using System.Net;
using Microsoft.Extensions.DependencyInjection;
using NUnit.Framework;
using OpenTelemetry;
using OpenTelemetry.Resources;
using OpenTelemetry.Trace;

namespace realtime.Host.Tests;

public sealed class HostTests
{
    [Test]
    public async Task TicketEndpointRequiresAccessToken()
    {
        await using var factory = new RealtimeWebApplicationFactory();
        using var client = factory.CreateClient();

        using var response = await client.PostAsync("/hub/ticket", null);

        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.Unauthorized));
    }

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
            var resource = factory.Services.GetRequiredService<TracerProvider>().GetResource();

            Assert.That(resource.Attributes.Single(attribute => attribute.Key == "service.name").Value,
                Is.EqualTo(expectedName));
            if (attributes is not null)
            {
                Assert.That(resource.Attributes.Single(attribute => attribute.Key == "deployment.environment").Value,
                    Is.EqualTo("review"));
            }
        }
        finally
        {
            Environment.SetEnvironmentVariable("OTEL_SERVICE_NAME", previousName);
            Environment.SetEnvironmentVariable("OTEL_RESOURCE_ATTRIBUTES", previousAttributes);
        }
    }

    [TestCase("/health", HttpStatusCode.OK)]
    [TestCase("/readiness", HttpStatusCode.ServiceUnavailable)]
    [TestCase("/ready", HttpStatusCode.ServiceUnavailable)]
    [TestCase("/metrics", HttpStatusCode.OK)]
    [TestCase("/hub", HttpStatusCode.BadRequest)]
    [TestCase("/hub/negotiate", HttpStatusCode.NotFound)]
    [TestCase("/hub/ticket", HttpStatusCode.MethodNotAllowed)]
    public async Task RoutesReturnExpectedStatus(string path, HttpStatusCode expected)
    {
        await using var factory = new RealtimeWebApplicationFactory();
        using var client = factory.CreateClient();

        using var response = await client.GetAsync(path);

        Assert.That(response.StatusCode, Is.EqualTo(expected));
    }

    [Test]
    public async Task ServerTracesOmitTicketQuery()
    {
        await using var factory = new RealtimeWebApplicationFactory();
        using var client = factory.CreateClient();

        using var response = await client.GetAsync("/hub?access_token=not-a-real-ticket");

        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.BadRequest));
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
