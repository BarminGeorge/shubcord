using System.Diagnostics;
using System.Reflection;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Configuration;

namespace app.WebAPI.Controllers;

[ApiController]
[Route("api/v1/instance")]
[AllowAnonymous]
public sealed class InstanceController(
    IWebHostEnvironment webHostEnvironment,
    IConfiguration configuration) : ControllerBase
{
    private const string PageResource = "app.WebAPI.Resources.instance.html";

    private static readonly Lazy<string> Page = new(LoadPage);

    [HttpGet]
    public IActionResult Get()
    {
        var wantsJson = Request.Query["format"].ToString()
            .Equals("json", StringComparison.OrdinalIgnoreCase);

        if (!wantsJson &&
            Request.Headers.Accept.ToString().Contains("text/html", StringComparison.OrdinalIgnoreCase))
        {
            return Content(Page.Value, "text/html; charset=utf-8");
        }

        return Ok(CreateSnapshot());
    }

    private ReplicaSnapshot CreateSnapshot()
    {
        using var process = Process.GetCurrentProcess();
        var startedAt = new DateTimeOffset(process.StartTime.ToUniversalTime());
        var assembly = Assembly.GetEntryAssembly() ?? typeof(InstanceController).Assembly;
        var version = assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion
            ?? assembly.GetName().Version?.ToString()
            ?? "unknown";

        return new ReplicaSnapshot(
            configuration["OTEL_SERVICE_NAME"] ?? assembly.GetName().Name ?? "app",
            Environment.MachineName,
            webHostEnvironment.EnvironmentName,
            configuration["OTEL_RESOURCE_ATTRIBUTES"]?.Split(',', StringSplitOptions.RemoveEmptyEntries)
                .Select(pair => pair.Split('=', 2))
                .Where(pair => pair.Length == 2 && pair[0] == "deployment.environment.name")
                .Select(pair => pair[1])
                .FirstOrDefault(),
            version,
            startedAt,
            DateTimeOffset.UtcNow - startedAt,
            Environment.ProcessorCount,
            process.WorkingSet64,
            GC.GetTotalMemory(forceFullCollection: false),
            configuration["Metrics:Port"] is { } metricsPort ? $"/metrics on :{metricsPort}" : "/metrics");
    }

    private static string LoadPage()
    {
        using var stream = typeof(InstanceController).Assembly.GetManifestResourceStream(PageResource)
            ?? throw new InvalidOperationException($"Embedded resource '{PageResource}' is missing.");

        using var reader = new StreamReader(stream);
        return reader.ReadToEnd();
    }

    private sealed record ReplicaSnapshot(
        string Service,
        string Replica,
        string Environment,
        string? DeploymentEnvironment,
        string Version,
        DateTimeOffset StartedAt,
        TimeSpan Uptime,
        int Processors,
        long WorkingSetBytes,
        long ManagedHeapBytes,
        string Metrics);
}
