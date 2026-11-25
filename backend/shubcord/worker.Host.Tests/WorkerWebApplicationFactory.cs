using System.Globalization;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.Hosting;
using Testcontainers.RabbitMq;

namespace worker.Host.Tests;

internal sealed class WorkerWebApplicationFactory(string postgres, RabbitMqContainer rabbitMq)
    : WebApplicationFactory<Program>
{
    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment(Environments.Production);
        builder.UseSetting("ConnectionStrings:Postgres", postgres);
        builder.UseSetting("RabbitMq:Host", rabbitMq.Hostname);
        builder.UseSetting(
            "RabbitMq:Port",
            rabbitMq.GetMappedPublicPort(5672).ToString(CultureInfo.InvariantCulture));
        builder.UseSetting("RabbitMq:Username", "rabbitmq");
        builder.UseSetting("RabbitMq:Password", "rabbitmq");
    }
}
