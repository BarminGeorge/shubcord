using System.Diagnostics;
using Microsoft.AspNetCore.Http;
using Serilog.Context;

namespace shubcord.Logging;

internal sealed class CorrelationIdMiddleware(RequestDelegate next)
{
    private const string HeaderName = "X-Correlation-ID";
    private const int MaxLength = 128;

    public async Task InvokeAsync(HttpContext context)
    {
        var correlationId = Normalize(context.Request.Headers[HeaderName].FirstOrDefault())
            ?? Activity.Current?.TraceId.ToHexString()
            ?? context.TraceIdentifier;

        context.Response.Headers[HeaderName] = correlationId;

        using (LogContext.PushProperty("correlationId", correlationId))
        {
            await next(context);
        }
    }

    private static string? Normalize(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
            return null;

        var trimmed = value.Trim();
        return trimmed.Length <= MaxLength && trimmed.All(character => !char.IsControl(character))
            ? trimmed
            : null;
    }
}
