using Microsoft.AspNetCore.Builder;

namespace app.WebAPI.Configuration;

public static class WebApplicationExtensions
{
    public static void UseWeb(this WebApplication app)
    {
        app.UseHttpsRedirection();
        app.MapControllers();
        app.MapHealthChecks("/api/health");
    }
    
    public static void UseWebDevelopment(this WebApplication app)
    {
        app.UseSwagger();
        app.UseSwaggerUI();
    }
}   