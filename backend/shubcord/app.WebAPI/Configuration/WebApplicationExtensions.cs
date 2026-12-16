using app.WebAPI.Services;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;

namespace app.WebAPI.Configuration;

public static class WebApplicationExtensions
{
    public static void UseWeb(this WebApplication app)
    {
        app.UseExceptionHandler(error => error.Run(context =>
            InternalApiProblems.IsInternalRequest(context)
                ? InternalApiProblems.WriteAsync(context, StatusCodes.Status500InternalServerError)
                : context.Response.WriteAsJsonAsync(new
                {
                    status = 500,
                    code = "internal_error",
                    detail = "Unexpected server error."
                })));
        app.UseWhen(InternalApiProblems.IsInternalRequest, internalApi =>
        {
            internalApi.UseStatusCodePages(status =>
                InternalApiProblems.WriteAsync(status.HttpContext, status.HttpContext.Response.StatusCode));
        });

        app.UseCors("AllowAll");
        app.UseAuthentication();
        app.UseAuthorization();
        app.MapControllers();
        app.MapHealthChecks("/health");
        app.MapHealthChecks("/ready");
        app.MapHealthChecks("/readiness");
        app.MapHealthChecks("/api/health");
    }

    public static void UseWebDevelopment(this WebApplication app)
    {
        app.UseSwagger();
        app.UseSwaggerUI();
    }
}
