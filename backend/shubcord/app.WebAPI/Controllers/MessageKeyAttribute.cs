using System.Security.Cryptography;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using app.Application.Abstractions;
using app.WebAPI.Validation;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;
using Microsoft.AspNetCore.Mvc.Infrastructure;
using Microsoft.Extensions.Caching.Distributed;
using Microsoft.Extensions.DependencyInjection;

namespace app.WebAPI.Controllers;

[AttributeUsage(AttributeTargets.Method)]
internal sealed class MessageKeyAttribute : Attribute, IAsyncResourceFilter, IAsyncActionFilter, IOrderedFilter
{
    // Match SystemTextJsonOutputFormatter's default encoding for non-ASCII text.
    private static readonly JsonSerializerOptions ReplayOptions = new(JsonSerializerDefaults.Web)
    {
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping
    };

    public int Order => -1000;

    public async Task OnResourceExecutionAsync(ResourceExecutingContext context, ResourceExecutionDelegate next)
    {
        var request = context.HttpContext.Request;
        var key = request.Headers["Idempotency-Key"].ToString();
        var validator = context.HttpContext.RequestServices.GetRequiredService<MessageKeyValidator>();
        var validation = validator.Validate(key);
        if (!validation.IsValid)
        {
            context.Result = new BadRequestObjectResult(new
            {
                status = 400,
                code = "validation_error",
                detail = validation.Errors[0].ErrorMessage
            });
            return;
        }

        // Separate authenticated principals even if two clients supply the same UUID.
        var user = context.HttpContext.RequestServices.GetRequiredService<ICurrentUser>();
        var scope = JsonSerializer.Serialize(new { user.Issuer, user.Subject, id = Guid.Parse(key) });
        request.Headers["Idempotency-Key"] = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(scope)));
        try
        {
            await next();
        }
        finally
        {
            request.Headers["Idempotency-Key"] = key;
        }
    }

    public async Task OnActionExecutionAsync(ActionExecutingContext context, ActionExecutionDelegate next)
    {
        var result = await next();
        // MVC cannot negotiate the restored content type reliably (406). Replay the same JSON explicitly.
        if (result.Canceled && result.Result is ObjectResult replay && replay.StatusCode is null or 200)
        {
            context.HttpContext.Response.ContentType = "application/json; charset=utf-8";
            result.Result = new JsonResult(replay.Value, ReplayOptions);
        }
        else if (result.Canceled && result.Result is IStatusCodeActionResult { StatusCode: 400 or 409 })
        {
            // The lock adapter also reports storage outages as conflicts. Let the global handler report those as 500.
            var cache = context.HttpContext.RequestServices.GetRequiredService<IDistributedCache>();
            await cache.GetAsync("Shubcord_Idempotency_Health", context.HttpContext.RequestAborted);
            result.Result = new ConflictObjectResult(new
            {
                status = 409,
                code = "message.idempotency_conflict",
                detail = "Idempotency key already in use."
            });
        }
    }
}
