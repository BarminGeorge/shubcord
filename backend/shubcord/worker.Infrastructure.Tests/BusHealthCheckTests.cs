using FakeItEasy;
using MassTransit;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using worker.Infrastructure.Messaging;

namespace worker.Infrastructure.Tests;

[TestFixture]
public class BusHealthCheckTests
{
    [Test]
    public async Task Healthy_WhenBusIsHealthy()
    {
        var bus = A.Fake<IBusControl>();
        A.CallTo(() => bus.CheckHealth()).Returns(
            BusHealthResult.Healthy("ok", new Dictionary<string, EndpointHealthResult>()));

        var result = await CheckAsync(bus);

        Assert.That(result.Status, Is.EqualTo(HealthStatus.Healthy));
    }

    [Test]
    public async Task Degraded_WhenBusIsDegraded()
    {
        var bus = A.Fake<IBusControl>();
        A.CallTo(() => bus.CheckHealth()).Returns(
            BusHealthResult.Degraded(
                "degraded", new InvalidOperationException("endpoint is down"), new Dictionary<string, EndpointHealthResult>()));

        var result = await CheckAsync(bus);

        Assert.That(result.Status, Is.EqualTo(HealthStatus.Degraded));
    }

    [Test]
    public async Task Unhealthy_WhenBusIsUnhealthy()
    {
        var bus = A.Fake<IBusControl>();
        var exception = new InvalidOperationException("broker is down");
        A.CallTo(() => bus.CheckHealth()).Returns(
            BusHealthResult.Unhealthy("down", exception, new Dictionary<string, EndpointHealthResult>()));

        var result = await CheckAsync(bus);

        Assert.Multiple(() =>
        {
            Assert.That(result.Status, Is.EqualTo(HealthStatus.Unhealthy));
            Assert.That(result.Exception, Is.SameAs(exception));
        });
    }

    private static Task<HealthCheckResult> CheckAsync(IBusControl bus)
    {
        var check = new BusHealthCheck(bus);
        return check.CheckHealthAsync(new HealthCheckContext
        {
            Registration = new HealthCheckRegistration("rabbitmq", check, HealthStatus.Unhealthy, tags: null)
        });
    }
}
